// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You have hexproof." (Aegis of the Gods, Spirit of the Hearth, Leyline of
/// Sanctity): a static player hexproof (CR 702.11) consulted chooser-aware at
/// the player-target legality checks — opponents may not target the protected
/// player; their own spells still may.
/// </summary>
internal static class PlayerHexproofStatics
{
    internal static bool IsLine(string line) =>
        line.Trim().StartsWith("You have hexproof", StringComparison.Ordinal);

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$') is [var field] && IsLine(field);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Matches(definition) && pool.GetAbilities(definition).Count == 0;

    /// <summary>Whether <paramref name="chooser"/> is an opponent of <paramref name="player"/>
    /// and a face-up permanent they control prints "You have hexproof."</summary>
    internal static bool HoldsFor(MatchState state, PlayerId player, PlayerId chooser,
        IEnumerable<IReadOnlyList<PlayerId>>? teams = null) =>
        state.OpponentsOf(chooser, teams).Any(opponent => opponent.Id == player)
        && state.Battlefields.Any(source => source.Controller == player
            && MagicRules.HasPrintedAbilities(source)
            && state.TryGetPlayer(player, out var controller) && !controller.HasLost
            && IsSource(state.Cards.GetDefinition(source.Id)));
}
