// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "At the beginning of each player's draw step, that player puts the cards in their hand on
/// the bottom of their library in any order, then draws that many cards." (Teferi's Puzzle
/// Box): the step player (the event player) puts their whole hand on the bottom of their
/// library and draws that many cards. The printed "in any order" choice is not asked - the
/// hand goes to the bottom in its current order (documented deviation).
/// </summary>
internal sealed class TeferisPuzzleBoxEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "teferis-puzzle-box-reset-hand";
    public override string Describe() => "that player puts the cards in their hand on the bottom of their library in any order, then draws that many cards";

    public override void Resolve(EffectContext context)
    {
        var player = EventPlayer.Of(context) ?? context.Controller;
        var handZone = ZoneId.Of(ZoneKind.Hand, player);
        var libraryZone = ZoneId.Of(ZoneKind.Library, player);
        var hand = context.State.Zone(handZone).Order.ToArray();
        if (hand.Length == 0) return;
        foreach (var id in hand) context.Runtime.MoveCard(id, libraryZone);
        var library = context.State.Zone(libraryZone);
        foreach (var id in hand)
        {
            library.Remove(id);
            library.InsertAtBottom(id);
        }
        context.Log($"{player} puts {hand.Length} card(s) on the bottom of their library.");
        context.Runtime.DrawCard(player, hand.Length);
    }
}
