// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Two distinct selected creatures deal their current power as noncombat damage to the other.</summary>
public sealed class CreatureFightEffect : EffectComponent
{
    public override string Id => "creature-fight";
    public override string Describe() => FightSpellRecipe.Text;

    public override void Resolve(EffectContext ctx)
    {
        var first = ctx.TargetOrNull(0);
        var second = ctx.TargetOrNull(1);
        if (first is null || second is null || first.Id == second.Id
            || !IsCreature(ctx.State, first) || !IsCreature(ctx.State, second)) return;

        // CR 701.14: determine both amounts before either damage event; lethal damage does not
        // remove the other fighter before its return damage. Ordinary SBA runs after resolution.
        var firstPower = new TargetPower(0).Amount(ctx.State, ctx.Resolution);
        var secondPower = new TargetPower(1).Amount(ctx.State, ctx.Resolution);
        if (firstPower > 0)
            MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime, first.Id, second.Id, firstPower, Describe());
        if (secondPower > 0)
            MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime, second.Id, first.Id, secondPower, Describe());
    }

    private static bool IsCreature(MatchState state, CardInstance card) =>
        card.Zone.Kind == ZoneKind.Battlefield
        && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature);
}

/// <summary>The first target creature deals damage equal to its current power to the second (a one-sided fight).</summary>
public sealed class CreatureBiteEffect : EffectComponent
{
    public override string Id => "creature-bite";
    public override string Describe() => "target creature deals damage equal to its power to another target creature";

    public override void Resolve(EffectContext ctx)
    {
        var first = ctx.TargetOrNull(0);
        var second = ctx.TargetOrNull(1);
        if (first is null || second is null || first.Id == second.Id
            || first.Zone.Kind != ZoneKind.Battlefield || second.Zone.Kind != ZoneKind.Battlefield
            || !MagicRules.HasCurrentType(ctx.State, first.Id, MagicCardTypes.Creature)) return;
        var power = new TargetPower(0).Amount(ctx.State, ctx.Resolution);
        if (power > 0) MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime, first.Id, second.Id, power, Describe());
    }
}

/// <summary>The ability's own source and its target creature fight (CR 701.14); nothing happens if either has left.</summary>
public sealed class SourceFightEffect : EffectComponent
{
    public override string Id => "source-fight";
    public override string Describe() => "this creature fights target creature";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is not { Zone.Kind: ZoneKind.Battlefield } || ctx.State.Cards.TryGet(ctx.Resolution.Source) is not
                { Zone.Kind: ZoneKind.Battlefield } source || source.Id == target.Id
            || !MagicRules.HasCurrentType(ctx.State, source.Id, MagicCardTypes.Creature)
            || !MagicRules.HasCurrentType(ctx.State, target.Id, MagicCardTypes.Creature)) return;
        var sourcePower = Math.Max(0, MagicRules.PowerOf(ctx.State, source));
        var targetPower = Math.Max(0, MagicRules.PowerOf(ctx.State, target));
        if (sourcePower > 0) MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime, source.Id, target.Id, sourcePower, Describe());
        if (targetPower > 0) MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime, target.Id, source.Id, targetPower, Describe());
    }
}
