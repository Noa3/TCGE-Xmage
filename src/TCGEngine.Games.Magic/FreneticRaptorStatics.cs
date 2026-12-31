// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Beasts can't block." (Frenetic Raptor): while a source is on the battlefield, Beast creatures can't block.</summary>
internal static class FreneticRaptorStatics
{
    internal const string LineText = "Beasts can't block.";

    internal static bool IsLine(string line) => line.Trim() == LineText;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    internal static bool ForbidsBlock(MatchState state, CardInstance blocker)
    {
        if (!MagicRules.HasCurrentType(state, blocker.Id, MagicCardTypes.Creature)) return false;
        if (!CountSubtypePermanents.HasSubtype(state.Cards.GetDefinition(blocker.Id), "Beast")) return false;
        return state.Battlefields.Any(source => !source.IsFaceDown
            && MagicRules.HasPrintedAbilities(source)
            && IsSource(state.Cards.GetDefinition(source.Id)));
    }
}
