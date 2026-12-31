// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EntryTriggerSequenceCounter = "magic.entry-trigger.sequence";
    private const string EntryTriggerCountCounter = "magic.entry-trigger.count";
    private const string EntryTriggerCounterPrefix = "magic.entry-trigger.waiting:";

    // Rebuild effects only from the current registered ability, never from serialized executable graphs.
    private sealed record SavedEntryTrigger(string Id, string AbilityId, string AbilityText,
        long Source, int Controller, string Reason, long[] EventSubjects,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        string? ChosenCreatureType = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        int? PlacementOrder = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        long? TargetDecisionId = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        EventController? EventController = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        ObjectIncarnation? TriggerObject = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        int? EventAmount = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        int? EventPower = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        int? EventToughness = null);

    /// <summary>Generic trigger families whose waiting triggers carry the event's player (and object) as the witness.</summary>
    private static bool UsesEventWitness(TriggeredAbility ability) =>
        ability.Conditions.Any(condition => condition is DealtDamageToPlayerCondition or NoncombatDamageToOpponentCondition
            or WardTargetCondition or IEventPlayerCondition or AttacksAloneCondition)
        // Entry watchers acting on the arriving permanent carry it as the event object (MagicRules.CollectEntryWatchers).
        || ability.Effects.Any(effect => effect is EventObjectPumpEffect or EventObjectCounterEffect or ExploreArrivalEffect
            or ChangeLifeEffect { Value: EventObjectToughness }
            || effect is OptionalTriggerEffect { Inner: [ChangeLifeEffect { Value: EventObjectToughness }] })
        || EventPlayer.Uses(ability)
        || DeathLki.Uses(ability);

    private static string EntryTriggerCounterKey(SavedEntryTrigger saved) =>
        EntryTriggerCounterPrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(saved)));

    private void CaptureEntryTriggerCounters(IDictionary<string, long> counters)
    {
        counters[EntryTriggerSequenceCounter] = _triggers.NextSequence;
        // The allocator is shared by all trigger kinds: preserve its entire waiting queue.
        // This does not extend automatic placement support to those other kinds.
        var waiting = _waitingTriggers.ToArray();
        counters[EntryTriggerCountCounter] = waiting.Length;
        for (var index = 0; index < waiting.Length; index++)
        {
            var pending = waiting[index];
            counters[EntryTriggerCounterKey(new SavedEntryTrigger(pending.Id, pending.Ability.Id,
                pending.Ability.Text, pending.Source.Value, pending.Controller.Value, pending.Reason,
                pending.EventSubjects.Select(subject => subject.Value).ToArray(), pending.ChosenCreatureType, pending.PlacementOrder, pending.TargetDecisionId, pending.EventController, pending.TriggerObject,
                pending.EventAmount, pending.EventPower, pending.EventToughness))] = index;
        }
    }

    private bool TryReadEntryTriggerCounters(IReadOnlyDictionary<string, long> counters,
        out long sequence, out List<TriggerEngine.Pending> waiting, out string? error)
    {
        waiting = new();
        error = null;
        counters.TryGetValue(EntryTriggerSequenceCounter, out sequence);
        counters.TryGetValue(EntryTriggerCountCounter, out var count);
        if (sequence < 0 || count < 0 || count > int.MaxValue)
        {
            error = "The snapshot contains invalid entry-trigger counters.";
            return false;
        }
        var slots = new SortedDictionary<long, TriggerEngine.Pending>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, slot) in counters)
        {
            if (!key.StartsWith(EntryTriggerCounterPrefix, StringComparison.Ordinal)) continue;
            SavedEntryTrigger? saved;
            try
            {
                saved = JsonSerializer.Deserialize<SavedEntryTrigger>(Encoding.UTF8.GetString(
                    Convert.FromBase64String(key[EntryTriggerCounterPrefix.Length..])));
            }
            catch (Exception exception) when (exception is FormatException or JsonException)
            {
                error = "The snapshot contains malformed entry-trigger data.";
                return false;
            }
            if (saved is null || string.IsNullOrEmpty(saved.Id) || string.IsNullOrEmpty(saved.AbilityId)
                || saved.AbilityText is null || saved.Reason is null || saved.Source < 0 || saved.Controller < 0
                || saved.EventSubjects is null || saved.EventSubjects.Any(subject => subject <= 0) || saved.PlacementOrder < 0 || saved.TargetDecisionId is <= 0
                || key != EntryTriggerCounterKey(saved) || slot < 0 || slot >= count || slots.ContainsKey(slot)
                || !ids.Add(saved.Id) || (_pool.FindRegisteredStackAbility(saved.AbilityId, saved.AbilityText) as TriggeredAbility
                    ?? GrantedAbilities.RebuildTrigger(saved.AbilityId, saved.AbilityText)) is not { } ability
                || (saved.Source == 0) != RoyalDesignations.IsInherent(ability)
                || (AnimateDeadRecipe.IsTrigger(ability) || BerserkRecipe.IsTrigger(ability)
                    || TawnosEnduresRecipe.IsUpkeep(ability)
                    // Self-departure triggers and Graft carry the object that left or entered (CollectSelfDeparture, Graft).
                    || ability.Conditions is [var departure] && ReferenceEquals(departure, SelfDeparture.Condition) || Graft.IsGraft(ability) || ArrivalNameTriggers.Uses(ability)
                    || OtherworldlyJourneyRecipe.TriggerSource(ability) is not null) != (saved.TriggerObject is not null)
                || !(AnkhOfMishraRecipe.IsTrigger(ability) ? AnkhOfMishraRecipe.ValidWitness(saved.EventController)
                    : DingusEggRecipe.IsTrigger(ability) ? DingusEggRecipe.ValidWitness(saved.EventController)
                    : BlackViseRecipe.IsTrigger(ability) ? BlackViseRecipe.ValidRecipient(saved.EventController)
                    : EachPlayerUpkeep.Source(ability) is not null ? EachPlayerUpkeep.HasUpkeepPlayer(saved.EventController)
                    : HowlingMineRecipe.IsTrigger(ability) ? EachPlayerUpkeep.HasUpkeepPlayer(saved.EventController)
                    : DeathLki.Uses(ability) ? saved.EventController is { Player.IsValid: true, Object.IsValid: true }
                    : UsesEventWitness(ability) ? saved.EventController is { Player.IsValid: true }
                    : RoyalDesignations.ValidWitness(ability, saved.EventController)))
            {
                error = "The snapshot contains an invalid registered entry trigger.";
                return false;
            }
            var ordinalText = saved.Id[(saved.Id.LastIndexOf(':') + 1)..];
            if (EventAmount.Uses(ability) != (saved.EventAmount is not null) || saved.EventAmount < 0)
            {
                error = "The snapshot contains invalid captured event-amount trigger data.";
                return false;
            }
            var deathLki = DeathLki.Uses(ability);
            if (deathLki != (saved.EventPower is not null && saved.EventToughness is not null)
                || saved.EventPower < 0 || saved.EventToughness < 0
                || !deathLki && (saved.EventPower is not null || saved.EventToughness is not null))
            {
                error = "The snapshot contains invalid captured death last-known data.";
                return false;
            }
            if ((ability.Effects is [ChosenTypeTopCardEffect]) != (saved.ChosenCreatureType is not null)
                || (saved.ChosenCreatureType is { Length: > 0 } type && !CreatureTypes.All.Contains(type, StringComparer.Ordinal)))
            {
                error = "The snapshot contains invalid captured creature-type trigger data.";
                return false;
            }
            if (!long.TryParse(ordinalText, NumberStyles.None, CultureInfo.InvariantCulture, out var ordinal)
                || ordinal < 0 || ordinal >= sequence
                || saved.Id != FormattableString.Invariant($"{ability.Trigger}:{new CardInstanceId(saved.Source)}:{ordinal}"))
            {
                error = "The snapshot contains an invalid entry-trigger identity.";
                return false;
            }
            var pending = new TriggerEngine.Pending { Id = saved.Id, Ability = ability,
                Source = new CardInstanceId(saved.Source), Controller = new PlayerId(saved.Controller),
                Reason = saved.Reason, Targets = ability.Targets,
                EventSubjects = saved.EventSubjects.Select(subject => new CardInstanceId(subject)).ToArray(),
                ChosenCreatureType = saved.ChosenCreatureType, PlacementOrder = saved.PlacementOrder, TargetDecisionId = saved.TargetDecisionId, EventController = saved.EventController, TriggerObject = saved.TriggerObject,
                EventAmount = saved.EventAmount, EventPower = saved.EventPower, EventToughness = saved.EventToughness };
            slots.Add(slot, pending);
        }
        if (slots.Count != count)
        {
            error = "The snapshot is missing waiting entry triggers.";
            return false;
        }
        waiting.AddRange(slots.Values);
        if (waiting.GroupBy(pending => pending.Controller).Any(batch =>
            batch.Any(pending => pending.PlacementOrder.HasValue) && (!batch.All(pending => pending.PlacementOrder.HasValue)
                || batch.Select(pending => pending.PlacementOrder).Distinct().Count() != batch.Count())))
        {
            error = "The snapshot contains invalid pending trigger placement order.";
            return false;
        }
        return true;
    }

    private void RestoreEntryTriggerCounters(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadEntryTriggerCounters(counters, out var sequence, out var waiting, out var error))
            throw new ArgumentException(error, nameof(counters));
        // Replace the complete queue, not merge with objects from an abandoned future.
        _waitingTriggers.Clear();
        _waitingTriggers.AddRange(waiting);
        _triggers.NextSequence = sequence;
    }
}
