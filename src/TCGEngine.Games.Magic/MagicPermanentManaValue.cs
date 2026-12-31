// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The modeled current mana value of a battlefield permanent.</summary>
internal static class MagicPermanentManaValue
{
    private static readonly Regex CompactSymbols = new(@"\{(?<first>[2WUBRGC])[WUBRGP]\}", RegexOptions.CultureInvariant);

    internal static long Of(MatchState state, CardInstance card)
    {
        if (card.IsFaceDown) return 0;
        return OfDefinition(state.Cards.GetDefinition(card.Id));
    }

    /// <summary>The printed card's mana value outside the stack, with X equal to zero.</summary>
    internal static long OfDefinition(CardDefinition definition)
    {
        if (definition.PrintedManaCost is not { } printed) return (long)definition.ManaValue + definition.ManaColors.Count;
        return OfPrinted(printed);
    }

    internal static long OfPrinted(string printed)
    {
        // The catalogue also spells hybrid/Phyrexian symbols as {GU}, {2W}, {UP}. ManaValueOf handles slash forms, X=0 and
        // (since TryColour reads it) the Phyrexian {UP}; a compact symbol is added here only where ManaValueOf left it at zero,
        // else {UP} counted 2 (CR 202.3: a Phyrexian or hybrid symbol is one mana, {2/W} two).
        return (long)XmageCardText.ManaValueOf(printed)
            + CompactSymbols.Matches(printed).Where(symbol => XmageCardText.ManaValueOf(symbol.Value) == 0)
                .Sum(symbol => symbol.Groups["first"].Value == "2" ? 2L : 1L);
    }
}
