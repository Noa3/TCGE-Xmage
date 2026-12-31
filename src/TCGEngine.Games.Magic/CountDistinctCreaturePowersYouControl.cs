// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts distinct current creature powers, not creatures or printed base values.</summary>
public sealed record CountDistinctCreaturePowersYouControl : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Where(card => card.Controller == resolution.Controller
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .Select(card => MagicRules.PowerOf(state, card)).Distinct().Count();

    public string Describe() => "the number of different powers among creatures you control";
}
