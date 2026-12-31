// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string TawnosStatePrefix = "magic.tawnos-endures.snapshot:";
    private const string TawnosOrderCounter = "magic.tawnos-endures.order-question";

    private static string TawnosCardKey(long card, string part) => FormattableString.Invariant($"{TawnosStatePrefix}{part}:{card}");
    private static string TawnosStackKey(long entry, PlayerId controller, ObjectIncarnation target, string stage) =>
        FormattableString.Invariant($"{TawnosStatePrefix}stack:{entry}:{controller.Value}:{target.Card.Value}:{target.Version}:{stage}");

    private void CaptureTawnosSnapshot(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var card in state.Cards.All())
        {
            var version = IncarnationOf(card.Id);
            if (HasTawnosGrant(card, version)) counters[TawnosCardKey(card.Id.Value, "grant")] = version;
            if (PerpetualStatBonus(card) is > 0 and <= int.MaxValue and var bonus)
                counters[TawnosCardKey(card.Id.Value, "growth")] = (long)bonus;
        }
        if (_waitingTriggers.Any(pending => TawnosEnduresRecipe.IsUpkeep(pending.Ability))
            && state.PendingDecisions.FirstOrDefault(request => request.AbilityId == EntryTriggerOrderAbility) is { } order)
            counters[TawnosOrderCounter] = order.Id.Value;
        foreach (var entry in state.Stack)
        {
            if (!TawnosEnduresRecipe.IsUpkeep(entry.Resolution.Ability) || entry.Resolution.TriggerObject is not { } target) continue;
            var suspended = entry.Resolution.SuspendedDecision;
            var stage = suspended is null ? "queued"
                : state.FindPendingDecision(suspended.Value)?.AbilityId == TawnosChoiceKey(entry.Resolution.Id, target.Card, entryChoice: true)
                    ? "entry" : "return";
            counters[TawnosStackKey(entry.Id.Value, entry.Controller, target, stage)] = suspended?.Value ?? 0;
        }
    }

    private bool TryValidateTawnosSnapshot(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting, out string? error)
    {
        error = "The Magic snapshot contains invalid Tawnos Endures data.";
        var bindings = state.ModuleCounters.Keys.Where(key => key.StartsWith(TawnosStatePrefix, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var due = waiting.Where(pending => TawnosEnduresRecipe.IsUpkeep(pending.Ability)).ToArray();
        var questions = state.PendingDecisions.Where(request => IsTawnosChoice(request.AbilityId) || request.Prompt == TawnosOptionalPrompt).ToArray();
        var cards = state.Cards.Where(card => card.TurnBound.Any(grant => grant.Kind == TawnosGrant)
            || card.StatModifiers.Any(modifier => modifier.Stat == PerpetualPowerAndToughness || modifier.Source == TawnosEnduresRecipe.TriggerId)).ToArray();
        var entries = state.Stack.Select(entry => (Entry: entry, Ability: ParseCardAbility(entry.AbilityJson)))
            .Where(pair => TawnosEnduresRecipe.IsUpkeep(pair.Ability) || pair.Ability?.Effects is [TawnosEnduresRecipe.ExileInstruction]).ToArray();
        if (bindings.Count == 0 && due.Length == 0 && questions.Length == 0 && cards.Length == 0 && entries.Length == 0
            && !state.ModuleCounters.ContainsKey(TawnosOrderCounter)) { error = null; return true; }
        if (!TryReadAuraTargetIncarnationCounters(state.ModuleCounters, out _, out var incarnations, out var locks, out _)) return false;

        bool Consume(string key, long value) => bindings.Remove(key) && state.ModuleCounters[key] == value;
        bool Active(PlayerId owner) => state.Players.Any(player => player.Id == owner.Value && !player.HasLost)
            && state.TurnOrder.Contains(owner.Value);
        bool InOrderedExile(MatchSnapshot.SnapshotCard card) => !card.IsToken && !card.IsFaceDown && Active(card.Owner)
            && card.Zone == ZoneId.Of(ZoneKind.Exile, card.Owner)
            && state.Zones.Where(zone => zone.Order.Contains(card.Id)).ToArray() is [{ Kind: ZoneKind.Exile, Slot: 0 } pile]
            && pile.Owner == card.Owner && pile.Order.Count(id => id == card.Id) == 1;
        var currentGrants = new Dictionary<CardInstanceId, MatchSnapshot.SnapshotCard>();
        var grown = new HashSet<long>();
        foreach (var card in cards)
        {
            var id = new CardInstanceId(card.Id);
            if (!id.IsValid || card.Id >= state.NextCardId || card.IsToken || !Active(card.Owner)) return false;
            var grants = card.TurnBound.Where(grant => grant.Kind == TawnosGrant).ToArray();
            if (grants.Length != 0)
            {
                var version = incarnations.GetValueOrDefault(id);
                if (version <= 0 || grants is not [{ ExpiresOnTurn: null } grant]
                    || grant.Keyword != FormattableString.Invariant($"{version}") || !InOrderedExile(card)
                    || !currentGrants.TryAdd(id, card) || !Consume(TawnosCardKey(card.Id, "grant"), version)) return false;
            }
            var modifiers = card.StatModifiers.Where(modifier => modifier.Stat == PerpetualPowerAndToughness || modifier.Source == TawnosEnduresRecipe.TriggerId).ToArray();
            if (modifiers.Length != 0 && (modifiers is not [{ Stat: PerpetualPowerAndToughness, Source: TawnosEnduresRecipe.TriggerId,
                    Delta: > 0, DurationTurns: int.MaxValue } bonus] || !grown.Add(card.Id)
                || !Consume(TawnosCardKey(card.Id, "growth"), bonus.Delta))) return false;
        }

        bool ValidTrigger(PlayerId owner, CardInstanceId source, ObjectIncarnation target, out MatchSnapshot.SnapshotCard? card)
        {
            card = null;
            if (state.Phase != nameof(MagicPhase.Upkeep) || !IsSavedActivePlayer(state, owner.Value) || !Active(owner)
                || !source.IsValid || source.Value >= state.NextCardId || target.Card != source) return false;
            var current = incarnations.GetValueOrDefault(source);
            if (target.Version <= 0 || target.Version > current || state.Cards.Where(candidate => candidate.Id == source.Value).ToArray()
                is not [var sourceCard] || sourceCard.Owner != owner) return false;
            if (target.Version < current) return true; // A previously queued trigger can resolve without the original exile object.
            return currentGrants.TryGetValue(source, out card);
        }

        foreach (var trigger in due)
            if (trigger.TriggerObject is not { } target || !ValidTrigger(trigger.Controller, trigger.Source, target, out _)
                || trigger.Reason != TawnosUpkeepReason || trigger.EventController is not null || trigger.EventSubjects.Count != 0
                || trigger.Targets.Count != 0 || trigger.TargetDecisionId is not null) return false;
        if (!TryValidateSavedTriggerOrder(state, waiting, due.Length != 0, TawnosOrderCounter, error, out _)) return false;

        var matchedQuestion = false;
        try
        {
            foreach (var (entry, ability) in entries)
            {
                var id = new AbilityInstanceId(entry.Ability);
                if (ability is ActivatedAbility)
                {
                    // A predecessor save already queued the same spell and recorded its battlefield target lock.
                    if (!HasSavedEntrySource(state, entry.SourceCard, TawnosEnduresRecipe.Printing)
                        || !HasSingleLockedCardTarget(entry, id, StackItemKind.Spell, requireSourceBinding: true, allowSuspension: false)
                        || !locks.TryGetValue(id, out var slots) || slots.Length != 1) return false;
                    continue;
                }
                var run = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (entry.Kind != StackItemKind.TriggeredAbility || run is not { Id.Value: > 0, Targets.Count: 0, PlayerTargets.Count: 0,
                        StackTargets.Count: 0, ChosenModes.Count: 0, EventController: null, TriggerObject: { } target }
                    || run.Id != id || run.Source.Value != entry.SourceCard || run.Controller != entry.Controller
                    || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)
                    || !ValidTrigger(entry.Controller, run.Source, target, out var card)) return false;
                if (run.SuspendedDecisionId is not { } question)
                {
                    if (!Consume(TawnosStackKey(entry.Id, entry.Controller, target, "queued"), 0)) return false;
                    continue;
                }
                if (entry.Countered || !ReferenceEquals(state.Stack.LastOrDefault(), entry) || state.PendingDecisions.Count != 1
                    || questions is not [var request] || matchedQuestion || request.Id != question || question <= 0 || question >= state.NextDecisionId
                    || card is null || !grown.Contains(card.Id) || request.Player != card.Owner
                    || request is not { Kind: nameof(DecisionKind.ChooseOne), MinSelections: 1, MaxSelections: 1, RequiresOrdering: false,
                        MoveToZone: null, TapOnArrival: false, OptionsJson: not null }) return false;
                var entryChoice = request.AbilityId == TawnosChoiceKey(id, target.Card, entryChoice: true);
                if (!Consume(TawnosStackKey(entry.Id, entry.Controller, target, entryChoice ? "entry" : "return"), question)) return false;
                if (!entryChoice)
                {
                    if (request.AbilityId != TawnosChoiceKey(id, target.Card, entryChoice: false) || request.Prompt != TawnosOptionalPrompt
                        || JsonSerializer.Deserialize<DecisionOption[]>(request.OptionsJson) is not { } options
                        || !options.SequenceEqual(TawnosReturnOptions(target.Card))) return false;
                }
                else if (_pool.Find(card.DefinitionId) is not { } definition) return false;
                else if (BlackViseRecipe.Matches(definition))
                {
                    if (request.Prompt != BlackViseRecipe.EntryPrompt || !SavedBlackViseOpponentOptionsMatch(state, request)) return false;
                }
                else if (!ChosenTypeEntry.HasProgram(definition) || request.Prompt != ChosenTypeEntry.Prompt
                    || JsonSerializer.Deserialize<DecisionOption[]>(request.OptionsJson) is not { } options
                    || !options.SequenceEqual(ChosenTypeEntry.Options(target.Card))) return false;
                matchedQuestion = true;
            }
        }
        catch (JsonException) { return false; }
        if (bindings.Count != 0 || matchedQuestion != (questions.Length == 1)) return false;
        error = null;
        return true;
    }
}
