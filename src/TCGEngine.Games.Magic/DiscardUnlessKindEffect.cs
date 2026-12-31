// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Then discard two cards unless you discard a &lt;kind&gt; card" (Thirst for Knowledge): on resolution the
/// controller either discards one matching card alone, or discards any two cards. Each option is one combination.
/// </summary>
internal sealed class DiscardUnlessKindEffect(int discardCount, string kindPhrase) : ResolutionChoiceEffect
{
    internal int DiscardCount { get; } = discardCount;
    /// <summary>The printed unless phrase, e.g. "an artifact card" or "a creature card with flying".</summary>
    internal string KindPhrase { get; } = kindPhrase;

    public override string Id => $"discard-unless-kind:{DiscardCount}:{KindPhrase}";
    public override string Describe() => $"discard {DiscardCount} cards unless you discard {KindPhrase}";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        $"Discard {DiscardCount} cards unless you discard {KindPhrase}: choose one matching card to discard alone, or any two cards.";

    /// <summary>The card-kind test the unless phrase names, or null when it is not a plain kind ("unless you attacked this turn" is another shape).</summary>
    internal static Func<CardDefinition, bool>? MatcherOf(string phrase)
    {
        // Steamcore Scholar's two-sided phrase: an instant or sorcery, or a creature card with flying.
        if (phrase is "an instant or sorcery card or a creature card with flying")
            return card => card.HasType(MagicCardTypes.Instant) || card.HasType(MagicCardTypes.Sorcery)
                || card.HasType(MagicCardTypes.Creature) && card.HasKeyword(MagicKeywords.Flying);
        var kind = phrase.StartsWith("an ", StringComparison.Ordinal) ? phrase[3..]
            : phrase.StartsWith("a ", StringComparison.Ordinal) ? phrase[2..] : phrase;
        var noun = kind.EndsWith(" card", StringComparison.Ordinal) ? kind[..^" card".Length] : kind;
        return noun == kind ? null : TopCardsPickEffect.KindMatcher(noun);
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order.ToArray();
        var matches = MatcherOf(KindPhrase);
        if (matches is null) return [];
        var options = new List<DecisionOption>();
        foreach (var card in hand)
            if (matches(state.Cards.GetDefinition(card)))
                options.Add(new DecisionOption($"one:{card.Value}", $"Discard {state.Cards.GetDefinition(card).Name} (the matching card alone)", card));
        for (var i = 0; i < hand.Length; i++)
            for (var j = i + 1; j < hand.Length; j++)
                options.Add(new DecisionOption($"pair:{hand[i].Value},{hand[j].Value}",
                    $"Discard {state.Cards.GetDefinition(hand[i]).Name} and {state.Cards.GetDefinition(hand[j]).Name}", hand[i]));
        // One card in hand and it does not match: discarding it is the only way to discard at all.
        if (options.Count == 0 && hand.Length == 1)
            options.Add(new DecisionOption($"one:{hand[0].Value}", $"Discard {state.Cards.GetDefinition(hand[0]).Name}", hand[0]));
        return [.. options];
    }

    private static CardInstanceId[] SelectedCards(IReadOnlyList<string> selected) =>
        selected is not [var choice] ? []
            : choice[(choice.IndexOf(':') + 1)..].Split(',')
                .Select(id => new CardInstanceId(long.Parse(id, NumberStyles.None, CultureInfo.InvariantCulture))).ToArray();

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var cards = SelectedCards(selected)
            .Where(card => state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Hand }).ToArray();
        if (cards.Length > 0) runtime.DiscardCardsTogether(cards);
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        SelectedCards(selected).Select(card => (card, ZoneKind.Graveyard));
}

/// <summary>
/// "Then that player discards two cards unless they discard a land card." (Compulsive Research):
/// the DiscardUnlessKind choice, but the player target answers and discards from their own hand.
/// </summary>
internal sealed class TargetPlayerDiscardUnlessKindEffect(int discardCount, string kindPhrase) : ResolutionChoiceEffect
{
    internal int DiscardCount { get; } = discardCount;
    internal string KindPhrase { get; } = kindPhrase;

    public override string Id => $"target-player-discard-unless-kind:{DiscardCount}:{KindPhrase}";
    public override string Describe() => $"that player discards {DiscardCount} cards unless they discard {KindPhrase}";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        $"Discard {DiscardCount} cards unless you discard {KindPhrase}: choose one matching card to discard alone, or any two cards.";

    internal override PlayerId? ChooserOf(AbilityResolution resolution) =>
        resolution.PlayerTargets is [var target, ..] ? target : resolution.Controller;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, chooser)).Order.ToArray();
        var matches = DiscardUnlessKindEffect.MatcherOf(KindPhrase);
        if (matches is null) return [];
        var options = new List<DecisionOption>();
        foreach (var card in hand)
            if (matches(state.Cards.GetDefinition(card)))
                options.Add(new DecisionOption($"one:{card.Value}", $"Discard {state.Cards.GetDefinition(card).Name} (the matching card alone)", card));
        for (var i = 0; i < hand.Length; i++)
            for (var j = i + 1; j < hand.Length; j++)
                options.Add(new DecisionOption($"pair:{hand[i].Value},{hand[j].Value}",
                    $"Discard {state.Cards.GetDefinition(hand[i]).Name} and {state.Cards.GetDefinition(hand[j]).Name}", hand[i]));
        if (options.Count == 0 && hand.Length == 1)
            options.Add(new DecisionOption($"one:{hand[0].Value}", $"Discard {state.Cards.GetDefinition(hand[0]).Name}", hand[0]));
        return [.. options];
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var choice]) return;
        var cards = choice[(choice.IndexOf(':') + 1)..].Split(',')
            .Select(id => new CardInstanceId(long.Parse(id, NumberStyles.None, CultureInfo.InvariantCulture)))
            .Where(card => state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Hand }).ToArray();
        if (cards.Length > 0) runtime.DiscardCardsTogether(cards);
    }
}
