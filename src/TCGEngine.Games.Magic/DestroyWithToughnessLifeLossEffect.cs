// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class DestroyWithToughnessLifeLossEffect : EffectComponent
{
    public override string Id => "destroy_no_regen_with_life_loss:toughness";
    public override string Describe() => "Destroy the target without regeneration. You lose life equal to its toughness.";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { } target || target.Zone != ZoneId.Battlefield) return;
        var lastToughness = MagicRules.ToughnessOf(ctx.State, target);
        ctx.Runtime.DestroyPermanent(target.Id, "destroy target; it can't be regenerated", allowRegeneration: false);

        // If destruction is replaced, use the survivor's toughness after the attempt (CR 608.2h).
        var toughness = target.Zone == ZoneId.Battlefield ? MagicRules.ToughnessOf(ctx.State, target) : lastToughness;
        ctx.Runtime.LoseLife(ctx.Controller, Math.Max(0, toughness));
    }
}
