// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Target player discards their hand" (CR 701.8a): every card in that player's hand is discarded at once,
/// so nothing is chosen and a card's owner cannot keep a card.</summary>
internal sealed class TargetPlayerDiscardHandEffect : EffectComponent
{
    public override string Id => "target-player-discard-hand";
    public override string Describe() => "target player discards their hand";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var hand = ctx.State.Cards.InZone(ZoneId.Of(ZoneKind.Hand, target.Id))
            .Where(card => !card.IsToken).Select(card => card.Id).ToArray();
        if (hand.Length > 0) ctx.Runtime.DiscardCardsTogether(hand);
        ctx.Log($"{target.Id} discards {hand.Length} card(s).");
    }
}
