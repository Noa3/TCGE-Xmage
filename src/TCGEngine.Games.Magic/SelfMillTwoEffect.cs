// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Mandatory self-mill followed by the owner's CR404.3 order choice for the public two-card group.</summary>
internal sealed class SelfMillTwoEffect : EffectComponent
{
    public override string Id => "selfMill:2";
    public override string Describe() => "mill two cards";

    public override void Resolve(EffectContext ctx)
    {
        var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller));
        // Place the whole physical-card prefix before publishing its moves; short libraries mill as many as possible.
        var cards = library.Order.Where(id => !ctx.State.Cards.Get(id).IsToken).Take(2).ToArray();
        ctx.Runtime.MillCardsTogether(ctx.Controller, cards);
        ctx.Log($"{ctx.Controller} mills {cards.Length} cards.");
        if (cards.Length != 2) return;
        ctx.Runtime.CreateDecision(new DecisionRequest(ctx.Runtime.NewDecisionId(), ctx.Controller,
            DecisionKind.ChooseOne, "Mill 2: choose graveyard order before drawing.",
            [new DecisionOption("first-top", "Put card 1 above card 2", cards[0]),
             new DecisionOption("second-top", "Put card 2 above card 1", cards[1])],
            abilityId: SelfMillTwoRequest.KeyFor(ctx.Resolution)));
    }
}
