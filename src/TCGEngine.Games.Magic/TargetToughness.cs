// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Current Battlefield toughness at a target slot; this is not post-move last-known information.</summary>
public sealed record TargetToughness(int Slot) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        Slot >= 0 && Slot < resolution.Targets.Count
        && state.Cards.TryGet(resolution.Targets[Slot]) is { Zone.Kind: ZoneKind.Battlefield } target
            ? MagicRules.ToughnessOf(state, target) : 0;

    public string Describe() => "its toughness";
}
