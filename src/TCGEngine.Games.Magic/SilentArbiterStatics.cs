// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "No more than one creature can attack each combat."
/// "No more than one creature can block each combat." (Silent Arbiter)
/// </summary>
internal static class SilentArbiterStatics
{
    internal const string AttackLine = "No more than one creature can attack each combat.";
    internal const string BlockLine = "No more than one creature can block each combat.";

    internal static bool IsLine(string line)
    {
        var t = line.Trim();
        return t == AttackLine || t == BlockLine;
    }

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    private static bool Active(MatchState state, string line) =>
        state.Battlefields.Any(source => !source.IsFaceDown
            && MagicRules.HasPrintedAbilities(source)
            && state.Cards.GetDefinition(source.Id).OracleText.Split('$').Any(field => field.Trim() == line));

    internal static bool LimitsAttackers(MatchState state) => Active(state, AttackLine);
    internal static bool LimitsBlockers(MatchState state) => Active(state, BlockLine);
}
