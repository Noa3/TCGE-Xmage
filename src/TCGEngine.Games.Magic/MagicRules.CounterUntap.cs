// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class CounterUntapLandsEffect(int maximum, string countText, string cardName, string decisionPrefix) : EffectComponent
{
    internal const string RewindPrefix = "magic.rewind-untap:";
    internal const string UnwindPrefix = "magic.unwind-untap:";
    internal int Maximum { get; } = maximum;
    internal string Prompt => $"{cardName}: Choose up to {countText} lands to untap.";
    internal string Key(long ability) => FormattableString.Invariant($"{decisionPrefix}{ability}");
    internal string ChoiceLog(PlayerId player) => $"{player} may {Describe()}.";
    public override string Id => $"untap_up_to_{countText}_lands";
    public override string Describe() => $"untap up to {countText} lands";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("The untap choice needs its resolving stack entry.");
}

public sealed partial class MagicRules
{
    private static bool IsCounterUntapQuestion(string? key) => key is not null
        && (key.StartsWith(CounterUntapLandsEffect.RewindPrefix, StringComparison.Ordinal)
            || key.StartsWith(CounterUntapLandsEffect.UnwindPrefix, StringComparison.Ordinal));

    private static DecisionOption[] CounterUntapOptions(MatchState state) => state.Battlefields
        .Where(card => card.IsTapped && HasCurrentType(state, card.Id, MagicCardTypes.Land))
        .OrderBy(card => card.Id.Value)
        .Select(card => new DecisionOption(FormattableString.Invariant($"land:{card.Id.Value}"),
            card.IsFaceDown ? "Face-down permanent" : state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    private static DecisionRequest CounterUntapQuestion(StackEntry entry, DecisionId id, CounterUntapLandsEffect effect, DecisionOption[] options) =>
        new(id, entry.Controller, DecisionKind.ChooseCard, effect.Prompt, options, 0, Math.Min(effect.Maximum, options.Length), effect.Key(entry.Ability.Value));

    private static bool OfferCounterUntaps(EffectContext context, StackEntry entry, CounterUntapLandsEffect effect)
    {
        var options = CounterUntapOptions(context.State);
        if (options.Length == 0) return false;
        context.Log(effect.ChoiceLog(entry.Controller));
        var id = context.Runtime.NewDecisionId();
        entry.Resolution.SuspendForDecision(id);
        context.State.PushStack(entry);
        context.State.PriorityPlayer = PlayerId.None;
        context.Runtime.CreateDecision(CounterUntapQuestion(entry, id, effect, options));
        return true;
    }

    private static StackEntry? CounterUntapEntryFor(MatchState state, DecisionRequest request) =>
        state.Stack.LastOrDefault() is { Kind: StackItemKind.Spell, Countered: false } entry
        && SpellRestrictionRecipe.CounterUntapOf(entry.Resolution.Ability) is { } effect
        && entry.Resolution.SuspendedDecision == request.Id && entry.Controller == request.Player
        && request.AbilityId == effect.Key(entry.Ability.Value) ? entry : null;

    private DecisionValidation ValidateCounterUntapAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        return CounterUntapEntryFor(state, request) is not null && !IsMatchConcluded(state)
            && request.Options.SequenceEqual(CounterUntapOptions(state))
            ? DecisionValidation.Ok : DecisionValidation.Fail("The resolving land untap choice is no longer available.");
    }

    private DecisionValidation ApplyCounterUntapAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var entry = CounterUntapEntryFor(state, request)!; // Validated before applying the action.
        var selected = answer.SelectedOptionIds.ToHashSet(StringComparer.Ordinal);
        var lands = request.Options.Where(option => selected.Contains(option.Id)).Select(option => option.Card!.Value).ToArray();
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        runtime.UntapTogether(lands);
        CompleteResolution(state, entry, runtime);
        GivePriority(state, state.ActivePlayer, runtime);
        return DecisionValidation.Ok;
    }

    private void ReconcileCounterUntapDeparture(MatchState state, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault() is not { } entry || entry.Resolution.SuspendedDecision is not { } id
            || state.FindPendingDecision(id) is not { } request || CounterUntapEntryFor(state, request) != entry
            || SpellRestrictionRecipe.CounterUntapOf(entry.Resolution.Ability) is not { } effect) return;
        var terminal = IsMatchConcluded(state);
        if (terminal || state.Player(entry.Controller).HasLost)
        {
            state.RemovePendingDecision(id);
            state.PopStack();
            if (state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } source)
                RemoveDepartedCardFromGame(state, source);
            if (terminal) _terminalResolutionDeparture = state;
            else GivePriority(state, state.ActivePlayer, runtime);
            return;
        }
        var options = CounterUntapOptions(state);
        if (options.Length == 0)
        {
            // Concession removed every eligible land. Finish without prompting again.
            ApplyCounterUntapAnswer(state, request, new DecisionAnswer(id, []), runtime);
            return;
        }
        if (!request.Options.SequenceEqual(options))
            state.ReplacePendingDecisions(state.PendingDecisions.Select(question => question.Id == id
                ? CounterUntapQuestion(entry, id, effect, options) : question).ToArray());
    }

    private bool HasValidCounterUntapContinuation(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry,
        ICardAbility ability, ResolutionSerializer.PlainResolution resolution, CounterUntapLandsEffect effect)
    {
        if (resolution.StackTargets is not [{ Value: > 0 } target] || target.Value == entry.Id || resolution.Log is null
            || state.Cards.Where(card => card.Id == entry.SourceCard).ToArray() is not [{ IsFaceDown: false } source]
            || source.Controller != entry.Controller || !HasUniqueSavedPhysicalSpell(state, entry, source)) return false;
        var questions = state.PendingDecisions.Where(question => question.AbilityId == effect.Key(entry.Ability)).ToArray();
        if (resolution.SuspendedDecisionId is not { } id) return questions.Length == 0 && resolution.Log.Count == 0;
        if (entry.Countered || !ReferenceEquals(entry, state.Stack.LastOrDefault()) || id <= 0 || id >= state.NextDecisionId
            || resolution.Log.LastOrDefault() != effect.ChoiceLog(entry.Controller) || state.PriorityPlayer != PlayerId.None
            || !state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
            || state.PendingDecisions.Count != 1 || questions is not [var question] || question.Id != id
            || question.Player != entry.Controller || question.Kind != nameof(DecisionKind.ChooseCard) || question.Prompt != effect.Prompt
            || question.MinSelections != 0 || question.RequiresOrdering || question.MoveToZone is not null || question.TapOnArrival
            || state.PendingPayments.Count != 0 || question.OptionsJson is null
            || !HasValidSurvivingCounterTarget(state, target, ability, entry.Controller)
            || EntryTargetProjection(state) is not { } projected) return false;
        var options = CounterUntapOptions(projected);
        return options.Length > 0 && question.MaxSelections == Math.Min(effect.Maximum, options.Length)
            && JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson) is { } savedOptions && savedOptions.SequenceEqual(options);
    }
}
