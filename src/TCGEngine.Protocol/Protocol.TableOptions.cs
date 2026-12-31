// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Server;

/// <summary>The options of a new table a server can read, as <see cref="WelcomeMessage.TableOptions"/> names them.</summary>
/// <remarks>
/// A server in front of somebody else's game takes only what that game's tables know. Without this list a host chose a
/// rule, the server dropped it without a word, and the table played by another one.
/// </remarks>
public static class TableOptionNames
{
    /// <summary><see cref="CreateLobbyMessage.MulliganRule"/>.</summary>
    public const string Mulligan = "mulligan";
    /// <summary>The mulligan rule may also be "none".</summary>
    public const string NoMulligan = "no_mulligan";
    /// <summary><see cref="CreateLobbyMessage.OpeningHandAssist"/>.</summary>
    public const string OpeningHandAssist = "opening_hand_assist";
    /// <summary>Extra rules of the game's own module, such as planes or avatars beside the decks.</summary>
    public const string Variants = "variants";
    /// <summary><see cref="CreateLobbyMessage.TurnLimitSeconds"/>.</summary>
    public const string TurnLimit = "turn_limit";
    /// <summary><see cref="CreateLobbyMessage.Private"/>: a table that is not in the public list.</summary>
    public const string Private = "private";
    /// <summary><see cref="CreateLobbyMessage.WinsNeeded"/>. Only a server that names it offers it.</summary>
    public const string MatchWins = "match_wins";
    /// <summary><see cref="CreateLobbyMessage.PlayerClockMinutes"/>. Only a server that names it offers it.</summary>
    public const string PlayerClock = "player_clock";

    /// <summary>The server runs Limited events, sealed or draft, whatever its formats are called.</summary>
    public const string LimitedEvents = "limited_events";

    /// <summary>What a server that sends no list reads: the options that existed before it.</summary>
    public static readonly IReadOnlyList<string> BeforeTheList = new[] { Mulligan, NoMulligan, OpeningHandAssist, Variants, TurnLimit, Private };
}

public sealed partial record WelcomeMessage
{
    /// <summary>The options of a new table this server reads (<see cref="TableOptionNames"/>); null from a server that reads the usual ones.</summary>
    public IReadOnlyList<string>? TableOptions { get; init; }
}

public sealed partial record CreateLobbyMessage
{
    /// <summary>How many games of the match a player has to win; 0 leaves it to the server.</summary>
    public int WinsNeeded { get; init; }

    /// <summary>The minutes each player has for the whole match, 0 for no clock; null leaves it to the server.</summary>
    public int? PlayerClockMinutes { get; init; }
}

public sealed partial record LobbyView
{
    /// <summary>How many games of the match a player has to win; 0 when the server does not say.</summary>
    public int WinsNeeded { get; init; }

    /// <summary>The minutes each player has for the whole match, 0 for no clock; null when the server does not say.</summary>
    public int? PlayerClockMinutes { get; init; }
}
