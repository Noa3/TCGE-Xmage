// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Double ~'s power until end of turn." (Tifa Lockhart, Devilish Valet): the source's power as this resolves is added
/// again as a turn-bound modifier, so later pumps and counters are not folded into the doubling (CR 613.4c).
/// </summary>
internal sealed class DoubleSourcePowerUntilEndOfTurnEffect : EffectComponent
{
    public override string Id => "double-source-power";
    public override string Describe() => "double this creature's power until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var power = MagicRules.PowerOf(context.State, source);
        if (power == 0) return;
        context.Runtime.AddCounterModifier(source.Id, new StatModifier("power", power, source.Id.ToString(), context.State.TurnNumber));
        context.Log($"{MagicCardNames.Name(context, source)}'s power is doubled until end of turn.");
    }
}
