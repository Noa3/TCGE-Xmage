// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    /// <summary>
    /// The view path of MagicPactPolicy: a pact offer is dropped when the seat's disclosed mana sources on the battlefield (read from text and types, MagicPactPolicy.TextSources) cannot
    /// pay its next upkeep and the creatures attacking the seat now do not threaten its life.
    /// </summary>
    private LegalAction[] WithoutLosingPacts(PlayerView view, LegalAction[] offers)
    {
        if (!offers.Any(offer => offer.Action is PlayCardAction)) return offers;
        var cards = ObservedCards(view);
        if (!offers.Any(offer => offer.Action is PlayCardAction play && cards.TryGetValue(play.Card, out var card)
                && MagicPactPolicy.UpkeepCost(card.OracleText) is not null)) return offers;
        var battlefield = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield).SelectMany(zone => zone.Cards)
            .Select(card => card.Id).ToHashSet();
        var sources = MagicPactPolicy.TextSources(cards.Values.Where(card => card.Controller == view.Viewer && battlefield.Contains(card.Id))
            .Select(card => (card.OracleText, card.Types)));
        var life = view.Players.FirstOrDefault(player => player.Id == view.Viewer)?.Life ?? 0;
        var attacking = cards.Values.Where(card => card.AttackingPlayer == view.Viewer && battlefield.Contains(card.Id)).Sum(card => Math.Max(0, card.Power));
        return offers.Where(offer => offer.Action is not PlayCardAction play || !cards.TryGetValue(play.Card, out var card)
            || MagicPactPolicy.Allows(card.OracleText, sources, life, attacking)).ToArray();
    }
}
