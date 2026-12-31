// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "[that player / target player / you] discard(s) N card(s) at random" (CR 701.9b): the cards are chosen with the
/// engine's deterministic random source, so replay and restore reproduce the same discard.
/// </summary>
internal sealed class DiscardAtRandomEffect(int count, string? whom) : EffectComponent
{
    internal DiscardAtRandomEffect(IDynamicValue count, string? whom) : this(0, whom) => Value = count;

    internal int Count { get; } = count;
    internal IDynamicValue Value { get; private set; } = new StaticValue(count);
    internal string? Whom { get; } = whom;
    public override string Id => Value is StaticValue ? $"discard-random:{Count}:{Whom ?? "self"}" : $"discard-random:{Value.Describe()}:{Whom ?? "self"}";
    public override string Describe() => (Whom switch
    {
        null => "discard", "target player" => "target player discards", DrawCardsEffect.EventPlayer => "that player discards",
        "opponent" => "each opponent discards", _ => Whom + " discards",
    }) + (Value is StaticValue ? (Count == 1 ? " a card at random" : $" {Count} cards at random") : $" {Value.Describe()} cards at random");

    public override void Resolve(EffectContext ctx)
    {
        var players = Whom switch
        {
            null => [ctx.Controller],
            "target player" => ctx.PlayerTargetOrNull(0) is { } target ? [target.Id] : [],
            DrawCardsEffect.EventPlayer => ctx.Resolution.EventController?.Player is { IsValid: true } player ? [player] : [],
            "opponent" => ctx.State.OpponentsOf(ctx.Controller).Where(opponent => !opponent.HasLost).Select(opponent => opponent.Id).ToArray(),
            _ => Array.Empty<PlayerId>(),
        };
        foreach (var player in players)
        {
            var hand = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToList();
            var count = Math.Max(0, Value.Amount(ctx.State, ctx.Resolution));
            var chosen = new List<CardInstanceId>();
            for (var pick = 0; pick < count && hand.Count > 0; pick++)
            {
                var index = ctx.Runtime.Rng.NextUnbiasedInt(hand.Count);
                chosen.Add(hand[index]);
                hand.RemoveAt(index);
            }
            if (chosen.Count > 0) ctx.Runtime.DiscardCardsTogether(chosen);
        }
    }
}

/// <summary>"Discard a card at random" as an activation cost (CR 701.9b): chosen by the engine's random source as it is paid.</summary>
internal sealed record RandomDiscardCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "discard a card at random";

    /// <summary>
    /// The card an Oathbreaker match already picked for this payment from the same random draw (its owner was asked before the
    /// discard, MagicRules.OathbreakerCostMoves.cs); set only around that one activation and taken by its payment.
    /// </summary>
    [ThreadStatic] internal static CardInstanceId? Predrawn;

    internal static void Pay(MatchState state, IEffectRuntime runtime, PlayerId player)
    {
        var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray();
        if (hand.Length == 0) throw new InvalidOperationException("A card must be in hand before paying a random discard.");
        var predrawn = Predrawn;
        Predrawn = null;
        if (predrawn is { } picked && !hand.Contains(picked))
            throw new InvalidOperationException("The card picked in advance for this random discard is no longer in that hand.");
        var card = predrawn ?? hand[runtime.Rng.NextUnbiasedInt(hand.Length)];
        runtime.DiscardCardsTogether([card]);
        runtime.Log("A card was discarded at random as an activation cost.");
    }
}
