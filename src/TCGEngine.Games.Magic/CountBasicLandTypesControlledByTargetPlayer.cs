// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts the distinct basic land types among lands controlled by the explicitly selected living player (domain).</summary>
public sealed record CountBasicLandTypesControlledByTargetPlayer(int Slot = 0) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        if (Slot >= resolution.PlayerTargets.Count || !state.TryGetPlayer(resolution.PlayerTargets[Slot], out var player) || player.HasLost) return 0;
        return MagicBasicLands.All.Count(type => MagicRules.CountCurrentLands(state, player.Id, type) > 0);
    }

    public string Describe() => "the number of basic land types among lands target player controls";
}
