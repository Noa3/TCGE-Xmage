// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts distinct current mana values of controlled nonland permanents.</summary>
public sealed record CountDistinctNonlandPermanentManaValuesYouControl : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Where(card => card.Controller == resolution.Controller
            && (card.IsFaceDown || (state.Cards.GetDefinition(card.Id) is var definition
                && !definition.HasType(MagicCardTypes.Land) && MagicLossProtection.HasPermanentType(definition.Types))))
            .Select(card => MagicPermanentManaValue.Of(state, card)).Distinct().Count();

    public string Describe() => "the number of different mana values among nonland permanents you control";
}
