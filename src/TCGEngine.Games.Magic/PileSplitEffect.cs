// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Reveal the top N cards of your library. An opponent separates those cards into two piles. Put one pile into your hand and
/// the other into your graveyard." (Fact or Fiction) and "Reveal the top N cards of your library and separate them into two
/// piles. An opponent chooses one of those piles. Put that pile into your hand and the other into your graveyard." (Steam
/// Augury): two questions on resolution, asked by different players. The separation is recorded on the resolving source as a
/// tag for this resolution, so the second question (which pile) is recomputed from the state like any other.
/// The separating or choosing opponent is the first living opponent after the controller in seat order.
/// </summary>
internal sealed partial class PileSplitEffect(int count, bool opponentSeparates) : ResolutionChoiceEffect
{
    private const string TagPrefix = "magic.pile-split:";
    internal int Count { get; } = count;
    internal bool OpponentSeparates { get; } = opponentSeparates;
    public override string Id => $"pile-split:{Count}:{OpponentSeparates}";
    public override string Describe() => OpponentSeparates
        ? $"reveal the top {Count} cards of your library; an opponent separates them into two piles; put one pile into your hand and the other into your graveyard"
        : $"reveal the top {Count} cards of your library and separate them into two piles; an opponent chooses one; put that pile into your hand and the other into your graveyard";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override bool LooksAtLibrary => true;

    [GeneratedRegex(@"\Areveal the top (?<n>two|three|four|five|six|seven) cards of your library\. An opponent separates those cards into two piles\. Put one pile into your hand and the other into your graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentSeparatesText();

    [GeneratedRegex(@"\Areveal the top (?<n>two|three|four|five|six|seven) cards of your library and separate them into two piles\. An opponent chooses one of those piles\. Put that pile into your hand and the other into your graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentChoosesText();

    /// <summary>The effect of a whole lower-case body without its final period, or null.</summary>
    internal static PileSplitEffect? Read(string body) =>
        OpponentSeparatesText().Match(body) is { Success: true } separates ? new PileSplitEffect(Number(separates.Groups["n"].Value), true)
        : OpponentChoosesText().Match(body) is { Success: true } chooses ? new PileSplitEffect(Number(chooses.Groups["n"].Value), false)
        : null;

    private static int Number(string word) => word switch
    {
        "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, _ => 7,
    };

    private static string TagFor(AbilityResolution resolution) => TagPrefix + resolution.Id.Value.ToString(CultureInfo.InvariantCulture) + ":";

    // "<resolution>:<owner>:<indexes of the first pile>" on the resolving source (one resolution waits at a time).
    private static string? Split(MatchState state, CardInstanceId source) =>
        state.Cards.TryGet(source)?.Tags.FirstOrDefault(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal)) is { } tag
            && tag[TagPrefix.Length..].Split(':') is [_, _, var indexes] ? indexes : null;

    // The library's owner: the controller of the resolving source.
    private static PlayerId Owner(MatchState state, CardInstanceId source, PlayerId fallback) =>
        state.Cards.TryGet(source) is { } card ? card.Controller : fallback;

    private static PlayerId? Opponent(MatchState state, PlayerId controller)
    {
        var seats = state.Players.Select(player => player.Id).ToList();
        var at = seats.IndexOf(controller);
        for (var step = 1; step < seats.Count; step++)
            if (state.Players.First(player => player.Id == seats[(at + step) % seats.Count]) is { HasLost: false } living) return living.Id;
        return null;
    }

    internal override PlayerId? ChooserOf(MatchState state, AbilityResolution resolution)
    {
        var separated = Split(state, resolution.Source) is not null;
        // Fact or Fiction: the opponent separates, then the controller picks. Steam Augury: the reverse.
        return separated == OpponentSeparates ? resolution.Controller : Opponent(state, resolution.Controller);
    }

    private CardInstanceId[] Top(MatchState state, PlayerId owner) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, owner)).Order.Take(Count).ToArray();

    private string Names(MatchState state, CardInstanceId[] cards, IEnumerable<int> indexes) =>
        string.Join(", ", indexes.Select(index => state.Cards.GetDefinition(cards[index - 1]).Name)) is { Length: > 0 } names ? names : "nothing";

    // The prompt cannot see the source; the options name the cards.
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Separate the revealed cards into two piles (choose the first pile), or choose the pile that goes to the hand.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var cards = Top(state, Owner(state, source, controller));
        if (cards.Length == 0) return [];
        var all = Enumerable.Range(1, cards.Length).ToArray();
        if (Split(state, source) is { } split)
        {
            var first = Parse(split);
            var second = all.Except(first).ToArray();
            return [new DecisionOption("pile:1", "Pile 1: " + Names(state, cards, first)), new DecisionOption("pile:2", "Pile 2: " + Names(state, cards, second))];
        }
        var options = new List<DecisionOption>();
        for (var mask = 0; mask < 1 << cards.Length; mask++)
        {
            var pile = all.Where(index => (mask & (1 << (index - 1))) != 0).ToArray();
            options.Add(new DecisionOption("split:" + string.Join(',', pile), $"{Names(state, cards, pile)} | {Names(state, cards, all.Except(pile))}"));
        }
        return [.. options];
    }

    private static int[] Parse(string indexes) =>
        indexes.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(index => int.Parse(index, CultureInfo.InvariantCulture)).ToArray();

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        // The separating answer is recorded by FollowUp (RecordSplitEffect, which knows the resolution).
        if (!selected[0].StartsWith("pile:", StringComparison.Ordinal)) return;
        // The stack entry was popped before Apply; the source card carries this resolution's split and the library's owner.
        if (state.Cards.All().FirstOrDefault(card => card.Tags.Any(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal))) is not { } source) return;
        var tag = source.Tags.First(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal));
        source.Tags.Remove(tag);
        var parts = tag[TagPrefix.Length..].Split(':');
        if (parts.Length != 3 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ownerValue)) return;
        var owner = new PlayerId(ownerValue);
        var cards = Top(state, owner);
        var first = Parse(parts[2]);
        var chosenFirst = selected[0] == "pile:1";
        for (var index = 1; index <= cards.Length; index++)
            runtime.MoveCard(cards[index - 1], first.Contains(index) == chosenFirst ? ZoneId.Of(ZoneKind.Hand, owner) : ZoneId.Of(ZoneKind.Graveyard, owner));
        runtime.Log($"{owner} puts pile {(chosenFirst ? 1 : 2)} into their hand and the other into their graveyard.");
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected[0].StartsWith("split:", StringComparison.Ordinal) ? [new RecordSplitEffect(selected[0]["split:".Length..]), this] : [];

    /// <summary>Records the separation (and the library's owner) on the source for this resolution, before the pile question.</summary>
    private sealed class RecordSplitEffect(string split) : EffectComponent
    {
        public override string Id => "pile-split-record";
        public override string Describe() => "separate the revealed cards into two piles";
        public override void Resolve(EffectContext context)
        {
            if (context.State.Cards.TryGet(context.Resolution.Source) is { } source)
                source.Tags.Add(TagFor(context.Resolution) + context.Resolution.Controller.Value.ToString(CultureInfo.InvariantCulture) + ":" + split);
        }
    }
}
