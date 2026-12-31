// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts each creature card in any current graveyard once, excluding tokens.</summary>
public sealed record CountCreatureCardsInAllGraveyards : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Cards.All().Count(card => card.Zone.Kind == ZoneKind.Graveyard && !card.IsToken
            && state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Creature));

    public string Describe() => "the number of creature cards in all graveyards";
}
