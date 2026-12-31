// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Sunglasses of Urza: "You may spend white mana as though it were red mana." While a player
/// controls Sunglasses of Urza, white mana in their pool covers red symbols in their costs
/// (MagicMana.CanPay / Pay / PaymentOptions substitute white for a missing red).</summary>
internal static class SunglassesStatics
{
    internal static bool IsLine(string line) =>
        line.Trim().Equals("You may spend white mana as though it were red mana.", StringComparison.Ordinal);

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$') is [var field] && IsLine(field);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Matches(definition) && pool.GetAbilities(definition).Count == 0;

    /// <summary>Whether <paramref name="player"/> controls a face-up Sunglasses of Urza.</summary>
    internal static bool HoldsFor(MatchState state, PlayerId player) =>
        state.Battlefields.Any(source => source.Controller == player && !source.IsFaceDown
            && IsSource(state.Cards.GetDefinition(source.Id)));
}
