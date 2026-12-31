// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Creatures without flying can't attack." (Moat): while a source is on the battlefield, only creatures with flying may attack.</summary>
internal static class MoatStatics
{
    internal const string LineText = "Creatures without flying can't attack.";

    internal static bool IsLine(string line) => line.Trim() == LineText;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    internal static bool ForbidsAttack(MatchState state, CardInstance attacker)
    {
        if (MagicRules.HasBlockingKeyword(state, attacker, MagicKeywords.Flying)) return false;
        return state.Battlefields.Any(source => !source.IsFaceDown
            && MagicRules.HasPrintedAbilities(source)
            && IsSource(state.Cards.GetDefinition(source.Id)));
    }
}
