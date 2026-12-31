// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The first selected creature deals its current power to the second, without return damage.</summary>
public sealed class CreaturePowerDamageEffect : EffectComponent
{
    internal bool AllowsPlaneswalker { get; init; }
    public override string Id => "creature-power-damage";
    public override string Describe() => AllowsPlaneswalker
        ? "The first target creature deals damage equal to its power to the target creature or planeswalker."
        : "The first target creature deals damage equal to its power to the second target creature.";

    public override void Resolve(EffectContext ctx)
    {
        var source = ctx.TargetOrNull(0);
        var recipient = ctx.TargetOrNull(1);
        if (source is null || recipient is null || source.Id == recipient.Id
            || source.Zone.Kind != ZoneKind.Battlefield || recipient.Zone.Kind != ZoneKind.Battlefield
            || !MagicRules.HasCurrentType(ctx.State, source.Id, MagicCardTypes.Creature)
            || !IsRecipientType(ctx.State, recipient.Id, AllowsPlaneswalker)) return;

        var power = new TargetPower(0).Amount(ctx.State, ctx.Resolution);
        if (power > 0)
            MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime, source.Id, recipient.Id, power, Describe());
    }

    internal static bool IsRecipientType(MatchState state, CardInstanceId id, bool allowsPlaneswalker) =>
        MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        || allowsPlaneswalker && MagicRules.HasCurrentType(state, id, MagicCardTypes.Planeswalker);
}
