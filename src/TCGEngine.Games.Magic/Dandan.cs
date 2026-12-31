// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Dandan: "Dandan can't attack unless defending player controls an Island." (the catalogue
/// spells the name with an HTML entity). The restriction is defender-relative, checked in
/// attack declaration validation beside the other attack prohibitions; its printed colours
/// (2U) make the defender's Island the common case, not a given. The companion "sacrifice
/// Dandan when you control no Islands" trigger already reads generically.</summary>
internal static class DandanStatics
{
    internal const string Name = "Dandan";
    internal const string Line = "Dand&acirc;n can't attack unless defending player controls an Island.";

    internal static bool IsLine(string line) => line.Trim().Equals(Line, StringComparison.Ordinal);

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$') is [var field, _] && IsLine(field);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        Matches(card) && card.OracleText == card.RulesText && pool.GetAbilities(card).Count == 1;

    /// <summary>Whether this Dandan is forbidden to attack <paramref name="defender"/>: they
    /// control no Island.</summary>
    internal static bool ForbidsAttack(MatchState state, CardInstance card, PlayerId defender) =>
        IsSource(state.Cards.GetDefinition(card.Id))
        && !state.Battlefields.Any(land => land.Controller == defender
            && MagicRules.HasCurrentLandSubtype(state, land, MagicBasicLands.Island));
}
