// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts current black creatures of the selected living player, not the life recipient.</summary>
public sealed record CountBlackCreaturesControlledByTargetPlayer(int Slot = 0) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        if (Slot < 0 || Slot >= resolution.PlayerTargets.Count || !state.TryGetPlayer(resolution.PlayerTargets[Slot], out var player) || player.HasLost) return 0;
        return state.Battlefields.Count(card => card.Controller == player.Id
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && MagicRules.HasCurrentColor(state, card.Id, "black"));
    }
    public string Describe() => "the number of black creatures target player controls";
}
