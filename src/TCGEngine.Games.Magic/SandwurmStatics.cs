// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Creatures with flying can't attack you or planeswalkers you control."
/// (Sandwurm Convergence): a static attack prohibition consulted by
/// MagicRules.ValidateAttack — a flying creature may not be declared as an
/// attacker against the source's controller (attacking their planeswalker is
/// attacking that seat, CR 508.1d).
/// </summary>
internal static class SandwurmStatics
{
    internal const string Line = "Creatures with flying can't attack you or planeswalkers you control.";

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == Line);

    internal static bool IsLine(string line) => line.Trim() == Line;

    private static bool IsActiveSource(MatchState state, CardInstance source) =>
        MagicRules.HasPrintedAbilities(source)
        && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
        && IsSource(state.Cards.GetDefinition(source.Id));

    /// <summary>Whether this flying attacker is forbidden to attack the given defending seat.</summary>
    internal static bool Forbids(MatchState state, CardInstance attacker, PlayerId defender) =>
        MagicRules.HasBlockingKeyword(state, attacker, MagicKeywords.Flying)
        && state.Battlefields.Any(source => source.Controller == defender && IsActiveSource(state, source));
}
