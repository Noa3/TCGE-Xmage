// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete observed single-card-discard, fixed black mana ability.</summary>
internal static class DiscardManaAbility
{
    internal const string OracleText = "{B}, {T}, Discard a card: Add {B}{B}{B}.";

    internal static ICardAbility? Read(XmageCard card, string text) =>
        text.Equals(OracleText, StringComparison.OrdinalIgnoreCase)
        || text.Equals("{B}, {tap}, Discard a card: Add {B}{B}{B}.", StringComparison.OrdinalIgnoreCase)
            ? Create(card.Id, text) : null;

    internal static ActivatedAbility Create(string id, string text) => new(
        $"{id}:tap_mana", "Add {B}{B}{B}",
        new ICost[] { new MagicManaCost(new(0, new[] { MagicColors.Black })), new TapCost(), new DiscardCost(1) },
        Array.Empty<ITargetSpec>(), new IEffect[] { new AddManaEffect(MagicColors.Black, 3) },
        text, isManaAbility: true);
}
