// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class DestroyWithLifeGainEffect(DestroyWithLifeGainEffect.Measure measure, bool noRegeneration) : EffectComponent
{
    internal enum Measure { Power, Toughness, ManaValueForController }

    private string Quantity => measure switch
    {
        Measure.Power => "power",
        Measure.Toughness => "toughness",
        _ => "mana value",
    };

    public override string Id => $"{(noRegeneration ? "destroy_no_regen" : "destroy")}_with_life_gain:{Quantity}";
    public override string Describe() => $"Destroy the target{(noRegeneration ? " without regeneration" : "")}. "
        + $"{(measure == Measure.ManaValueForController ? "Its controller gains" : "You gain")} life equal to its {Quantity}.";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var lastController = target.Controller;
        var lastAmount = Amount(ctx.State, target);
        var reason = noRegeneration ? "destroy target; it can't be regenerated" : "destroy target";
        ctx.Runtime.DestroyPermanent(target.Id, reason, allowRegeneration: !noRegeneration);

        // A surviving permanent can change characteristics during the attempt (e.g. it stops attacking on regeneration).
        // If it left the battlefield, read the old object, not the card in its destination zone (CR 608.2h).
        var survives = target.Zone == ZoneId.Battlefield;
        var amount = (int)Math.Clamp(survives ? Amount(ctx.State, target) : lastAmount, 0L, int.MaxValue);
        var player = measure == Measure.ManaValueForController
            ? (survives ? target.Controller : lastController) : ctx.Controller;
        if (amount > 0) ctx.Runtime.GainLife(player, amount);
    }

    private long Amount(MatchState state, CardInstance target) => measure switch
    {
        Measure.Power => MagicRules.PowerOf(state, target),
        Measure.Toughness => MagicRules.ToughnessOf(state, target),
        _ => MagicPermanentManaValue.Of(state, target),
    };
}
