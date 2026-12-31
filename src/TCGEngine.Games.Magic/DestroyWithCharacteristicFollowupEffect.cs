// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Destruction followed by damage or life gain based on the legal target's characteristics.</summary>
internal sealed class DestroyWithCharacteristicFollowupEffect(DestroyWithCharacteristicFollowupEffect.Followup followup) : EffectComponent
{
    internal enum Followup { ThreeDamage, TwoDamageForNonbasic, ManaValueDamageWithoutRegeneration, LifeForSmallManaValue }

    public override string Id => $"destroy_with_characteristic_followup:{followup}";
    public override string Describe() => followup switch
    {
        Followup.ThreeDamage => "destroy the target and deal 3 damage to its controller",
        Followup.TwoDamageForNonbasic => "destroy the target and deal 2 damage to its controller if it was nonbasic",
        Followup.ManaValueDamageWithoutRegeneration => "destroy the target without regeneration and deal damage equal to its mana value to its controller",
        Followup.LifeForSmallManaValue => "destroy the target and gain 3 life if its mana value was 3 or less",
        _ => throw new InvalidOperationException("Unknown destruction follow-up."),
    };

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var lastController = target.Controller;
        var lastAmount = Amount(ctx.State, target);
        var noRegeneration = followup == Followup.ManaValueDamageWithoutRegeneration;
        ctx.Runtime.DestroyPermanent(target.Id, noRegeneration ? "destroy target; it can't be regenerated" : "destroy target",
            allowRegeneration: !noRegeneration);

        // CR 608.2h: use the surviving object, or its last battlefield facts if it moved.
        var survives = target.Zone == ZoneId.Battlefield;
        var amount = (int)Math.Clamp(survives ? Amount(ctx.State, target) : lastAmount, 0L, int.MaxValue);
        if (amount == 0) return;
        if (followup == Followup.LifeForSmallManaValue)
            ctx.Runtime.GainLife(ctx.Controller, amount);
        else
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller,
                survives ? target.Controller : lastController, amount));
    }

    private long Amount(MatchState state, CardInstance target) => followup switch
    {
        Followup.ThreeDamage => 3,
        Followup.TwoDamageForNonbasic => MagicRules.HasCurrentSupertype(state, target.Id, "Basic") ? 0 : 2,
        Followup.ManaValueDamageWithoutRegeneration => MagicPermanentManaValue.Of(state, target),
        Followup.LifeForSmallManaValue => MagicPermanentManaValue.Of(state, target) <= 3 ? 3 : 0,
        _ => throw new InvalidOperationException("Unknown destruction follow-up."),
    };
}
