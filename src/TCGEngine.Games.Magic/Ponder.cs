// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Look at the top three cards of your library, then put them back in any order. You may shuffle your
/// library. Draw a card." (Ponder): one ResolutionChoiceEffect in two phases, because a program's trailing
/// question is the only one the suspension machinery carries. Phase one orders the top cards; a tag on the
/// spell card (magic.ponder:&lt;resolution&gt;) marks phase two, the may-shuffle question, whose answer is
/// followed by the draw. The prompt is constant across phases (the Scavenger pattern) so the recomputed
/// question validation matches both.
/// </summary>
internal sealed class PonderEffect : ResolutionChoiceEffect
{
    internal const string PhaseTagPrefix = "magic.ponder:";
    private const string Shuffle = "shuffle", Keep = "keep";

    public override string Id => "ponder";
    public override string Describe() => "look at the top three cards, put them back in any order, then draw a card";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override bool LooksAtLibrary => true;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Look at the top cards of your library, put them back in any order, then choose whether to shuffle.";

    private static string TagFor(AbilityResolution resolution) =>
        FormattableString.Invariant($"{PhaseTagPrefix}{resolution.Id.Value}");

    private static CardInstanceId[] Top(MatchState state, PlayerId controller, int count) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(count).ToArray();

    private static bool InPhaseTwo(MatchState state, AbilityResolution resolution) =>
        state.Cards.TryGet(resolution.Source) is { } source && source.Tags.Contains(TagFor(resolution));

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (InPhaseTwo(state, resolution))
            return [new DecisionOption(Shuffle, "Shuffle your library"), new DecisionOption(Keep, "Leave your library as is")];
        var cards = Top(state, chooser, 3);
        if (cards.Length == 0) return [new DecisionOption("order:", "No cards to order")];
        return [.. Permutations(Enumerable.Range(1, cards.Length).ToArray())
            .Select(order => new DecisionOption("order:" + string.Join(',', order),
                "Top to bottom: " + string.Join(", ", order.Select(i => state.Cards.GetDefinition(cards[i - 1]).Name)), cards[order[0] - 1]))];
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        // The phase-aware overload above is what Resolve and validation use; this shape exists for the base contract.
        [new DecisionOption("order:", "Look at the top cards of your library")];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var choice = selected[0];
        if (choice == Shuffle)
        {
            runtime.Shuffle(ZoneId.Of(ZoneKind.Library, controller));
            runtime.Log($"{controller} shuffles their library.");
            return;
        }
        if (choice == Keep || !choice.StartsWith("order:", StringComparison.Ordinal)) return;
        var rest = choice["order:".Length..];
        if (rest.Length == 0) return;
        var cards = Top(state, controller, 3);
        var order = rest.Split(',').Select(index => cards[int.Parse(index, CultureInfo.InvariantCulture) - 1]).ToArray();
        if (cards.Length > 1) runtime.ReorderLibraryPrefix(controller, cards, order, []);
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count > 0 && selected[0].StartsWith("order:", StringComparison.Ordinal)
            ? [new PonderPhaseEffect(), this]
            : [new DrawCardsEffect(1)];

    private static IEnumerable<int[]> Permutations(int[] values)
    {
        if (values.Length == 0) { yield return []; yield break; }
        foreach (var first in values)
            foreach (var tail in Permutations(values.Where(value => value != first).ToArray()))
                yield return new[] { first }.Concat(tail).ToArray();
    }

    /// <summary>Marks the spell card so the re-asked PonderEffect knows the ordering phase is done.</summary>
    private sealed class PonderPhaseEffect : EffectComponent
    {
        public override string Id => "ponder-phase";
        public override string Describe() => "then choose whether to shuffle";
        public override void Resolve(EffectContext context)
        {
            if (context.State.Cards.TryGet(context.Resolution.Source) is { } source)
                source.Tags.Add(TagFor(context.Resolution));
        }
    }
}
