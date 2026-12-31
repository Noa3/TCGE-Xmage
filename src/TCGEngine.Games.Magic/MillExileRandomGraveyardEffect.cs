// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Mill a card, then exile a card from your graveyard at random. You may play the exiled card this
/// turn." (Advanced Reconstruction): mill first (the milled card can be the exile), then a random
/// card from the graveyard is exiled face up with this-turn play permission (ImpulsePermission).
/// </summary>
internal sealed class MillExileRandomGraveyardEffect : EffectComponent
{
    public override string Id => "mill-exile-random-graveyard";

    public override string Describe() => "mill a card, then exile a card from your graveyard at random; you may play the exiled card this turn";

    public override void Resolve(EffectContext context)
    {
        var player = context.Controller;
        var top = context.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(1).ToArray();
        if (top.Length > 0) context.Runtime.MillCardsTogether(player, top);
        var graveyard = context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order;
        if (graveyard.Count == 0) return;
        var pick = graveyard[context.Runtime.Rng.NextUnbiasedInt(graveyard.Count)];
        var owner = context.State.Cards.Get(pick).Owner;
        context.Runtime.MoveCard(pick, ZoneId.Of(ZoneKind.Exile, owner));
        if (context.State.Cards.TryGet(pick) is not { Zone.Kind: ZoneKind.Exile } exiled) return;
        ImpulsePermission.Grant(exiled, player, lands: true, expiresOnTurn: context.State.TurnNumber);
        context.Log($"{context.State.Cards.GetDefinition(pick).Name} is exiled; {player} may play it this turn.");
    }
}
