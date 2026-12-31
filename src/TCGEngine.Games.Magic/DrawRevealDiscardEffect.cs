// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Draw a card and reveal it. If it isn't a land card, discard it." (Sindbad, Fa'adiyah Seer):
/// one draw, the drawn card revealed, and then discarded unless it is a land card.
/// </summary>
/// <remarks>
/// The drawn card is the one that appeared in the hand during this resolution, because the draw
/// instruction is the only thing that can have put it there. A draw replacement that sends the
/// card somewhere else means the card was never drawn, so there is nothing to reveal or discard.
/// The discard goes through <see cref="IEffectRuntime.MoveCard"/> from hand to graveyard, which is
/// what the zone-change hook already records as a discard (CR 701.8a).
/// </remarks>
internal sealed class DrawRevealDiscardUnlessLandEffect : EffectComponent
{
    public override string Id => "draw-reveal-discard-unless-land";

    public override string Describe() => "draw a card and reveal it; discard it unless it's a land card";

    public override void Resolve(EffectContext context)
    {
        var hand = context.State.Zone(ZoneId.Of(ZoneKind.Hand, context.Controller));
        var before = hand.Order.ToHashSet();
        context.Runtime.DrawCard(context.Controller, 1);

        CardInstanceId? drawn = null;
        foreach (var id in hand.Order)
        {
            if (before.Contains(id)) continue;
            drawn = id;
            break;
        }
        if (drawn is not { } drawnId) return;

        var card = context.State.Cards.Get(drawnId);
        context.Log($"{context.Controller} reveals {MagicCardNames.Name(context, card)}.");
        if (MagicRules.HasCurrentType(context.State, drawnId, MagicCardTypes.Land)) return;

        context.Log($"{context.Controller} discards {MagicCardNames.Name(context, card)}.");
        context.Runtime.MoveCard(drawnId, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
    }
}
