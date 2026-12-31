// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The terminal private selection of two hand cards, with a separate next-draw-first order.</summary>
internal sealed class HandLibraryTopEffect : EffectComponent
{
    public override string Id => "handToLibraryTop:2";
    public override string Describe() => "put two cards from your hand on top of your library in any order";

    public override void Resolve(EffectContext ctx) => Resolve(ctx, null);

    public void Resolve(EffectContext ctx, PlayerId? sourceOwner, long? sourceVersion = null)
    {
        var hand = HandLibraryTopRequest.CurrentHand(ctx.State, ctx.Controller);
        if (hand.Count == 0) return;
        var count = Math.Min(2, hand.Count);
        ctx.Log($"{ctx.Controller} is instructed to put {count} card(s) from hand on top of their library.");
        ctx.Runtime.CreateDecision(new DecisionRequest(ctx.Runtime.NewDecisionId(), ctx.Controller,
            DecisionKind.ChooseCard, $"Choose {count} hand card(s) to put on top of your library.",
            hand.Select(id => new DecisionOption(HandLibraryTopRequest.OptionId(id), ctx.State.Cards.GetDefinition(id).Name, id)).ToArray(),
            count, count, HandLibraryTopRequest.KeyFor(ctx.Resolution, sourceOwner, sourceVersion)));
    }
}
