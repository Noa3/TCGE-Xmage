// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Creatures you control with power or toughness 1 or less can't be blocked."
/// (Tetsuko Umezawa, Fugitive): a static evasion grant consulted by
/// MagicRules.EvasionBlockRestriction for the controller's small attackers.
/// </summary>
internal static class TetsukoStatics
{
    internal const string Line = "Creatures you control with power or toughness 1 or less can't be blocked.";

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == Line);

    internal static bool IsLine(string line) => line.Trim() == Line;

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$') is [var field] && field.Trim() == Line;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Matches(definition) && pool.GetAbilities(definition).Count == 0;

    private static bool IsActiveSource(MatchState state, CardInstance source) =>
        MagicRules.HasPrintedAbilities(source)
        && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
        && IsSource(state.Cards.GetDefinition(source.Id));

    /// <summary>Whether this attacker is unblockable under an active Tetsuko source its controller controls.</summary>
    internal static bool Unblockable(MatchState state, CardInstance attacker) =>
        (MagicRules.PowerOf(state, attacker) <= 1 || MagicRules.ToughnessOf(state, attacker) <= 1)
        && state.Battlefields.Any(source => source.Controller == attacker.Controller && IsActiveSource(state, source));
}
