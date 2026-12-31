// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string AnimateDeadReturnPrefix = "magic.animate-dead.return:";
    // The sacrifice remembers the object brought back by this Aura, not whatever it is attached to
    // when it leaves. This includes an attempted attachment prohibited by protection.
    private sealed record AnimateDeadReturn(ObjectIncarnation Creature, PlayerId TriggerController);
    private readonly Dictionary<CardInstanceId, AnimateDeadReturn> _animateDeadReturns = new();

    private static void DetachAnimateDeadFromDepartedHost(MatchState state, CardInstanceId host)
    {
        // A player's cards leave the game without a zone change. Clear the attachment now, but
        // preserve the return binding until the Aura itself leaves through ordinary SBAs.
        foreach (var aura in state.Battlefields)
            if (aura.AttachedTo == host && AnimateDeadRecipe.IsPrinting(aura.DefinitionId))
                aura.AttachedTo = null;
    }

    private void CollectAnimateDeadEntry(MatchState state, CardInstanceId id, IEffectRuntime runtime)
    {
        var aura = state.Cards.Get(id);
        if (aura.IsFaceDown || aura.AttachedTo is not { } host || !AnimateDeadRecipe.IsGraveyardCreature(state, host)) return;
        QueueAnimateDeadTrigger(state, aura, new(id, IncarnationOf(id)), aura.Controller, isEntry: true, runtime);
    }

    private void CollectAnimateDeadDeparture(MatchState state, CardInstanceId id, IEffectRuntime runtime)
    {
        if (!_animateDeadReturns.Remove(id, out var returned)) return;
        var aura = state.Cards.Get(id);
        // CR 603.7e: the entry ability's controller also controls the delayed trigger.
        QueueAnimateDeadTrigger(state, aura, returned.Creature, returned.TriggerController, isEntry: false, runtime);
    }

    private void QueueAnimateDeadTrigger(MatchState state, CardInstance aura, ObjectIncarnation witness,
        PlayerId controller, bool isEntry, IEffectRuntime runtime)
    {
        if (!state.TryGetPlayer(controller, out var player) || player.HasLost) return;
        var definition = state.Cards.GetDefinition(aura.Id);
        if (!AnimateDeadRecipe.Matches(definition)) return;
        var ability = _pool.GetTriggeredAbilities(definition).Single(a => AnimateDeadRecipe.Supports(definition, a)
            && (isEntry ? AnimateDeadRecipe.IsEntry(a) : AnimateDeadRecipe.IsDeparture(a)));
        _waitingTriggers.Add(new TriggerEngine.Pending
        {
            Id = FormattableString.Invariant($"{ability.Trigger}:{aura.Id}:{_triggers.NextSequence++}"),
            Ability = ability, Source = aura.Id, Controller = controller, TriggerObject = witness,
            Reason = isEntry ? "entering the battlefield" : "leaving the battlefield",
        });
        runtime.Log($"{controller} has a waiting trigger: {ability.Name}");
    }

    private void ResolveAnimateDeadReturn(EffectContext context)
    {
        var id = context.Resolution.Source;
        if (context.Resolution.TriggerObject is not { } witness || witness.Card != id || witness.Version != IncarnationOf(id)
            || context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield, AttachedTo: { } host } aura
            || !AnimateDeadRecipe.IsGraveyardCreature(context.State, host)) return;

        // Switch away from enchanting the graveyard card before moving it. The move cannot transfer
        // the old attachment by physical ID; we explicitly attach to the new object as a nontargeted action.
        aura.AttachedTo = null;
        var creature = context.State.Cards.Get(host);
        creature.Controller = context.Controller;
        context.Runtime.MoveCard(host, ZoneId.Battlefield);
        if (creature.Zone.Kind != ZoneKind.Battlefield) return;
        // "Return enchanted creature card to the battlefield tapped" (Dance of the Dead): it enters tapped, it does not become tapped.
        if (AnimateDeadRecipe.ReturnsTapped(context.State.Cards.GetDefinition(id))) creature.IsTapped = true;
        _animateDeadReturns.Add(id, new(new(host, IncarnationOf(host)), context.Controller));
        if (HasCurrentType(context.State, host, MagicCardTypes.Creature)
            && !ProtectedFrom(context.State, host, ProtectionSourceColors(context.State, id)))
            aura.AttachedTo = host;
        context.Log($"Return {MagicCardNames.Name(context, creature)} to the battlefield under {context.Controller}'s control.");
    }

    private void ResolveAnimateDeadSacrifice(EffectContext context)
    {
        if (context.Resolution.TriggerObject is not { } witness || witness.Version != IncarnationOf(witness.Card)
            || context.State.Cards.TryGet(witness.Card) is not { Zone.Kind: ZoneKind.Battlefield } creature) return;
        context.Log($"{creature.Controller} sacrifices {MagicCardNames.Name(context, creature)}.");
        context.Runtime.MoveCard(creature.Id, ZoneId.Of(ZoneKind.Graveyard, creature.Owner));
    }

    private static string AnimateDeadReturnKey(CardInstanceId aura, AnimateDeadReturn binding) =>
        FormattableString.Invariant($"{AnimateDeadReturnPrefix}{aura.Value}:{binding.Creature.Card.Value}:{binding.TriggerController.Value}");

    private void CaptureAnimateDeadReturns(IDictionary<string, long> counters)
    {
        foreach (var (aura, binding) in _animateDeadReturns.OrderBy(pair => pair.Key.Value))
            counters.Add(AnimateDeadReturnKey(aura, binding), binding.Creature.Version);
    }

    private static bool ReadAnimateDeadReturns(IReadOnlyDictionary<string, long> counters,
        out Dictionary<CardInstanceId, AnimateDeadReturn> returns)
    {
        returns = new();
        foreach (var (key, version) in counters)
        {
            if (!key.StartsWith(AnimateDeadReturnPrefix, StringComparison.Ordinal)) continue;
            var parts = key[AnimateDeadReturnPrefix.Length..].Split(':');
            if (parts.Length != 3 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var source)
                || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var host)
                || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var controller)
                || source <= 0 || host <= 0 || source == host || version <= 0) return false;
            var aura = new CardInstanceId(source);
            var binding = new AnimateDeadReturn(new(new(host), version), new(controller));
            if (key != AnimateDeadReturnKey(aura, binding) || !returns.TryAdd(aura, binding)) return false;
        }
        return true;
    }

    private void RestoreAnimateDeadReturns(IReadOnlyDictionary<string, long> counters)
    {
        if (!ReadAnimateDeadReturns(counters, out var returns))
            throw new InvalidOperationException("The snapshot contains malformed Animate Dead return bindings.");
        _animateDeadReturns.Clear();
        foreach (var (aura, binding) in returns) _animateDeadReturns.Add(aura, binding);
    }

    private bool TryValidateAnimateDeadSnapshot(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting,
        out string? error)
    {
        error = "The snapshot contains an inconsistent Animate Dead attachment or trigger.";
        if (!ReadAnimateDeadReturns(state.ModuleCounters, out var returns)) return false;
        var auras = state.Cards.Where(card => AnimateDeadRecipe.IsPrinting(card.DefinitionId)).ToArray();
        // Use the decoded program: different JSON encodings of one ability ID must hit the same validation.
        var stacked = state.Stack.Select(item => (Item: item, Program: ParseCardAbility(item.AbilityJson)))
            .Where(entry => AnimateDeadRecipe.SpellSource(entry.Program) is not null
                || entry.Program is not null && AnimateDeadRecipe.IsTrigger(entry.Program)).ToArray();
        var pending = waiting.Where(item => AnimateDeadRecipe.IsTrigger(item.Ability)).ToArray();
        var reprintDepartures = state.ModuleCounters.Keys.Where(key => key.StartsWith(DepartedEntryManaPrefix, StringComparison.Ordinal)
                && AnimateDeadRecipe.IsPrinting(key[(key.LastIndexOf(':') + 1)..]))
            .ToHashSet(StringComparer.Ordinal);
        if (auras.Length == 0 && stacked.Length == 0 && pending.Length == 0 && returns.Count == 0 && reprintDepartures.Count == 0)
        { error = null; return true; }

        if (!TryReadAuraTargetIncarnationCounters(state.ModuleCounters, out var sequence, out var incarnations, out var locks, out _)) return false;
        bool ValidObject(ObjectIncarnation value) => value.Card.Value > 0 && value.Card.Value < state.NextCardId
            && value.Version >= 0 && value.Version <= sequence && value.Version <= incarnations.GetValueOrDefault(value.Card);
        bool ValidTrigger(TriggeredAbility ability, long source, PlayerId controller, ObjectIncarnation? value) =>
            AnimateDeadRecipe.TriggerSource(ability) is { } printing && _pool.Find(printing) is { } definition
            && AnimateDeadRecipe.Supports(definition, ability)
            && value is not null && ValidObject(value) && (value.Card.Value == source) == AnimateDeadRecipe.IsEntry(ability)
            && (HasSavedEntrySource(state, source, printing)
                || source > 0 && source < state.NextCardId && (printing == AnimateDeadRecipe.AlphaPrinting
                    ? state.Cards.All(card => card.Id != source) && state.Players.Any(player => player.HasLost)
                    : ValidReprintDeparture(source, printing, controller)))
            && state.Players.Any(player => player.Id == controller.Value && !player.HasLost);
        bool ValidReprintDeparture(long source, string printing, PlayerId controller)
        {
            if (!HasSavedEntryDeparture(state, source, printing, controller) || state.Zones.Any(zone => zone.Order.Contains(source))) return false;
            reprintDepartures.Remove(FixedEntryManaSourceKey(source, printing, controller));
            return true;
        }
        foreach (var (aura, binding) in returns)
        {
            if (!auras.Any(card => card.Id == aura.Value && card.Zone.Kind == ZoneKind.Battlefield
                    && (card.AttachedTo is null || card.AttachedTo == binding.Creature.Card.Value))
                || !ValidObject(binding.Creature)
                || !state.Players.Any(player => player.Id == binding.TriggerController.Value)) return false;
        }
        foreach (var aura in auras.Where(card => card.AttachedTo.HasValue))
        {
            if (aura.Zone.Kind != ZoneKind.Battlefield) return false;
            var host = state.Cards.FirstOrDefault(card => card.Id == aura.AttachedTo);
            if (host is null) return false;
            if (returns.TryGetValue(new(aura.Id), out var binding))
            {
                if (host.Zone.Kind != ZoneKind.Battlefield
                    || binding.Creature.Version != incarnations.GetValueOrDefault(binding.Creature.Card)) return false;
            }
            else if (host.Zone.Kind != ZoneKind.Graveyard || host.IsToken || _pool.Find(host.DefinitionId)?.HasType(MagicCardTypes.Creature) != true)
                return false;
        }
        foreach (var item in pending)
            if (!ValidTrigger(item.Ability, item.Source.Value, item.Controller, item.TriggerObject)
                || item.TargetDecisionId is not null || item.Targets.Count != 0 || item.EventSubjects.Count != 0) return false;
        foreach (var (item, program) in stacked)
        {
            if (AnimateDeadRecipe.SpellSource(program) is { } printing)
            {
                var id = new AbilityInstanceId(item.Ability);
                // A stale but bound target must restore and fizzle. Missing the lock must not
                // silently turn the returned physical card into a legal target again.
                if (!HasSavedEntrySource(state, item.SourceCard, printing)
                    || _pool.Find(printing) is not { } definition || !AnimateDeadRecipe.Accept(_pool, definition)
                    || !ReferenceEquals(program, _pool.SpellEntryOf(printing))
                    || !HasSingleLockedCardTarget(item, id, StackItemKind.Spell, requireSourceBinding: true, allowSuspension: false)
                    || !locks.TryGetValue(id, out var slots) || slots.Length != 1) return false;
                continue;
            }
            if (program is not TriggeredAbility ability) return false;
            try
            {
                var data = ResolutionSerializer.DeserializeResolution(item.ResolutionJson, JsonSerializerOptions.Default);
                if (item.Kind != StackItemKind.TriggeredAbility || data is null || data.Source.Value != item.SourceCard
                    || data.Id.Value != item.Ability || data.Controller != item.Controller || data.EventController is not null
                    || data.Targets is not { Count: 0 } || data.PlayerTargets is not { Count: 0 } || data.StackTargets is not { Count: 0 }
                    || data.ChosenModes is not { Count: 0 } || data.SuspendedDecisionId is not null
                    || !ValidTrigger(ability, item.SourceCard, item.Controller, data.TriggerObject)) return false;
            }
            catch (JsonException) { return false; }
        }
        // A reprint receipt cannot be left behind by swapping the saved program for legacy Alpha.
        if (reprintDepartures.Count != 0) return false;
        error = null;
        return true;
    }
}
