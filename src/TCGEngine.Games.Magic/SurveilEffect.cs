// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Surveil N (CR 701.25) for N from 1 to 3, alone or among other instructions: its controller looks at the top N cards and
/// answers one private question naming which of them go to the graveyard and the order of the rest. The resolution waits on
/// the stack (suspended) until the answer and then performs what follows.
/// </summary>
internal sealed class SurveilEffect : EffectComponent
{
    public SurveilEffect(int count)
    {
        if (count is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(count));
        Count = count;
    }

    internal int Count { get; }
    public override string Id => $"surveil-n:{Count}";
    public override string Describe() => $"surveil {Count}";

    public override void Resolve(EffectContext context)
    {
        var cards = SurveilChoice.Look(context.State, context.Controller, Count);
        context.Log($"{context.Controller} surveils {Count}.");
        // "Whenever you surveil" (PlayerActionTriggers).
        context.Runtime.ReportPlayerAction(context.Controller, "surveil");
        if (cards.Length == 0) return;
        var question = new DecisionRequest(context.Runtime.NewDecisionId(), context.Controller, DecisionKind.ChooseOne,
            SurveilChoice.Prompt(context.State, cards), SurveilChoice.Options(cards), 1, 1, SurveilChoice.KeyFor(context.Resolution));
        context.Resolution.SuspendForDecision(question.Id);
        context.Runtime.CreateDecision(question);
    }
}

internal static class SurveilChoice
{
    internal const string Prefix = "magic.surveil-n:";

    internal sealed record Placement(int[] Top, int[] Graveyard)
    {
        internal string Id => $"top:{string.Join(',', Top)}|graveyard:{string.Join(',', Graveyard)}";
        internal string Label => $"Top: {(Top.Length == 0 ? "none" : string.Join(',', Top))}; graveyard: {(Graveyard.Length == 0 ? "none" : string.Join(',', Graveyard))}.";
    }

    internal static IEnumerable<Placement> Placements(int count)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var permutation in Permutations(Enumerable.Range(1, count).ToArray()))
            for (var top = count; top >= 0; top--)
            {
                var plan = new Placement(permutation.Take(top).ToArray(), permutation.Skip(top).Order().ToArray());
                if (seen.Add(plan.Id)) yield return plan;
            }
    }

    private static IEnumerable<int[]> Permutations(int[] values)
    {
        if (values.Length == 0) { yield return []; yield break; }
        foreach (var first in values)
            foreach (var tail in Permutations(values.Where(value => value != first).ToArray()))
                yield return new[] { first }.Concat(tail).ToArray();
    }

    internal static CardInstanceId[] Look(MatchState state, PlayerId player, int count) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(count).ToArray();

    internal static DecisionOption[] Options(CardInstanceId[] cards) => Placements(cards.Length)
        .Select(plan => new DecisionOption(plan.Id, plan.Label, cards[plan.Top.Concat(plan.Graveyard).First() - 1])).ToArray();

    internal static string Prompt(MatchState state, CardInstanceId[] cards) =>
        $"Surveil {cards.Length}: " + string.Join("; ", cards.Select((card, index) => $"{index + 1} — {state.Cards.GetDefinition(card).Name}"));

    internal static string KeyFor(AbilityResolution resolution) => $"{Prefix}{resolution.Id.Value}";
    internal static bool IsChoice(DecisionRequest question) => question.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static StackEntry? EntryFor(MatchState state, DecisionRequest question)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Kind: StackItemKind.TriggeredAbility or StackItemKind.ActivatedAbility or StackItemKind.Spell, Countered: false }
            && entry.Controller == question.Player && entry.Resolution.Controller == question.Player
            && state.TryGetPlayer(question.Player, out var player) && !player.HasLost
            && entry.Resolution.Id.Value > 0 && question.AbilityId == KeyFor(entry.Resolution)
            && entry.Resolution.SuspendedDecision == question.Id
            && NestedProgram.Find<SurveilEffect>(entry.Resolution.Ability.Effects) is not null ? entry : null;
    }

    internal static CardInstanceId[]? CurrentLook(MatchState state, DecisionRequest question)
    {
        if (EntryFor(state, question) is not { } entry || NestedProgram.Find<SurveilEffect>(entry.Resolution.Ability.Effects) is not { } effect
            || question.Kind != DecisionKind.ChooseOne || question.MinSelections != 1 || question.MaxSelections != 1
            || question.RequiresOrdering || question.MoveToZone is not null || question.TapOnArrival) return null;
        var cards = Look(state, question.Player, effect.Count);
        return cards.Length > 0 && question.Prompt == Prompt(state, cards) && question.Options.SequenceEqual(Options(cards)) ? cards : null;
    }

    internal static bool OffersCurrentCard(MatchState state, DecisionRequest question, CardInstanceId card) =>
        CurrentLook(state, question)?.Contains(card) == true;

    internal static DecisionValidation Validate(MatchState state, DecisionRequest question, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(question, answer);
        if (!shape.Success) return shape;
        return CurrentLook(state, question) is not null ? DecisionValidation.Ok
            : DecisionValidation.Fail("The resolving surveil is no longer waiting for this answer.");
    }
}
