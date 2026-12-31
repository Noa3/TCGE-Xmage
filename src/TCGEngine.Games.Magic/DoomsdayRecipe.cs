// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Search your library and graveyard for five cards and exile the rest. Put the
/// chosen cards on top of your library in any order. You lose half your life, rounded up."
/// (Doomsday): the whole process reads in DoomsdayEffect; this gate names the printed row.</summary>
internal static class DoomsdayRecipe
{
    internal const string Text = "Search your library and graveyard for five cards and exile the rest. Put the chosen cards on top of your library in any order. You lose half your life, rounded up.";

    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "Doomsday"
        && definition.OracleText.Contains(Text, StringComparison.Ordinal);

    internal static bool Matches(XmageCard card) =>
        card.Name == "Doomsday"
        && card.OracleText.Contains(Text, StringComparison.Ordinal);

    /// <summary>The whole text is the spell program (DoomsdayEffect); no permanent abilities.</summary>
    internal static OracleInterpreter.Result ReadOracle(XmageCard card) =>
        Matches(card) ? new([], [], []) : new([], [card.OracleText], []);
}
