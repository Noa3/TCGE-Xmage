// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts current lands once each, optionally restricted by controller and basic land subtype.</summary>
public sealed record CountBattlefieldLands : IDynamicValue
{
    public CountBattlefieldLands(string? basicLandType = null, bool controlledOnly = true)
    {
        if (basicLandType is not null && !MagicBasicLands.All.Contains(basicLandType, StringComparer.Ordinal))
            throw new ArgumentOutOfRangeException(nameof(basicLandType));
        BasicLandType = basicLandType;
        ControlledOnly = controlledOnly;
    }

    public string? BasicLandType { get; }
    public bool ControlledOnly { get; }
    public int Amount(MatchState state, AbilityResolution resolution) =>
        MagicRules.CountCurrentLands(state, ControlledOnly ? resolution.Controller : (PlayerId?)null, BasicLandType);
    public string Describe() => $"the number of {BasicLandType ?? "land"} permanents {(ControlledOnly ? "you control" : "on the battlefield")}";
}
