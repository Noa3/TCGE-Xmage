// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static bool HasLandwalkAgainst(MatchState state, CardInstance attacker, PlayerId defender)
    {
        var requiredTypes = 0;
        for (var index = 0; index < IntrinsicLandTypes.Length; index++)
        {
            var keyword = IntrinsicLandTypes[index].Type switch
            {
                MagicBasicLands.Plains => MagicKeywords.Plainswalk,
                MagicBasicLands.Island => MagicKeywords.Islandwalk,
                MagicBasicLands.Swamp => MagicKeywords.Swampwalk,
                MagicBasicLands.Mountain => MagicKeywords.Mountainwalk,
                MagicBasicLands.Forest => MagicKeywords.Forestwalk,
                _ => null,
            };
            if (keyword is not null && HasBlockingKeyword(state, attacker, keyword)) requiredTypes |= 1 << index;
        }
        if (requiredTypes == 0) return false;

        // CR 702.14c: current land subtypes matter, not basic status, ownership or mana production.
        // Basic-type setting and later additive grants use the same ordering as mana and land counts.
        var grants = ReadAddedLandTypes(state);
        foreach (var land in state.Battlefields)
        {
            if (land.Controller != defender || !IsCurrentLand(state, land)) continue;
            var types = LandTypesOf(state, land, grants);
            var definition = state.Cards.GetDefinition(land.Id);
            for (var index = 0; index < IntrinsicLandTypes.Length; index++)
                if ((requiredTypes & (1 << index)) != 0 && types.HasBasic(definition, index))
                    return true;
        }
        // CR 702.14d: a blocker's own landwalk never cancels the attacker's restriction.
        return false;
    }
}
