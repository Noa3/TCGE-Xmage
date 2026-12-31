// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"You and target opponent each draw N cards." Draws happen in turn order from the active player (CR 101.4).</summary>
internal sealed class YouAndTargetDrawEffect(int count) : EffectComponent
{
    public override string Id => $"you_and_target_draw:{count}";
    public override string Describe() => $"you and target opponent each draw {count} cards";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } target)
        {
            ctx.Log("The target player is gone.");
            return;
        }
        var order = new[] { ctx.Controller, target.Id }.Distinct()
            .OrderBy(player => (ctx.State.TurnOrder.ToList().IndexOf(player) - ctx.State.TurnOrder.ToList().IndexOf(ctx.State.ActivePlayer)
                + ctx.State.TurnOrder.Count) % ctx.State.TurnOrder.Count);
        foreach (var player in order) ctx.Runtime.DrawCard(player, count);
    }
}

/// <summary>"Deals damage to target player equal to the number of cards in that player's hand," read as the spell resolves.</summary>
internal sealed class HandSizeDamageToTargetPlayerEffect : EffectComponent
{
    public override string Id => "damage:target-player:hand-size";
    public override string Describe() => "deal damage to target player equal to the number of cards in their hand";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } target) return;
        var amount = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, target.Id)).Count;
        if (amount > 0)
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, target.Id, amount));
    }
}

/// <summary>"Deals damage to each player equal to twice the number of nonbasic lands that player controls."</summary>
internal sealed class NonbasicLandDamageToEachPlayerEffect : EffectComponent
{
    public override string Id => "damage:each-player:twice-nonbasic-lands";
    public override string Describe() => "deal damage to each player equal to twice the number of nonbasic lands that player controls";

    public override void Resolve(EffectContext ctx)
    {
        // Every amount is fixed from the current board before any damage is dealt.
        var amounts = ctx.State.TurnOrder.Select(player => (Player: player, Amount: 2 * ctx.State.Battlefields.Count(card =>
            card.Controller == player && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Land)
            && !MagicRules.HasCurrentSupertype(ctx.State, card.Id, "Basic")))).ToArray();
        foreach (var (player, amount) in amounts.Where(item => item.Amount > 0))
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, player, amount));
    }
}
