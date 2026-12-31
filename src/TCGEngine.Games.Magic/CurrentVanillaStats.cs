// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>Whole-identity corrections for numeric stats missing from observed vanilla catalogue rows.</summary>
internal static class CurrentVanillaStats
{
    internal static (string Power, string Toughness) Read(XmageCard card)
    {
        // Actual reference: docs/research/vanilla-completion/scryfall-vanilla-page-1.json.
        // Preserve the raw DTO, printing identifiers and any row with changed characteristics.
        if (card.Name == "Gilded Sentinel" && card.ManaCost == "{4}"
            && card.Power.Length == 0 && card.Toughness.Length == 0
            && card.OracleText.Length == 0 && card.Rules.Count == 0
            && card.Types.SequenceEqual(new[] { "Artifact", "Creature", "Golem" }, StringComparer.Ordinal))
            return ("3", "3");
        return (card.Power, card.Toughness);
    }
}
