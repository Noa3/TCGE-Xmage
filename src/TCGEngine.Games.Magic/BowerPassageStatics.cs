// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Creatures with flying can't block creatures you control." (Bower Passage):
/// while a source is on the battlefield, flying creatures can't block creatures controlled by that source's controller.</summary>
internal static class BowerPassageStatics
{
    internal const string LineText = "Creatures with flying can't block creatures you control.";

    internal static bool IsLine(string line) => line.Trim() == LineText;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    internal static bool ForbidsBlock(MatchState state, CardInstance blocker, CardInstance attacker)
    {
        if (!MagicRules.HasBlockingKeyword(state, blocker, MagicKeywords.Flying)) return false;
        return state.Battlefields.Any(source => !source.IsFaceDown
            && source.Controller == attacker.Controller
            && MagicRules.HasPrintedAbilities(source)
            && IsSource(state.Cards.GetDefinition(source.Id)));
    }
}
