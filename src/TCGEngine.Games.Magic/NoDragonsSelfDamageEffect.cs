// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"If you control no Dragons, [the spell] deals N damage to you." Read as the spell resolves.</summary>
internal sealed class NoDragonsSelfDamageEffect(int amount) : EffectComponent
{
    public override string Id => $"damage:you:{amount}:if-no-dragons";
    public override string Describe() => $"if you control no Dragons, deal {amount} damage to you";

    public override void Resolve(EffectContext ctx)
    {
        var dragons = ctx.State.Battlefields.Any(card => card.Controller == ctx.Controller
            && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)
            && MagicRules.HasCurrentSubtype(ctx.State, card.Id, "Dragon"));
        if (!dragons)
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, ctx.Controller, amount));
    }
}
