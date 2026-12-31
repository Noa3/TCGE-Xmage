// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You have shroud." (Ivory Mask, True Believer): a static player shroud (CR 702.19)
/// consulted at the player-target legality checks and offer generation — nobody, including
/// the protected player themselves, may target that player while a face-up permanent they
/// control prints the line.
/// </summary>
internal static class PlayerShroudStatics
{
    internal static bool IsLine(string line) =>
        line.Trim().StartsWith("You have shroud", StringComparison.Ordinal);

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$') is [var field] && IsLine(field);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Matches(definition) && pool.GetAbilities(definition).Count == 0;

    /// <summary>Whether a face-up permanent <paramref name="player"/> controls prints "You have shroud."</summary>
    internal static bool HoldsFor(MatchState state, PlayerId player) =>
        state.TryGetPlayer(player, out var controller) && !controller.HasLost
        && state.Battlefields.Any(source => source.Controller == player
            && MagicRules.HasPrintedAbilities(source)
            && IsSource(state.Cards.GetDefinition(source.Id)));
}
