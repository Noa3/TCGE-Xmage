// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts each current controlled tapped artifact, creature or land once, not once per matching type.</summary>
public sealed record CountTappedArtifactCreatureOrLandPermanents : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) => state.Battlefields.Count(card =>
    {
        if (card.Controller != resolution.Controller || !card.IsTapped) return false;
        var types = MagicRules.CurrentTypeSymbols(state, card.Id);
        return types.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase)
            || types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
            || types.Contains(MagicCardTypes.Land, StringComparer.OrdinalIgnoreCase);
    });

    public string Describe() => "the number of tapped artifact, creature or land permanents you control";
}
