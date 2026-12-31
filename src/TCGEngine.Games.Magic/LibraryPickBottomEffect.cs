// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One immutable bounded look/hand and remainder placement instruction; taking a card is not drawing.</summary>
internal sealed class LibraryPickBottomEffect(int lookCount, bool putRestInGraveyard = false) : EffectComponent
{
    public int LookCount { get; } = lookCount is 2 or 3 or 4 ? lookCount : throw new ArgumentOutOfRangeException(nameof(lookCount));
    public bool PutRestInGraveyard { get; } = putRestInGraveyard;
    public override string Id => $"look-pick-{(PutRestInGraveyard ? "graveyard" : "bottom")}:{LookCount}";
    public override string Describe() => $"look at {LookCount}, put one into hand and the rest {(PutRestInGraveyard ? "into graveyard" : "on bottom")} in chosen order";

    public override void Resolve(EffectContext ctx)
    {
        var cards = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller)).Order.Take(LookCount).ToArray();
        ctx.Log($"{ctx.Controller} looks at up to {LookCount} cards.");
        if (cards.Length == 0) return;
        if (cards.Length == 1) { ctx.Runtime.MoveCard(cards[0], ZoneId.Of(ZoneKind.Hand, ctx.Controller)); return; }
        var request = new DecisionRequest(ctx.Runtime.NewDecisionId(), ctx.Controller, DecisionKind.ChooseOne,
            LibraryPickBottomRequest.Prompt(LookCount, cards.Select(card => ctx.State.Cards.GetDefinition(card).Name)),
            LibraryPickBottomRequest.OptionsFor(cards, PutRestInGraveyard), abilityId: LibraryPickBottomRequest.KeyFor(ctx.Resolution));
        if (PutRestInGraveyard) ctx.Resolution.SuspendForDecision(request.Id);
        ctx.Runtime.CreateDecision(request);
    }
}
