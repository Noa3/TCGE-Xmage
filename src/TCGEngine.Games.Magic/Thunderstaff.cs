// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Thunderstaff: "As long as Thunderstaff is untapped, if a creature would deal combat damage
/// to you, prevent 1 of that damage." While the player being dealt combat damage by a creature
/// controls a face-up, untapped Thunderstaff, 1 of that damage is prevented (applied in
/// ApplyPlayerDamage among the other prevention replacements).</summary>
internal static class ThunderstaffStatics
{
    internal const string Name = "Thunderstaff";
    internal const string Line = "As long as Thunderstaff is untapped, if a creature would deal combat damage to you, prevent 1 of that damage.";

    internal static bool IsLine(string line) => line.Trim().Equals(Line, StringComparison.Ordinal);

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$') is [var field, _] && IsLine(field);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        Matches(card) && card.OracleText == card.RulesText && pool.GetAbilities(card).Count == 1;

    /// <summary>Whether 1 combat damage from <paramref name="damage"/>'s creature source is
    /// prevented for its target by an untapped Thunderstaff they control.</summary>
    internal static bool PreventsOne(MatchState state, PlayerDamage damage) =>
        damage.Source.IsValid
        && state.Cards.TryGet(damage.Source) is { } source
        && MagicRules.HasCurrentType(state, source.Id, MagicCardTypes.Creature)
        && state.Battlefields.Any(card => card.Controller == damage.Target && !card.IsTapped && !card.IsFaceDown
            && IsSource(state.Cards.GetDefinition(card.Id)));
}
