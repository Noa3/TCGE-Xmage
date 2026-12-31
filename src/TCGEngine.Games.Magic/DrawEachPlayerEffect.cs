// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Each living player draws a fixed count in active-player turn order.</summary>
public sealed class DrawEachPlayerEffect(int count) : EffectComponent
{
    public int Count { get; } = count >= 0 ? count : throw new ArgumentOutOfRangeException(nameof(count));
    public override string Id => $"draw-each-player:{Count}";
    public override string Describe() => $"each player draws {Count} card(s)";

    public override void Resolve(EffectContext ctx)
    {
        var order = ctx.State.TurnOrder.ToArray();
        var start = Array.IndexOf(order, ctx.State.ActivePlayer);
        if (start < 0) throw new InvalidOperationException("The active player is missing from the draw turn order.");
        // CR 121.2c: finish the active player's draws before the next player's draws.
        // Magic's failed-draw hook defers elimination until ordinary post-resolution SBA.
        for (var offset = 0; offset < order.Length; offset++)
        {
            var player = order[(start + offset) % order.Length];
            if (ctx.State.Player(player).HasLost) continue;
            ctx.Log($"{player} is instructed to draw {Count} card(s).");
            ctx.Runtime.DrawCard(player, Count);
        }
    }
}
