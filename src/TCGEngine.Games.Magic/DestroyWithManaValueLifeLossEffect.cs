// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class DestroyWithManaValueLifeLossEffect : EffectComponent
{
    public override string Id => "destroy_with_life_loss:mana_value";
    public override string Describe() => "Destroy the target. You lose life equal to its mana value.";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { } target || target.Zone != ZoneId.Battlefield) return;
        var lastManaValue = MagicPermanentManaValue.Of(ctx.State, target);
        ctx.Runtime.DestroyPermanent(target.Id, "destroy target");

        // CR 608.2h: use the surviving object's current value, or its last battlefield value.
        var manaValue = target.Zone == ZoneId.Battlefield ? MagicPermanentManaValue.Of(ctx.State, target) : lastManaValue;
        ctx.Runtime.LoseLife(ctx.Controller, (int)Math.Clamp(manaValue, 0L, int.MaxValue));
    }
}
