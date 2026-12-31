// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each opponent discards two cards unless they discard a nonland card." (Bandit's Talent): each
/// opponent in turn (active-player order) discards any two cards, or one nonland card. One pair
/// question per opponent as a resolution choice; who has already discarded rides as a tag on the
/// source (resolution-keyed), so a snapshot taken mid-question re-derives the same next chooser.
/// </summary>
internal sealed class OpponentDiscardUnlessEffect : ResolutionChoiceEffect
{
    private const string TagPrefix = "magic.bandit-discard:";

    private CardInstanceId _source;
    private long _resolutionId;

    public override string Id => "opponent-discard-unless-nonland";

    public override string Describe() => "each opponent discards two cards unless they discard a nonland card";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Discard two cards, or discard a nonland card.";

    internal override PlayerId? ChooserOf(MatchState state, AbilityResolution resolution)
    {
        var done = DonePlayers(state, resolution);
        foreach (var seat in SeatOrder(state))
            if (seat != resolution.Controller && !done.Contains(seat.Value) && !state.Player(seat).HasLost)
                return seat;
        return null;
    }

    private static IEnumerable<PlayerId> SeatOrder(MatchState state)
    {
        var active = state.ActivePlayer;
        return state.TurnOrder.SkipWhile(seat => seat != active).Concat(state.TurnOrder.TakeWhile(seat => seat != active));
    }

    private static HashSet<long> DonePlayers(MatchState state, AbilityResolution resolution) =>
        state.Cards.TryGet(resolution.Source) is { } source
            ? source.Tags.Where(tag => tag.StartsWith(TagPrefix + resolution.Id.Value.ToString(CultureInfo.InvariantCulture) + ":",
                    StringComparison.Ordinal))
                .Select(tag => long.TryParse(tag[(TagPrefix.Length + resolution.Id.Value.ToString(CultureInfo.InvariantCulture).Length + 1)..],
                    NumberStyles.None, CultureInfo.InvariantCulture, out var player) ? player : -1)
                .ToHashSet()
            : [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        _source = resolution.Source;
        _resolutionId = resolution.Id.Value;
        return OptionsFor(state, chooser);
    }

    private DecisionOption[] OptionsFor(MatchState state, PlayerId chooser)
    {
        var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, chooser)).Order
            .Select(id => state.Cards.Get(id)).OrderBy(card => card.Id.Value).ToArray();
        if (hand.Length == 0) return [new DecisionOption(DecisionOptions.Decline, "Discard nothing")];
        var options = new List<DecisionOption>();
        foreach (var card in hand)
        {
            var definition = state.Cards.GetDefinition(card.Id);
            if (!definition.HasType(MagicCardTypes.Land) || hand.Length < 2)
                options.Add(SetOption(state, [card.Id]));
        }
        for (var i = 0; i < hand.Length; i++)
            for (var j = i + 1; j < hand.Length; j++)
                options.Add(SetOption(state, [hand[i].Id, hand[j].Id]));
        if (options.Count == 0) options.Add(SetOption(state, hand.Select(card => card.Id).Take(2).ToArray()));
        return options.ToArray();

        static DecisionOption SetOption(MatchState state, IReadOnlyList<CardInstanceId> cards) => new(
            "set:" + string.Join(",", cards.Select(card => card.Value.ToString(CultureInfo.InvariantCulture))),
            string.Join(" and ", cards.Select(card => state.Cards.GetDefinition(card).Name)), cards[0]);
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        _source = source;
        return OptionsFor(state, controller);
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var chooser = ChooserOf(state, _source, _resolutionId) ?? controller;
        if (state.Cards.TryGet(_source) is { } sourceCard)
            sourceCard.Tags.Add($"{TagPrefix}{_resolutionId.ToString(CultureInfo.InvariantCulture)}:{chooser.Value.ToString(CultureInfo.InvariantCulture)}");
        foreach (var (card, _) in HeldMoves(state, controller, selected))
            runtime.MoveCard(card, ZoneId.Of(ZoneKind.Graveyard, state.Cards.Get(card).Owner));
    }

    private PlayerId? ChooserOf(MatchState state, CardInstanceId source, long resolutionId)
    {
        var done = state.Cards.TryGet(source) is { } card
            ? card.Tags.Where(tag => tag.StartsWith($"{TagPrefix}{resolutionId.ToString(CultureInfo.InvariantCulture)}:", StringComparison.Ordinal))
                .Select(tag => long.TryParse(tag[(TagPrefix.Length + resolutionId.ToString(CultureInfo.InvariantCulture).Length + 1)..],
                    NumberStyles.None, CultureInfo.InvariantCulture, out var player) ? player : -1).ToHashSet()
            : [];
        var controller = state.Cards.TryGet(source) is { } owner ? owner.Controller : PlayerId.None;
        foreach (var seat in SeatOrder(state))
            if (seat != controller && !done.Contains(seat.Value) && !state.Player(seat).HasLost)
                return seat;
        return null;
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected is [var chosen] && chosen.StartsWith("set:", StringComparison.Ordinal)
            ? chosen["set:".Length..].Split(',').Select(part => (new CardInstanceId(long.Parse(part, CultureInfo.InvariantCulture)), ZoneKind.Graveyard)).ToArray()
            : [];

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        [new OpponentDiscardUnlessEffect()];
}

/// <summary>"If that player has one or fewer cards in hand, they lose 2 life." (Bandit's Talent level 2).</summary>
internal sealed class EventPlayerLoseLifeIfHandAtMostEffect(int maxHand, int amount) : EffectComponent, IEventPlayerEffect
{
    internal int MaxHand { get; } = maxHand;
    internal int Amount { get; } = amount;

    public override string Id => $"event-player-loses-if-hand-at-most:{MaxHand}:{Amount}";

    public override string Describe() => $"that player loses {Amount} life if they have {MaxHand} or fewer cards in hand";

    public override void Resolve(EffectContext context)
    {
        if (EventPlayer.Of(context) is not { } player) return;
        if (context.State.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Count <= MaxHand)
            context.Runtime.LoseLife(player, Amount);
    }
}

/// <summary>"Draw an additional card for each opponent who has one or fewer cards in hand." (Bandit's Talent level 3).</summary>
internal sealed class DrawPerLowHandOpponentEffect(int maxHand) : EffectComponent
{
    internal int MaxHand { get; } = maxHand;

    public override string Id => $"draw-per-low-hand-opponent:{MaxHand}";

    public override string Describe() => $"draw an additional card for each opponent who has {MaxHand} or fewer cards in hand";

    public override void Resolve(EffectContext context)
    {
        var count = context.State.OpponentsOf(context.Controller)
            .Count(opponent => context.State.Zone(ZoneId.Of(ZoneKind.Hand, opponent.Id)).Order.Count <= MaxHand);
        if (count > 0)
        {
            context.Log($"{context.Controller} draws {count} card(s).");
            context.Runtime.DrawCard(context.Controller, count);
        }
    }
}
