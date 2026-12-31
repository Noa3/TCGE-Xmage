// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Each player still in the game loses the fixed amount of life.</summary>
public sealed class LoseLifeEachPlayerEffect : EffectComponent
{
    public LoseLifeEachPlayerEffect(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        Amount = amount;
    }

    public int Amount { get; }
    public override string Id => $"lose-life-each-player:{Amount}";
    public override string Describe() => $"each player loses {Amount} life";

    public override void Resolve(EffectContext ctx)
    {
        // Capture this instruction's participants; ordinary state-based actions run afterward.
        var players = ctx.State.Players.Where(p => !p.HasLost).Select(p => p.Id).ToArray();
        foreach (var player in players)
            ctx.Runtime.LoseLife(player, Amount);
    }
}
