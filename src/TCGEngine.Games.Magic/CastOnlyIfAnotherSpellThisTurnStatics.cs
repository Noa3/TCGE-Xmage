// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Cast ~ only if you've cast another spell this turn." (Illusory Angel).</summary>
internal static class CastOnlyIfAnotherSpellThisTurnStatics
{
    internal static bool IsLine(string name, string line) =>
        line.Trim().Equals($"Cast {name} only if you've cast another spell this turn.", StringComparison.Ordinal);

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(line => IsLine(definition.Name, line));

    internal static bool Blocked(MatchState state, PlayerId player, CardDefinition def)
    {
        if (!IsSource(def)) return false;
        return SpellCastCounts.OfPlayer(state, player, false, state.TurnNumber) <= 0;
    }
}
