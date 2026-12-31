// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Non-Eye creatures you control can't attack." (Evil Eye of Orms-by-Gore,
/// Evil Eye of Urborg): while such a permanent is on the battlefield, its
/// controller's creatures whose name does not contain "Eye" can't attack
/// (CR 508.1a declaration restriction, read in MagicRules.CanAttack).
/// </summary>
internal static class EvilEyeStatics
{
    internal const string LineText = "Non-Eye creatures you control can't attack.";

    internal static bool IsLine(string line) => line.Trim() == LineText;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    /// <summary>Whether this creature is forbidden to attack by an Evil Eye its controller controls.</summary>
    internal static bool ForbidsAttack(MatchState state, CardInstance card)
    {
        var definition = state.Cards.GetDefinition(card.Id);
        if (definition.Name.Contains("Eye", StringComparison.Ordinal)) return false;
        return state.Battlefields.Any(other => other.Controller == card.Controller && !other.IsFaceDown
            && MagicRules.HasPrintedAbilities(other) && IsSource(state.Cards.GetDefinition(other.Id)));
    }
}
