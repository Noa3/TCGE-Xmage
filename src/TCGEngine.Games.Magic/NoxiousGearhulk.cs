// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may destroy another target creature. If a creature is destroyed this way, you gain life equal to
/// its toughness." (Noxious Gearhulk): destroy the one target; only when it actually leaves the
/// battlefield that way, gain life equal to its toughness as it last existed (CR 608.2h).
/// </summary>
internal sealed class DestroyTargetGainLifeEffect : EffectComponent
{
    public override string Id => "destroy-gain-life-toughness";
    public override string Describe() => "destroy target creature; gain life equal to its toughness";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null)
        {
            ctx.Log("Destroy effect had no legal target.");
            return;
        }
        var name = MagicCardNames.Name(ctx, target);
        var toughness = Math.Max(0, MagicRules.ToughnessOf(ctx.State, target));
        ctx.Runtime.DestroyPermanent(target.Id, Describe(), allowRegeneration: true);
        if (ctx.State.Cards.TryGet(target.Id) is { Zone.Kind: ZoneKind.Battlefield })
        {
            ctx.Log("The target creature was not destroyed.");
            return;
        }
        ctx.Log($"Destroy {name}.");
        if (toughness > 0)
        {
            ctx.Runtime.GainLife(ctx.Controller, toughness);
            ctx.Log($"{ctx.Controller} gains {toughness} life.");
        }
    }
}
