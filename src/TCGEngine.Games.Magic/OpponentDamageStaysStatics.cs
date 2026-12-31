// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Global static: "Damage isn't removed from creatures your opponents control during cleanup steps."
/// (Patient Zero, Uthgardt Fury). While a source with this printed ability is on the battlefield,
/// marked damage is not removed from creatures controlled by opponents of that source's controller.
/// </summary>
internal static class OpponentDamageStaysStatics
{
    internal const string Line = "Damage isn't removed from creatures your opponents control during cleanup steps.";

    internal static bool IsLine(string line) => line.Trim().Equals(Line, StringComparison.Ordinal);

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Contains(Line, StringComparison.Ordinal);

    internal static bool Applies(MatchState state, CardInstance creature)
    {
        if (!state.Cards.GetDefinition(creature.Id).HasType(MagicCardTypes.Creature))
            return false;
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown) continue;
            if (source.Controller == creature.Controller) continue; // affects opponents of source
            if (!MagicRules.HasPrintedAbilities(source)) continue;
            if (IsSource(state.Cards.GetDefinition(source.Id))) return true;
        }
        return false;
    }
}
