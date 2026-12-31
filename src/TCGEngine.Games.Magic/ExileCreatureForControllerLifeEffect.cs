// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exiles one creature, then pays its battlefield controller from its last battlefield power.</summary>
public sealed class ExileCreatureForControllerLifeEffect : EffectComponent
{
    private static readonly ExileEffect Exile = new();
    public override string Id => "exile-creature-controller-life";
    public override string Describe() => "exile target creature; its controller gains life equal to its power";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null) return;
        // CR 608.2h: leaving the battlefield removes live bonuses and can change control metadata.
        // Capture the last battlefield facts before the real zone movement, not from the exiled card.
        var controller = target.Controller;
        var life = Math.Max(0, MagicRules.PowerOf(ctx.State, target)); // CR 107.1b: no negative life gain.
        Exile.Resolve(ctx);
        ctx.Runtime.GainLife(controller, life);
    }
}
