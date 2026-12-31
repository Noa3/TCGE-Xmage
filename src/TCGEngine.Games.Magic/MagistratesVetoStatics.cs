// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"White creatures and blue creatures can't block." (Magistrate's Veto): while a source is on the battlefield, white creatures and blue creatures can't block.</summary>
internal static class MagistratesVetoStatics
{
    internal const string LineText = "White creatures and blue creatures can't block.";

    internal static bool IsLine(string line) => line.Trim() == LineText;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    internal static bool ForbidsBlock(MatchState state, CardInstance blocker)
    {
        if (!MagicRules.HasCurrentColor(state, blocker.Id, "white") && !MagicRules.HasCurrentColor(state, blocker.Id, "blue"))
            return false;
        return state.Battlefields.Any(source => !source.IsFaceDown
            && MagicRules.HasPrintedAbilities(source)
            && IsSource(state.Cards.GetDefinition(source.Id)));
    }
}
