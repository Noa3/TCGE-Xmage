// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A bounded intervening-if checked at collection and resolution, never at placement.</summary>
internal sealed class ControllerControlsPermanentCondition(MagicFilter filter) : ICondition
{
    public bool IsMet(EffectContext ctx) => ctx.State.Cards.All().Any(card =>
        card.Zone.Kind == ZoneKind.Battlefield && card.Controller == ctx.Controller
        && MagicCardTypes.IsPermanent(MagicRules.CurrentTypeSymbols(ctx.State, card.Id))
        && filter.Matches(ctx.State, card.Id, ctx.Controller));

    public string Describe() => "controller controls a matching permanent";
}
