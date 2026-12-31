// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// "&lt;this card's name&gt; can be your commander." (CR 903.3a): a deck-construction rule the format reads from the printed
/// text (<see cref="MagicCommanderText.SaysItCanBeYourCommander"/>); during a match it does nothing, so the line is read.
/// </summary>
internal static class OwnCommanderLine
{
    private const string Ability = " can be your commander.";

    internal static bool IsLine(string line, string cardName)
    {
        var ability = line.Trim();
        return ability.EndsWith(Ability, StringComparison.Ordinal)
            && string.Equals(MagicCardNameFold.Fold(ability[..^Ability.Length]), MagicCardNameFold.Fold(cardName), StringComparison.Ordinal);
    }
}
