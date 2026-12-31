// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts currently controlled creatures whose current power meets a threshold.</summary>
public sealed record CountControlledCreaturesWithPowerAtLeast(int Minimum) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Count(card => card.Controller == resolution.Controller
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && MagicRules.PowerOf(state, card) >= Minimum);

    public string Describe() => $"the number of creatures you control with power {Minimum} or greater";
}
