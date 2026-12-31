// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>Source-verified color indicators absent from the legacy cost-only color columns.</summary>
internal static class CurrentVanillaColors
{
    internal static IReadOnlyList<string> Read(XmageCard card, IReadOnlyList<string> fallback)
    {
        // Captured Oracle color_indicator data is separate from the explicit zero mana cost.
        // See docs/research/vanilla-completion/scryfall-vanilla-page-1.json.
        if (card.Name is "Crimson Kobolds" or "Crookshank Kobolds" or "Kobolds of Kher Keep"
            && card.ManaCost == "{0}" && card.Power == "0" && card.Toughness == "1"
            && card.OracleText.Length == 0 && card.Rules.Count == 0
            && card.Types.SequenceEqual(new[] { "Creature", "Kobold" }, StringComparer.Ordinal))
            return new[] { "Red" };
        return fallback;
    }
}
