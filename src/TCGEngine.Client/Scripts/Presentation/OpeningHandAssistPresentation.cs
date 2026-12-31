// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Which games/formats the lobby offers the opening-hand assist switch for - a capability check,
/// not a hard-coded game branch, so a later game's support is the one line below - and the
/// per-game help text, because the switch means something different in each rules module.
/// </summary>
public static class OpeningHandAssistPresentation
{
    private static bool IsLandGame(string? gameId, string? gameFormat) =>
        gameId == "magic" || string.IsNullOrEmpty(gameId) && MagicFormat.ByName(gameFormat ?? "") is not null;


    public static bool IsSupported(string? gameId, string? gameFormat) =>
        IsLandGame(gameId, gameFormat)
        ;

    /// <summary>The catalogue key of the help text for the game the switch would apply to.</summary>
    public static string HelpKey(string? gameId, string? gameFormat) =>
        IsLandGame(gameId, gameFormat) ? "opening_hand_assist.help.magic" :
        "opening_hand_assist.help.magic";
}
