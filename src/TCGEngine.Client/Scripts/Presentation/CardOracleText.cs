// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;

namespace TCGEngine.Client.Presentation;

/// <summary>Decodes the card catalogue's packed ability separator and its second way to write the tap symbol, for display only.</summary>
public static class CardOracleText
{
    public static string Display(string? gameId, string oracleText)
    {
        ArgumentNullException.ThrowIfNull(oracleText);
        return gameId == "magic" ? oracleText.Replace(XmageCardText.AbilitySeparator, "\n", StringComparison.Ordinal)
            .Replace("{tap}", "{T}", StringComparison.Ordinal) : oracleText; // the list writes the tap symbol both ways
    }
}
