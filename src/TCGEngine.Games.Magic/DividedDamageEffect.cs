// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Two damage with its unique positive division fixed by the declared recipient count.</summary>
public sealed class DividedDamageEffect : EffectComponent
{
    public override string Id => "divided-damage:2:one-or-two";
    public override string Describe() => "deal 2 damage divided among one or two targets";

    public override void Resolve(EffectContext context)
    {
        // Keep the declared slot count even when a recipient is now illegal (CR 608.2b).
        // Damage assigned to an illegal target must not be redistributed to a surviving one.
        var count = context.Resolution.Targets.Count + context.Resolution.PlayerTargets.Count;
        if (count is not (1 or 2)) return;
        var amount = 2 / count;
        for (var slot = 0; slot < context.Resolution.Targets.Count; slot++)
        {
            if (context.TargetOrNull(slot) is not { } target) continue;
            MagicRules.DealSourceDamageToPermanent(context.State, context.Runtime,
                context.Resolution.Source, target.Id, amount, Describe());
        }
        for (var slot = 0; slot < context.Resolution.PlayerTargets.Count; slot++)
        {
            if (context.PlayerTargetOrNull(slot) is not { HasLost: false } player) continue;
            context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source,
                context.Controller, player.Id, amount));
        }
    }
}
