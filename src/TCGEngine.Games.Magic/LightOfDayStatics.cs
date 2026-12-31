// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Black creatures can't attack or block." (Light of Day): while a source is on the battlefield, black creatures can't attack or block.</summary>
internal static class LightOfDayStatics
{
    internal const string LineText = "Black creatures can't attack or block.";

    internal static bool IsLine(string line) => line.Trim() == LineText;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    internal static bool Forbids(MatchState state, CardInstance creature)
    {
        if (!MagicRules.HasCurrentColor(state, creature.Id, "black")) return false;
        return state.Battlefields.Any(source => !source.IsFaceDown
            && MagicRules.HasPrintedAbilities(source)
            && IsSource(state.Cards.GetDefinition(source.Id)));
    }
}
