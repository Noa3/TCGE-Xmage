// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The selected creature, not this spell, is both the damage source and recipient.</summary>
public sealed class CreatureSelfPowerDamageEffect : EffectComponent
{
    public override string Id => "creature-self-power-damage";
    public override string Describe() => "Target creature deals damage to itself equal to its power.";

    public override void Resolve(EffectContext ctx)
    {
        var creature = ctx.TargetOrNull(0);
        if (creature is not { Zone.Kind: ZoneKind.Battlefield }
            || !MagicRules.HasCurrentType(ctx.State, creature.Id, MagicCardTypes.Creature)) return;
        var amount = new TargetPower(0).Amount(ctx.State, ctx.Resolution);
        if (amount <= 0) return;
        // Capture current colors, damage keywords and controller through the existing damage path.
        var dealt = MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime,
            creature.Id, creature.Id, amount, Describe());
        if (dealt > 0) ctx.Log($"{MagicCardNames.Name(ctx, creature)} deals {dealt} damage to itself.");
    }
}
