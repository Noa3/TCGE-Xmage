// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Each living player other than the controller draws one card in active-player turn order.</summary>
public sealed class DrawOtherPlayersEffect : EffectComponent
{
    public override string Id => "draw-other-players:1";
    public override string Describe() => "each other player draws a card";

    public override void Resolve(EffectContext ctx)
    {
        var order = ctx.State.TurnOrder;
        var start = order.ToList().IndexOf(ctx.State.ActivePlayer);
        if (start < 0) throw new InvalidOperationException("The active player is missing from the draw turn order.");
        // CR 121.2c orders this instruction's recipients; the preceding self-draw is separate.
        for (var offset = 0; offset < order.Count; offset++)
        {
            var player = order[(start + offset) % order.Count];
            if (player == ctx.Controller || ctx.State.Player(player).HasLost) continue;
            ctx.Log($"{player} is instructed to draw a card.");
            ctx.Runtime.DrawCard(player);
        }
    }
}
