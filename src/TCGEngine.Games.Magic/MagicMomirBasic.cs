// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// Momir Basic (magic.wizards.com/en/formats/momir-basic, fetched 2026-12-08): two players, decks of basic
/// lands only, and every player plays the Vanguard variant (CR 902) with the Momir Vig, Simic Visionary Avatar
/// vanguard card.
/// </summary>
/// <remarks>
/// <para>
/// The page: "Deck Size 60+", "Number of Players 2", "60 basic lands", "1 Momir Vig Simic Visionary Avatar",
/// "Players begin the game with 24 life". The 24 is not a number of the format's own: it is CR 902.4 - 20 plus
/// the avatar's life modifier, +4 - and the match derives it from the catalogue's modifier
/// (<see cref="MagicVanguard.StartingLife"/>); <see cref="MagicFormat.MomirBasic"/> repeats it so a lobby can
/// show it, and a test pins the two to each other. Seven cards in hand is CR 902.5 with the avatar's hand
/// modifier, +0.
/// </para>
/// <para>
/// <b>Readings, for the report.</b> "60+" is a minimum with no maximum; "basic lands" are cards with the Basic
/// supertype (CR 205.4c / 305.8) - the page's parenthesis names the five basic land types, and a Wastes or a
/// snow-covered basic is a basic land as well. "2 players" is enforced by the rules
/// (<see cref="MagicRules"/>, Vanguard partial); CR 902.2 alone would allow a multiplayer Vanguard game.
/// </para>
/// </remarks>
public static class MagicMomirBasic
{
    /// <summary>The format name a lobby and a deck file use; global across games, so it carries the game.</summary>
    public const string Name = "magic-momir-basic";

    /// <summary>The avatar every player plays.</summary>
    public const string Avatar = MagicVanguard.MomirVig;

    /// <summary>"Number of Players: 2".</summary>
    public const int Players = 2;

    /// <summary>The format record (declared in <see cref="MagicFormat"/> for its initialization order).</summary>
    public static MagicFormat Format => MagicFormat.MomirBasic;

    /// <summary>Whether a match plays Momir Basic.</summary>
    public static bool Is(MagicFormat? format) =>
        format is not null && string.Equals(format.Name, Name, StringComparison.OrdinalIgnoreCase);
}
