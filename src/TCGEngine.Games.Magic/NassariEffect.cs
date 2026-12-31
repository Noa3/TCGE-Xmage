// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile the top card of each opponent's library. Until end of turn, you may cast spells from
/// among those exiled cards, and you may spend mana as though it were mana of any color to cast
/// those spells." (Nassari, Dean of Expression / Stolen Strategy): each opponent's top card is
/// exiled (to its owner's exile zone) under a this-turn any-colour impulse grant for the source's
/// controller — the Gonti grant shape.</summary>
internal sealed class ExileOpponentsTopCastAnyColorEffect : EffectComponent
{
    public override string Id => "exile-opponents-top-cast-any-color";
    public override string Describe() =>
        "exile the top card of each opponent's library; until end of turn, you may cast spells from among those exiled cards, spending mana of any color";

    public override void Resolve(EffectContext context)
    {
        foreach (var opponent in context.State.OpponentsOf(context.Controller).ToArray())
        {
            var top = context.State.Zone(ZoneId.Of(ZoneKind.Library, opponent.Id)).Order.FirstOrDefault();
            if (!top.IsValid) continue;
            var owner = context.State.Cards.Get(top).Owner;
            context.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Exile, owner));
            if (context.State.Cards.TryGet(top) is { Zone.Kind: ZoneKind.Exile } exiled)
            {
                ImpulsePermission.Grant(exiled, context.Controller, lands: false, context.State.TurnNumber, anyColor: true);
                context.Log($"{context.State.Cards.GetDefinition(top).Name} is exiled; {context.Controller} may cast it this turn.");
            }
        }
    }
}
