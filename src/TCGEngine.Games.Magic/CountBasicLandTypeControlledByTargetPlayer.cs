// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts current lands of a basic subtype controlled by the explicitly selected living player.</summary>
public sealed record CountBasicLandTypeControlledByTargetPlayer : IDynamicValue
{
    public CountBasicLandTypeControlledByTargetPlayer(string basicLandType, int slot = 0)
    {
        if (!MagicBasicLands.All.Contains(basicLandType, StringComparer.Ordinal)) throw new ArgumentOutOfRangeException(nameof(basicLandType));
        if (slot < 0) throw new ArgumentOutOfRangeException(nameof(slot));
        BasicLandType = basicLandType;
        Slot = slot;
    }
    public string BasicLandType { get; }
    public int Slot { get; }
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        if (Slot >= resolution.PlayerTargets.Count || !state.TryGetPlayer(resolution.PlayerTargets[Slot], out var player) || player.HasLost) return 0;
        return MagicRules.CountCurrentLands(state, player.Id, BasicLandType);
    }
    public string Describe() => $"the number of {BasicLandType} permanents target player controls";
}
