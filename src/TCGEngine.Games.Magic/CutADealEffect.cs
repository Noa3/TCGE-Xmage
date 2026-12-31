// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each opponent draws a card, then you draw a card for each opponent who
/// drew a card this way." (Cut a Deal): opponents draw first (in seat
/// order); the caster then draws one per opponent who actually drew.
/// </summary>
internal sealed class CutADealEffect : EffectComponent
{
    public override string Id => "cut-a-deal:opponents-draw-you-draw";
    public override string Describe() =>
        "each opponent draws a card; you draw a card for each opponent who drew a card this way";

    public override void Resolve(EffectContext context)
    {
        var state = context.State;
        var drew = 0;
        foreach (var opponent in context.Runtime.OpponentsOf(context.Controller))
        {
            var before = state.Zone(ZoneId.Of(ZoneKind.Hand, opponent)).Order.Count;
            context.Runtime.DrawCard(opponent, 1);
            if (state.Zone(ZoneId.Of(ZoneKind.Hand, opponent)).Order.Count > before) drew++;
        }
        if (drew > 0)
            context.Runtime.DrawCard(context.Controller, drew);
        context.Log(FormattableString.Invariant($"{drew} opponent(s) drew a card; drawing {drew}."));
    }
}
