// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string MemoryLapseChoicePrefix = "magic.commander.counter-library:";
    private const string MemoryLapsePhasePrefix = "magic.counter-library-phase:";
    private const string RemandChoicePrefix = "magic.commander.counter-hand:";
    private const string RemandPhasePrefix = "magic.counter-hand-phase:";

    private static bool IsCounterDestinationChoice(string? key) => key is not null
        && (key.StartsWith(MemoryLapseChoicePrefix, StringComparison.Ordinal) || key.StartsWith(RemandChoicePrefix, StringComparison.Ordinal));
    private static CounterSpellDestinationEffect? CounterDestinationOf(ICardAbility? ability) => ability?.Effects switch
    {
        [CounterSpellDestinationEffect { ToHand: false } effect] => effect,
        [CounterSpellDestinationEffect { ToHand: true } effect, DrawCardsEffect { Count: 1, Who: null }] => effect,
        _ => null,
    };
    private static bool IsRemand(ICardAbility? ability) => CounterDestinationOf(ability) is { ToHand: true };

    private static string CounterDestinationChoiceKey(long entry, long target, long card, PlayerId casterOwner, bool toHand) =>
        FormattableString.Invariant($"{(toHand ? RemandChoicePrefix : MemoryLapseChoicePrefix)}{entry}:{target}:{card}:{casterOwner.Value}");
    private static string CounterDestinationPhaseKey(long entry, long target, bool toHand) =>
        FormattableString.Invariant($"{(toHand ? RemandPhasePrefix : MemoryLapsePhasePrefix)}{entry}:{target}");
    private static string CounterDestinationPrompt(bool toHand) => toHand ? CommanderHandReplacementPrompt : CommanderLibraryReplacementPrompt;
    private static DecisionOption[] CounterDestinationOptions(CardInstanceId card, bool toHand) => toHand
        ? CommanderDrawReplacementOptions(card)
        : [new(CommanderLibraryReplacementOption, "Put into command zone instead", card),
            new(DecisionOptions.Decline, "Put on top of owner's library", card)];

    private static bool TryReadCounterDestinationOwner(string key, out PlayerId owner)
    {
        owner = PlayerId.None;
        if (!int.TryParse(key.AsSpan(key.LastIndexOf(':') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            return false;
        owner = new PlayerId(value);
        return owner.IsValid;
    }

    private bool OfferCounterDestinationReplacement(EffectContext context, StackEntry entry, CounterSpellDestinationEffect effect)
    {
        if (Commander is null || context.StackTargetOrNull(0) is not { Kind: StackItemKind.Spell, Countered: false } target
            || context.State.Cards.TryGet(target.SourceCard) is not { Zone.Kind: ZoneKind.Stack } card
            || !Commander.IsDesignatedCommander(card.Id) || context.State.Player(card.Owner).HasLost
            || SpellRestrictionRecipe.PreventsCounter(context.State, target)
            || context.State.Cards.TryGet(entry.SourceCard) is not { } source) return false;

        // Park before the atomic counter-and-move. No priority or other instruction runs before the answer.
        var decision = context.Runtime.NewDecisionId();
        entry.Resolution.SuspendForDecision(decision);
        context.State.PushStack(entry);
        context.Runtime.CreateDecision(new DecisionRequest(decision, card.Owner, DecisionKind.YesNo,
            CounterDestinationPrompt(effect.ToHand), CounterDestinationOptions(card.Id, effect.ToHand),
            abilityId: CounterDestinationChoiceKey(entry.Id.Value, target.Id.Value, card.Id.Value, source.Owner, effect.ToHand)));
        return true;
    }

    private static bool IsCounterDestinationContinuation(StackEntry entry, DecisionRequest request) =>
        CounterDestinationOf(entry.Resolution.Ability) is not null && entry.Resolution.SuspendedDecision == request.Id
        && IsCounterDestinationChoice(request.AbilityId);

    private DecisionValidation ValidateCounterDestinationAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        if (state.Stack.LastOrDefault() is not { Kind: StackItemKind.Spell, Countered: false } entry
            || !IsCounterDestinationContinuation(entry, request) || CounterDestinationOf(entry.Resolution.Ability) is not { } effect
            || entry.Resolution.StackTargets is not [var targetId]
            || state.Stack.FirstOrDefault(e => e.Id == targetId) is not { Kind: StackItemKind.Spell, Countered: false } target
            || state.Cards.TryGet(target.SourceCard) is not { Zone.Kind: ZoneKind.Stack } card
            || Commander?.IsDesignatedCommander(card.Id) != true || card.Owner != request.Player
            || state.Player(card.Owner).HasLost || SpellRestrictionRecipe.PreventsCounter(state, target)
            || !TryReadCounterDestinationOwner(request.AbilityId!, out var sourceOwner)
            || (state.Cards.TryGet(entry.SourceCard) is { } physical ? physical.Owner != sourceOwner
                : !state.TryGetPlayer(sourceOwner, out var departed) || !departed.HasLost)
            || request.AbilityId != CounterDestinationChoiceKey(entry.Id.Value, target.Id.Value, card.Id.Value, sourceOwner, effect.ToHand)
            || !request.Options.SequenceEqual(CounterDestinationOptions(card.Id, effect.ToHand)))
            return DecisionValidation.Fail("The Commander destination is no longer bound to the countered spell.");
        return DecisionValidator.Validate(request, answer);
    }

    private DecisionValidation ApplyCounterDestinationAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateCounterDestinationAnswer(state, request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        var entry = state.PopStack()!;
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
        CounterDestinationOf(entry.Resolution.Ability)!.Resolve(context, answer.SelectedOptionIds[0] != DecisionOptions.Decline);
        FinishCounterDestination(context, entry, request);
        return DecisionValidation.Ok;
    }

    private void FinishCounterDestination(EffectContext context, StackEntry entry, DecisionRequest request)
    {
        // CR 608.2m: a departed target owner doesn't undo the start of resolution. A surviving
        // Remand controller still draws; a departed controller cannot perform that instruction.
        if (IsRemand(entry.Resolution.Ability) && !context.State.Player(entry.Controller).HasLost
            && TryReadCounterDestinationOwner(request.AbilityId!, out var sourceOwner))
            ExecuteResolutionEffects(entry.Resolution.Ability.Effects.Skip(1), context, entry, sourceOwner);
        else
            CompleteResolution(context.State, entry, context.Runtime);
    }

    private bool ReconcileCounterDestinationDeparture(MatchState state, IEffectRuntime runtime)
    {
        if (!state.Players.Any(player => player.HasLost)) return false;
        var request = state.PendingDecisions.SingleOrDefault(question => IsCounterDestinationChoice(question.AbilityId));
        if (request is null) return false;
        var terminal = ResolveOutcome(state).Concluded;
        if (!terminal && !state.Player(request.Player).HasLost) return false;
        state.RemovePendingDecision(request.Id);
        if (state.Stack.LastOrDefault() is { } entry && IsCounterDestinationContinuation(entry, request))
        {
            state.PopStack();
            if (!terminal) FinishCounterDestination(new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry, request);
            else if (state.Cards.TryGet(entry.SourceCard) is { } card) RemoveDepartedCardFromGame(state, card);
        }
        return terminal;
    }

    private static void CaptureCounterDestinationState(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack)
            if (CounterDestinationOf(entry.Resolution.Ability) is { } effect && entry.Resolution.StackTargets is [var target])
            {
                var decision = entry.Resolution.SuspendedDecision;
                var draws = effect.ToHand && decision is { } id && state.FindPendingDecision(id) is { } question
                    && IsCommanderDrawReplacement(question);
                // Queued = zero, target destination = positive, draw replacement = negative.
                counters[CounterDestinationPhaseKey(entry.Id.Value, target.Value, effect.ToHand)] = (draws ? -1 : 1) * (decision?.Value ?? 0);
            }
    }

    private bool TryValidateCounterDestinationSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid Memory Lapse or Remand resolution or Commander continuation.";
        var phases = state.ModuleCounters.Keys.Where(k => k.StartsWith(MemoryLapsePhasePrefix, StringComparison.Ordinal)
            || k.StartsWith(RemandPhasePrefix, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var questions = state.PendingDecisions.Where(q => IsCounterDestinationChoice(q.AbilityId)).ToArray();
        var foundChoice = false;
        try
        {
            foreach (var entry in state.Stack)
            {
                var ability = ParseCardAbility(entry.AbilityJson);
                var sources = state.Cards.Where(card => card.Id == entry.SourceCard).ToArray();
                var effect = CounterDestinationOf(ability);
                if (effect is null && !sources.Any(card => _pool.Find(card.DefinitionId)?.Name is SpellRestrictionRecipe.MemoryLapse or SpellRestrictionRecipe.Remand)) continue;
                if (effect is null || ability is null || entry.Kind != StackItemKind.Spell || sources.Length > 1
                    || entry.Id <= 0 || entry.SourceCard <= 0 || state.Stack.Count(e => e.Id == entry.Id || e.Ability == entry.Ability || e.SourceCard == entry.SourceCard) != 1
                    || ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default) is not
                        { Id.Value: > 0, Targets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0, StackTargets: [{ Value: > 0 } target] } saved
                    || target.Value == entry.Id || saved.Id.Value != entry.Ability || saved.Source.Value != entry.SourceCard || saved.Controller != entry.Controller) return false;
                var phaseKey = CounterDestinationPhaseKey(entry.Id, target.Value, effect.ToHand);
                if (!phases.Remove(phaseKey)) return false;
                var phase = state.ModuleCounters[phaseKey];

                var source = sources.SingleOrDefault();
                if (source is not null && (source.IsFaceDown || source.Controller != entry.Controller || !HasUniqueSavedPhysicalSpell(state, entry, source)
                    || _pool.Find(source.DefinitionId) is not { } definition || !SpellRestrictionRecipe.Accept(_pool, definition)
                    || !ReferenceEquals(_pool.SpellEntryOf(source.DefinitionId), ability))) return false;
                if (saved.SuspendedDecisionId is not { } decision)
                {
                    if (source is null || phase != 0 || effect.ToHand && state.PendingDecisions.Any(q => q.AbilityId?.StartsWith(
                        FormattableString.Invariant($"{CommanderDrawReplacementPrefix}{entry.Ability}:"), StringComparison.Ordinal) == true)) return false;
                    continue;
                }
                if (Commander is null || entry.Countered || !ReferenceEquals(entry, state.Stack.LastOrDefault())
                    || decision <= 0 || decision >= state.NextDecisionId || state.PendingDecisions.Count != 1 || state.PendingPayments.Count != 0
                    || state.PendingDecisions is not [var q] || q.Id != decision || q.Kind != nameof(DecisionKind.YesNo)
                    || q.MinSelections != 1 || q.MaxSelections != 1
                    || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival || q.OptionsJson is null
                    || q.AbilityId is null || !TryReadCounterDestinationOwner(q.AbilityId, out var owner)
                    || (source is not null ? source.Owner != owner : owner == q.Player
                        || !state.Players.Any(p => p.Id == owner.Value && p.HasLost)
                        || state.Zones.Any(z => z.Order.Contains(entry.SourceCard)))
                    || !state.Players.Any(p => p.Id == q.Player.Value && !p.HasLost)
                    || MatchResolver.Resolve(state.Players.Count, state.Players.Where(p => !p.HasLost).Select(p => new PlayerId(p.Id)).ToArray(), Seating, Teams).Concluded) return false;
                if (phase == decision && IsCounterDestinationChoice(q.AbilityId))
                {
                    if (q.Prompt != CounterDestinationPrompt(effect.ToHand)
                        || !IsSavedCounterDestinationTarget(state, entry, target, q, owner, effect.ToHand)) return false;
                    foundChoice = true;
                }
                else if (!effect.ToHand || phase != -decision || !IsSavedRemandDraw(state, entry, ability, target, q, owner)) return false;
            }
        }
        catch (JsonException) { return false; }
        if (phases.Count != 0 || questions.Length != (foundChoice ? 1 : 0)) return false;
        error = null;
        return true;
    }

    private bool IsSavedCounterDestinationTarget(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry, StackItemId target,
        MatchSnapshot.SnapshotDecision question, PlayerId sourceOwner, bool toHand)
    {
        if (state.Stack.Where(e => e.Id == target.Value).ToArray() is not [{ Kind: StackItemKind.Spell, Countered: false } spell]
            || state.Cards.Where(c => c.Id == spell.SourceCard).ToArray() is not [{ IsToken: false } card]
            || card.Owner != question.Player || !HasUniqueSavedPhysicalSpell(state, spell, card)
            || state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(new(card.Id))) != 1
            || question.AbilityId != CounterDestinationChoiceKey(entry.Id, spell.Id, card.Id, sourceOwner, toHand)
            || JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson!) is not { } options
            || !options.SequenceEqual(CounterDestinationOptions(new(card.Id), toHand))
            || ParseCardAbility(spell.AbilityJson) is not { } ability
            || ResolutionSerializer.DeserializeResolution(spell.ResolutionJson, JsonSerializerOptions.Default) is not { } saved
            || saved.Source.Value != spell.SourceCard || saved.Id.Value != spell.Ability || saved.Controller != spell.Controller
            || EntryTargetProjection(state) is not { } projected) return false;
        var resolution = new AbilityResolution(saved.Id, ability, saved.Source, saved.Controller,
            saved.Targets, saved.ChosenModes, saved.StackTargets, saved.PlayerTargets);
        return !SpellRestrictionRecipe.PreventsCounter(projected,
            new StackEntry(target, saved.Source, saved.Id, spell.Description, spell.Controller, resolution));
    }

    private bool IsSavedRemandDraw(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry, ICardAbility ability,
        StackItemId target, MatchSnapshot.SnapshotDecision question, PlayerId sourceOwner)
    {
        if (question.Player != entry.Controller || question.Prompt != CommanderHandReplacementPrompt
            || JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson!) is not [{ Card: { } commander }, _]
                options || !options.SequenceEqual(CommanderDrawReplacementOptions(commander))) return false;
        var move = state.ModuleCounters.GetValueOrDefault(CommanderReturnStateKey(commander, "move"));
        return question.AbilityId == CommanderDrawBaseKey(entry.Ability, commander, move, sourceOwner.Value.ToString(CultureInfo.InvariantCulture))
            && HasSavedCommanderDrawLibraryObject(state, question.Player, commander, move)
            && HasValidSurvivingCounterTarget(state, target, ability, entry.Controller);
    }
}
