// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Until end of turn, target creature gains trample and gets +1/+0 for each card
/// you've drawn this turn." (Fists of Flame): trample plus power scaled by the controller's
/// drawn-this-turn count (the resource mirror of MagicRules._drawsThisTurn), read as the
/// spell resolves — after its own cantrip draw.</summary>
internal sealed class DrawnCountPumpEffect : EffectComponent
{
    public override string Id => "magic:drawn-count-target-pump:trample:+1/+0";
    public override string Describe() =>
        "target creature gains trample and gets +1/+0 for each card you've drawn this turn until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var count = context.State.Player(context.Controller).Resources[InterveningIfGate.CardsDrawnTurnKey];
        if (count > 0)
            context.Runtime.AddCounterModifier(target.Id,
                new StatModifier("power", count, context.Resolution.Source.ToString(), context.State.TurnNumber));
        GrantKeywordUntilEndOfTurnEffect.TryGrant(target, MagicKeywords.Trample, context.State.TurnNumber);
        context.Log($"{MagicCardNames.Name(context, target)} gets +{count}/+0 and gains trample until end of turn.");
    }
}
