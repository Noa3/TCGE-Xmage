// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string JourneyDelayCount = JourneyDelay + ".count";
    private const string JourneyOrderCounter = JourneyDelay + ".order-question";
    private const string JourneyStackPrefix = "magic.otherworldly-journey.stack:";

    private static string JourneyStackKey(long entry, long source, PlayerId controller, ObjectIncarnation target, string printing) =>
        FormattableString.Invariant($"{JourneyStackPrefix}{entry}:{source}:{controller.Value}:{target.Card.Value}:{target.Version}:{printing}");

    private void CaptureJourneySnapshot(MatchState state, IDictionary<string, long> counters)
    {
        var future = state.Players.Sum(player => (long)player.Delayed.Count(IsJourneyDelay));
        if (future > 0) counters[JourneyDelayCount] = future;
        if (_waitingTriggers.Any(pending => OtherworldlyJourneyRecipe.TriggerSource(pending.Ability) is not null)
            && state.PendingDecisions.FirstOrDefault(question => question.AbilityId == EntryTriggerOrderAbility) is { } order)
            counters[JourneyOrderCounter] = order.Id.Value;

        foreach (var entry in state.Stack)
            if (OtherworldlyJourneyRecipe.TriggerSource(entry.Resolution.Ability) is { } printing
                && entry.Resolution.TriggerObject is { } target)
                counters[JourneyStackKey(entry.Id.Value, entry.SourceCard.Value, entry.Controller, target, printing)] = entry.Resolution.SuspendedDecision?.Value ?? 0;
    }

    private bool TryValidateJourneySnapshot(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting, out string? error)
    {
        error = "The Magic snapshot contains invalid Otherworldly Journey return data.";
        var future = state.Players.SelectMany(player => player.Delayed.Where(IsJourneyDelay).Select(effect => (Player: player, Effect: effect))).ToArray();
        var due = waiting.Where(pending => OtherworldlyJourneyRecipe.TriggerSource(pending.Ability) is not null).ToArray();
        var entries = state.Stack.Select(entry => (Entry: entry, Ability: ParseCardAbility(entry.AbilityJson)))
            .Where(pair => pair.Ability?.Effects is [OtherworldlyJourneyRecipe.ExileInstruction
                or OtherworldlyJourneyRecipe.ReturnInstruction or VoyagerStaffRecipe.ExileInstruction]).ToArray();
        var bindings = state.ModuleCounters.Keys.Where(key => key.StartsWith(JourneyStackPrefix, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var questions = state.PendingDecisions.Where(request => IsJourneyEntry(request.AbilityId)).ToArray();
        if (future.Length != state.ModuleCounters.GetValueOrDefault(JourneyDelayCount) || questions.Length > 1) return false;
        if (future.Length == 0 && due.Length == 0 && entries.Length == 0 && bindings.Count == 0 && questions.Length == 0
            && !state.ModuleCounters.ContainsKey(JourneyOrderCounter)) { error = null; return true; }
        if (!TryReadAuraTargetIncarnationCounters(state.ModuleCounters, out _, out var incarnations, out var locks, out _)) return false;

        bool Active(PlayerId player) => state.Players.Any(seat => seat.Id == player.Value && !seat.HasLost)
            && state.TurnOrder.Contains(player.Value);

        bool ValidTarget(ObjectIncarnation target, out MatchSnapshot.SnapshotCard? exiled)
        {
            exiled = null;
            var current = incarnations.GetValueOrDefault(target.Card);
            if (!target.Card.IsValid || target.Card.Value >= state.NextCardId || target.Version <= 0 || target.Version > current) return false;
            if (target.Version < current) return true; // The bound exile object left; no return is possible.
            var cards = state.Cards.Where(card => card.Id == target.Card.Value).ToArray();
            var piles = state.Zones.Where(zone => zone.Order.Contains(target.Card.Value)).ToArray();
            // Tokens cease to exist off battlefield; a departing player's cards are removed entirely.
            if (cards.Length == 0) return piles.Length == 0;
            if (cards is not [{ IsToken: false, IsFaceDown: false } card] || card.Zone != ZoneId.Of(ZoneKind.Exile, card.Owner)
                || !Active(card.Owner) || piles is not [var pile] || pile.Kind != ZoneKind.Exile || pile.Owner != card.Owner
                || pile.Slot != 0 || pile.Order.Count(id => id == card.Id) != 1) return false;
            exiled = card;
            return true;
        }

        bool ValidTriggerSource(long source, PlayerId controller, string printing, bool resolving) => source > 0 && source < state.NextCardId
            && (HasSavedEntrySource(state, source, printing) || HasSavedEntryDeparture(state, source, printing, controller, resolving)
                && !state.Zones.Any(zone => zone.Order.Contains(source)));

        var casts = new HashSet<AbilityInstanceId>();
        foreach (var (seat, effect) in future)
        {
            if (ReadJourneyDelay(effect) is not { } binding || binding.Controller.Value != seat.Id || !Active(binding.Controller)
                || !casts.Add(binding.Cast) || binding.Cast.Value >= state.ModuleCounters.GetValueOrDefault(AbilityCounter)
                || effect.OnTurnNumber != (long)state.TurnNumber + (HasEnteredEndStep(state.Phase) ? 1 : 0)
                || _pool.Find(binding.Printing) is not { } definition || !OtherworldlyJourneyRecipe.IsReturnSource(definition)
                || !ImportedTextCoverage.Accept(_pool, definition, 0)
                || binding.Source.Value >= state.NextCardId || !ValidTarget(binding.Target, out _)
                || !(state.Cards.Count(card => card.Id == binding.Source.Value && card.Owner == binding.SourceOwner && card.DefinitionId == binding.Printing) == 1
                    && Active(binding.SourceOwner)
                    || state.Players.Any(player => player.Id == binding.SourceOwner.Value && player.HasLost)
                        && state.Cards.All(card => card.Id != binding.Source.Value) && !state.Zones.Any(zone => zone.Order.Contains(binding.Source.Value)))) return false;
        }

        foreach (var pending in due)
        {
            if (state.Phase != nameof(MagicPhase.End) || !Active(pending.Controller) || pending.Reason != JourneyReturnReason
                || !ValidTriggerSource(pending.Source.Value, pending.Controller, OtherworldlyJourneyRecipe.TriggerSource(pending.Ability)!, resolving: false)
                || pending.TriggerObject is not { } target || target.Card == pending.Source
                    && OtherworldlyJourneyRecipe.TriggerSource(pending.Ability) != VoyagerStaffRecipe.Printing || !ValidTarget(target, out _)
                || pending.Targets.Count != 0 || pending.EventSubjects.Count != 0 || pending.TargetDecisionId is not null) return false;
        }
        if (!TryValidateSavedTriggerOrder(state, waiting, due.Length != 0, JourneyOrderCounter,
            "The snapshot contains an inconsistent waiting Otherworldly Journey trigger-order question.", out var orderError))
        { error = orderError; return false; }

        var matchedQuestion = false;
        try
        {
            foreach (var (entry, ability) in entries)
            {
                var id = new AbilityInstanceId(entry.Ability);
                if (VoyagerStaffRecipe.IsProgram(ability))
                {
                    if (!Active(entry.Controller) || !ValidTriggerSource(entry.SourceCard, entry.Controller, VoyagerStaffRecipe.Printing, resolving: false)
                        || !HasSingleLockedCardTarget(entry, id, StackItemKind.ActivatedAbility, requireSourceBinding: true, allowSuspension: false)
                        || !locks.TryGetValue(id, out var staffSlots) || staffSlots.Length != 1) return false;
                    continue;
                }
                if (ability is ActivatedAbility spell)
                {
                    if (spell.Id is not { } spellId || !spellId.EndsWith(":spell", StringComparison.Ordinal)
                        || !HasSavedEntrySource(state, entry.SourceCard, spellId[..^6])
                        || !HasSingleLockedCardTarget(entry, id, StackItemKind.Spell, requireSourceBinding: true, allowSuspension: false)
                        || !locks.TryGetValue(id, out var slots) || slots.Length != 1) return false;
                    continue;
                }
                var run = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (state.Phase is not (nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup)) || entry.Kind != StackItemKind.TriggeredAbility
                    || OtherworldlyJourneyRecipe.TriggerSource(ability!) is not { } printing
                    || run is not { Id.Value: > 0, Targets.Count: 0, PlayerTargets.Count: 0, StackTargets.Count: 0, ChosenModes.Count: 0,
                        EventController: null, TriggerObject: { } captured }
                    || run.Id != id || run.Source.Value != entry.SourceCard || run.Controller != entry.Controller
                    || captured.Card == run.Source && printing != VoyagerStaffRecipe.Printing || !ValidTarget(captured, out var card)
                    || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)
                    || !ValidTriggerSource(entry.SourceCard, entry.Controller, printing, resolving: run.SuspendedDecisionId is not null)) return false;
                var key = JourneyStackKey(entry.Id, entry.SourceCard, entry.Controller, captured, printing);
                if (!bindings.Remove(key) || state.ModuleCounters[key] != (run.SuspendedDecisionId ?? 0)) return false;
                if (run.SuspendedDecisionId is not { } question) { if (!Active(entry.Controller)) return false; continue; }

                if (entry.Countered || !ReferenceEquals(state.Stack.LastOrDefault(), entry) || state.PendingDecisions.Count != 1
                    || questions is not [var request] || matchedQuestion || request.Id != question || request.Id <= 0 || request.Id >= state.NextDecisionId
                    || card is null || request.Player != card.Owner || !Active(card.Owner)
                    || request.AbilityId != JourneyEntryKey(id, captured.Card)
                    || request is not { Kind: nameof(DecisionKind.ChooseOne), MinSelections: 1, MaxSelections: 1, RequiresOrdering: false,
                        MoveToZone: null, TapOnArrival: false, OptionsJson: not null }
                    || _pool.Find(card.DefinitionId) is not { } targetDefinition) return false;
                if (BlackViseRecipe.Matches(targetDefinition))
                {
                    if (request.Prompt != BlackViseRecipe.EntryPrompt || !SavedBlackViseOpponentOptionsMatch(state, request)) return false;
                }
                else if (!ChosenTypeEntry.HasProgram(targetDefinition) || request.Prompt != ChosenTypeEntry.Prompt
                    || JsonSerializer.Deserialize<DecisionOption[]>(request.OptionsJson) is not { } options
                    || !options.SequenceEqual(ChosenTypeEntry.Options(captured.Card))) return false;
                matchedQuestion = true;
            }
        }
        catch (JsonException) { return false; }
        if (bindings.Count != 0 || matchedQuestion != (questions.Length == 1)) return false;
        error = null;
        return true;
    }
}
