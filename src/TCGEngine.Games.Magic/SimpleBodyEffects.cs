// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal enum CounterEachScope { All, Other, Attacking, WithCounter, AttackingWithCounter }

/// <summary>"put a +1/+1 counter on each [other / attacking] creature you control [with a +1/+1 counter on it]".</summary>
internal sealed class CounterOnEachCreatureEffect(CounterEachScope scope, string? subtype = null) : EffectComponent
{
    internal CounterEachScope Scope { get; } = scope;
    internal string? Subtype { get; } = subtype;
    public override string Id => $"counter-each:{Scope}" + (Subtype is not null ? ":" + Subtype : "");
    public override string Describe() => Subtype is not null
        ? $"put a +1/+1 counter on each {Subtype} you control"
        : $"put a +1/+1 counter on each creature you control ({Scope})";

    public override void Resolve(EffectContext ctx)
    {
        var creatures = ctx.State.Battlefields.Where(card => card.Controller == ctx.Controller
            && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)
            // Printed type words also count: Klingon is not in CreatureTypes.All, so the canonical
            // subtype set drops it (General Chang).
            && (Subtype is null || MagicRules.HasCurrentSubtype(ctx.State, card.Id, Subtype)
                || ctx.State.Cards.GetDefinition(card.Id).Types
                    .Any(type => type.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Any(word => string.Equals(word, Subtype, StringComparison.OrdinalIgnoreCase))))
            && Scope switch
            {
                CounterEachScope.Other => card.Id != ctx.Resolution.Source,
                CounterEachScope.Attacking => card.IsAttacking,
                CounterEachScope.WithCounter => card.CounterTotal(MagicCounters.PlusOnePlusOne) > 0,
                CounterEachScope.AttackingWithCounter => card.IsAttacking && card.CounterTotal(MagicCounters.PlusOnePlusOne) > 0,
                _ => true,
            }).Select(card => card.Id).ToArray();
        foreach (var creature in creatures) ctx.Runtime.AddCounter(creature, MagicCounters.PlusOnePlusOne, 1);
    }
}

/// <summary>"mill a card / two cards / three cards" (the controller's own library, CR 701.13).</summary>
internal sealed class MillSelfEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    /// <summary>When printed, stamps each milled card so a following choose-from-among-them instruction knows them.</summary>
    internal string? TagPrefix { get; init; }
    public override string Id => $"mill-self:{Count}" + (TagPrefix is null ? "" : ":" + TagPrefix);
    public override string Describe() => $"mill {Count}";

    public override void Resolve(EffectContext ctx)
    {
        var cards = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller)).Order.Take(Count).ToArray();
        if (TagPrefix is not null)
        {
            var tag = TagPrefix + ctx.Controller.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach (var id in cards) ctx.State.Cards.Get(id).Tags.Add(tag);
        }
        if (cards.Length > 0) ctx.Runtime.MillCardsTogether(ctx.Controller, cards);
    }
}

/// <summary>
/// "each opponent mills three cards", "each player mills two cards", "target player mills four cards" and the older wording
/// "puts the top N cards of their library into their graveyard" (CR 701.13): each named player mills N, in turn order.
/// </summary>
internal sealed class PlayersMillEffect(int count, string who) : EffectComponent
{
    internal const string Opponents = "each opponent", Everyone = "each player", Target = "target player";
    internal int Count { get; } = count;
    internal string Who { get; } = who;
    public override string Id => $"players-mill:{Who}:{Count}";
    public override string Describe() => $"{Who} mills {Count}";

    public override void Resolve(EffectContext ctx)
    {
        IEnumerable<PlayerId> players = Who switch
        {
            Target => ctx.PlayerTargetOrNull(0) is { } target ? [target.Id] : [],
            Opponents => ctx.State.OpponentsOf(ctx.Controller).Where(player => !player.HasLost).Select(player => player.Id),
            _ => ctx.State.Players.Where(player => !player.HasLost).Select(player => player.Id),
        };
        foreach (var player in players.ToArray())
        {
            var cards = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(Count).ToArray();
            if (cards.Length > 0) ctx.Runtime.MillCardsTogether(player, cards);
        }
    }
}

internal enum SweepFilter { All, Other, WithoutFlying, WithFlying }

/// <summary>"~ / it deals N damage to each [other] creature [with / without flying] [and each player]", dealt by the source.</summary>
internal sealed class SourceDamageSweepEffect(int amount, SweepFilter filter, bool players) : EffectComponent
{
    internal int Amount { get; } = amount;
    internal SweepFilter Filter { get; } = filter;
    internal bool Players { get; } = players;
    public override string Id => $"source-sweep:{Amount}:{Filter}:{Players}";
    public override string Describe() => $"deals {Amount} damage to each creature ({Filter}){(Players ? " and each player" : "")}";

    public override void Resolve(EffectContext ctx)
    {
        var source = ctx.Resolution.Source;
        var creatures = ctx.State.Battlefields.Where(card => MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)
            && Filter switch
            {
                SweepFilter.Other => card.Id != source,
                SweepFilter.WithoutFlying => !MagicRules.HasBlockingKeyword(ctx.State, card, MagicKeywords.Flying),
                SweepFilter.WithFlying => MagicRules.HasBlockingKeyword(ctx.State, card, MagicKeywords.Flying),
                _ => true,
            }).Select(card => card.Id).ToArray();
        if (creatures.Length > 0) MagicRules.DealSourceDamageToPermanents(ctx.State, ctx.Runtime, source, creatures, Amount, Describe());
        if (!Players) return;
        foreach (var player in ctx.State.Players.Where(player => !player.HasLost).Select(player => player.Id).ToArray())
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(source, ctx.Controller, player, Amount));
    }
}

/// <summary>"each player discards their hand[, then / and draws seven cards]".</summary>
internal sealed class EachPlayerWheelEffect(int draw) : EffectComponent
{
    internal int Draw { get; } = draw;
    public override string Id => $"each-player-wheel:{Draw}";
    public override string Describe() => Draw == 0 ? "each player discards their hand" : $"each player discards their hand, then draws {Draw} cards";

    public override void Resolve(EffectContext ctx)
    {
        var players = ctx.State.Players.Where(player => !player.HasLost).Select(player => player.Id).ToArray();
        var hands = players.SelectMany(player => ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order).ToArray();
        if (hands.Length > 0) ctx.Runtime.DiscardCardsTogether(hands);
        if (Draw > 0)
            foreach (var player in players) ctx.Runtime.DrawCard(player, Draw);
    }
}
