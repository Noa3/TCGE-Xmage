// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exiles the target, then grants a fixed amount to its battlefield controller.</summary>
public sealed class ExileCreatureForFixedControllerLifeEffect : EffectComponent
{
    private static readonly ExileEffect Exile = new();
    public int Amount { get; }
    public ExileCreatureForFixedControllerLifeEffect(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        Amount = amount;
    }
    public override string Id => "exile-creature-controller-fixed-life";
    public override string Describe() => $"exile target creature; its controller gains {Amount} life";
    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null) return;
        // Capture the recipient from the battlefield object before the zone-change callback.
        var controller = target.Controller;
        Exile.Resolve(ctx);
        ctx.Runtime.GainLife(controller, Amount);
    }
}
