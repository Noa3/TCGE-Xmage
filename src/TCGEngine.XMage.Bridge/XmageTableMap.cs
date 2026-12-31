// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Server;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// The mapping between an XMage table and a TCGEngine lobby, in both directions.
/// </summary>
/// <remarks>
/// <para>
/// <b>The decision this file exists to make.</b> A TCGEngine lobby is a room with seats that this
/// repository's own rules module starts; an XMage table is a row of <c>mage.view.TableView</c> that a
/// machine far away starts. They are not the same object, and pretending otherwise would be the bridge
/// inventing state. What they share is exactly the useful part: both name a game, seat players in
/// numbered seats, say whether a password is needed, and say whether the game has begun. So one XMage
/// table becomes one lobby whose <see cref="LobbyView.GameId"/> is <c>magic</c>, whose seat list is the
/// table's <c>seatsInfo</c> rows, and whose name is the table's name
/// (<c>execplan/xmage-bridge.md</c>, M2: "Lobby half of the bridge").
/// </para>
/// <para>
/// <b>What has no equivalent, said out loud rather than faked.</b> <c>LobbyView</c> carries a
/// <c>Seed</c>, a <c>StartingLife</c>, a <c>TurnLimitSeconds</c>, rollback and
/// replay settings and a <c>HostSessionId</c>. None of those is in a <c>TableView</c>: the table's RNG
/// seed and clock are match settings the server keeps to itself and only reveals once
/// the match runs (M3's table state), and the table's host is named by <em>player name</em>
/// (<c>controllerName</c>), which is not a TCGEngine session id. Those fields stay at their defaults
/// here, each with the reason, so that a reader of a lobby list can tell "the bridge does not know"
/// from "the room has none" - the second one is a claim about the game, and the bridge cannot make it.
/// </para>
/// </remarks>
public static class XmageTableMap
{
    /// <summary>Every bridge lobby is Magic: that is what an XMage server plays, and there is nothing else this mapping can honestly say.</summary>
    public const string MagicGameId = "magic";

    /// <summary>
    /// The table's mulligan. XMage says it in the table's long description, and only when it is not the game's default
    /// (<c>TableView.buildMatchOptionsTextShared</c>), which is the London mulligan.
    /// </summary>
    private static string Mulligan(string? description)
        => System.Text.RegularExpressions.Regex.Match(description ?? string.Empty, "Mulligan: \"(?<name>[^\"]+)\"") is { Success: true } named
            ? named.Groups["name"].Value.ToLowerInvariant()
            : "auto";

    /// <summary>The table options an XMage table reads. It has no "no mulligan", no clock per turn and no hidden tables.</summary>
    public static readonly IReadOnlyList<string> TableOptions = new[]
        { TableOptionNames.Mulligan, TableOptionNames.MatchWins, TableOptionNames.PlayerClock };

    /// <summary>The most wins XMage's own table dialog lets a match need.</summary>
    private const int MostWins = 5;

    /// <summary>The lengths of XMage's match clock (<c>mage.constants.MatchTimeLimit</c>), in minutes.</summary>
    private static readonly int[] ClockMinutes = { 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 90, 120 };

    /// <summary>XMage's constant for each player's clock: 25 minutes when nobody chose, else the shortest that is long enough.</summary>
    private static string TimeLimit(int? minutes)
        => minutes == 0 ? "NONE"
            : "MIN_" + ClockMinutes.Where(length => length >= (minutes ?? 25)).DefaultIfEmpty(ClockMinutes[^1]).First()
                .ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(3, '_');

    /// <summary>The wins a match needs, from the table's long description (<c>TableView</c>); 0 when it does not say.</summary>
    private static int WinsNeeded(string? description)
        => System.Text.RegularExpressions.Regex.Match(description ?? string.Empty, "Wins required: (?<wins>[0-9]{1,2})") is { Success: true } named
            ? int.Parse(named.Groups["wins"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;

    /// <summary>Each player's clock, which XMage names only until the first game starts.</summary>
    private static int? PlayerClock(string? description)
        => System.Text.RegularExpressions.Regex.Match(description ?? string.Empty, "<br>Time: (?:(?<minutes>[0-9]{1,3}) Minutes|None)") is { Success: true } named
            ? named.Groups["minutes"] is { Success: true } minutes ? int.Parse(minutes.Value, System.Globalization.CultureInfo.InvariantCulture) : 0 : null;

    /// <summary>
    /// Projects one XMage table as one lobby.
    /// </summary>
    /// <param name="table">The row from <c>roomGetAllTables</c> or <c>roomGetTableById</c>.</param>
    /// <param name="self">Who is asking, and where they sit, so the reader can find their own seat.</param>
    public static LobbyView ToLobby(this XmageTable table, LobbySelf self)
    {
        var seats = table.Seats.Count > 0
            ? table.Seats
            // A table whose row carries no seat list still has a seat count, and TCGEngine seats are
            // numbered from zero without holes, so the missing rows become empty ones rather than a
            // lobby with fewer seats than the list advertised.
            : Enumerable.Range(0, table.MaxPlayers())
                .Select(_ => new XmageSeat(null, string.Empty, "HUMAN", null, null, null, null, null))
                .ToList();
        var seatedHere = self.SeatedTableId == table.Id;
        var deckId = seatedHere ? self.DeckId ?? string.Empty : string.Empty;
        var deckName = seatedHere ? self.DeckName ?? string.Empty : string.Empty;

        return new LobbyView
        {
            // XMage's table id is the identity every later call quotes, so the lobby id is that id and
            // not a fresh one: a player who was told about table 3f2a… and joins "3f2a…" joins that
            // table. "N" (lowercase, no braces) because the id travels as JSON text and comes back.
            LobbyId = table.Id.ToString("N"),
            Name = table.Name,
            GameId = MagicGameId,
            Format = SeatArrangement(table),
            GameFormat = DeckFormat(table.DeckType),
            Commander = IsCommanderVariant(table.DeckType),
            // Teams: XMage's team tables are named by their game type ("Two-Headed Giant", "Assault on
            // the Command Zone"); the seat rows do not say which team a seat is on, so the bridge only
            // claims teams when the mode names it.
            Teams = Mentions(table.GameType, "Two-Headed", "2HG", "Assault", "Team"),
            Private = table.Passworded,
            RequiresPassword = table.Passworded,
            AllowSpectators = table.SpectatorsAllowed,
            // The host is only named when THIS session created the table, because only then does the bridge
            // know a TCGEngine session id for it. XMage's TableView names a host by player name
            // (controllerName), which is public and unique and is not a session id - and a client that was
            // told the wrong session id would offer host controls to somebody who has none.
            HostSessionId = self.HostedTableId == table.Id ? self.SessionId : string.Empty,
            MaxPlayers = table.MaxPlayers(),
            // A deck has to be in XMage's hands before it seats a player (roomJoinTable carries a
            // DeckCardLists), so a seat without a deck is not a seat this bridge can fill. But the
            // bridge cannot see another seat's deck id, and the client gates Start on every occupied
            // seat having one - so that gate is turned off here. XMage itself is the authority: an
            // occupied seat is one that already handed over a deck.
            RequiresDeckAssignments = false,
            // A full table waiting for its owner's start (READY_TO_START) has not started: its host still starts it.
            Started = !table.IsBeforeStart,
            // The bridge creates every table with XMage's rollback permission enabled; the actual
            // rewind still needs the requester's priority and every opponent's Accept.
            Rollback = true,
            MulliganRule = Mulligan(table.FullInfo),
            WinsNeeded = WinsNeeded(table.FullInfo),
            PlayerClockMinutes = PlayerClock(table.FullInfo),
            Seats = seats.Select((seat, index) => ToSeat(index, seat, self, seatedHere, deckId, deckName))
                .Select(seat => self.HostedTableId == table.Id
                    && self.PendingBots is { } pending
                    && pending.TryGetValue(seat.Index, out var bot)
                    && !seat.Occupied
                        ? PendingSeat(seat, bot)
                        : seat)
                .Select(seat => self.HostedTableId == table.Id
                    && self.HostBots is { } hostBots
                    && seat.Occupied
                    && hostBots.TryGetValue(seat.DisplayName, out var hostBot)
                        ? HostBotSeat(seat, hostBot)
                        : seat)
                .ToList(),
        };
    }

    /// <summary>
    /// A bot the host has set up and the bridge has not handed to XMage yet, as the host's own view shows it:
    /// occupied, a bot, ready, with its deck's name. Nobody else sees it - XMage has no such seat until the
    /// start commits it - so this is only ever applied to the table the reader created.
    /// </summary>
    private static SeatView PendingSeat(SeatView seat, PendingBotSeat bot) => seat with
    {
        DisplayName = bot.Name,
        Occupied = true,
        Connected = true,
        IsBot = true,
        Ready = true,
        DeckId = bot.DeckId ?? string.Empty,
        DeckName = bot.DeckName,
        BotSeat = true,
    };

    /// <summary>
    /// A bot of the host's own bridge (a guest session of its own on a person's seat), as the host's view shows
    /// it: a bot, ready, with its deck. XMage seats it like any person, in the first free person's seat, so it is
    /// found by its name; other readers see the person XMage shows.
    /// </summary>
    private static SeatView HostBotSeat(SeatView seat, PendingBotSeat bot) => seat with
    {
        IsBot = true,
        Ready = true,
        Connected = true,
        DeckId = bot.DeckId ?? string.Empty,
        DeckName = bot.DeckName,
    };

    /// <summary>
    /// True for a seat XMage typed for a computer player when the table was created. Its
    /// <c>playerType</c> is the seat's type, filled or not (<c>Table.getNextAvailableSeat</c> only gives a
    /// seat of exactly the type asked for).
    /// </summary>
    public static bool IsComputerSeat(XmageSeat seat)
        => seat.PlayerType.StartsWith("COMPUTER", StringComparison.Ordinal);

    /// <summary>
    /// The computer player type this server can seat in a game, or null when it has none: XMage's
    /// <c>COMPUTER_MAD</c> first, then <c>COMPUTER_MONTE_CARLO</c>. <c>COMPUTER_DRAFT_BOT</c> does not count -
    /// it is not a workable game player (<c>PlayerType.isWorkablePlayer</c> is false: it only drafts and
    /// would lose every game), and it is the only computer beta.xmage.today offers.
    /// </summary>
    public static string? GameAiPlayerType(IReadOnlyList<string> playerTypes)
        => new[] { "COMPUTER_MAD", "COMPUTER_MONTE_CARLO" }
            .FirstOrDefault(type => playerTypes.Contains(type, StringComparer.Ordinal));

    /// <summary>One XMage seat as one lobby seat. XMage lists empty seats too, so the indexes line up with the table's seat numbering.</summary>
    private static SeatView ToSeat(
        int index, XmageSeat seat, LobbySelf self, bool seatedHere, string deckId, string deckName)
    {
        // The bridge can only say which seat is the reader's by name, because that is all a TableView
        // gives: XMage's seat rows carry a player UUID, not a TCGEngine session id. Naming the seat the
        // reader is logged in as is exact as long as one WebSocket session holds one XMage session,
        // which is what a bridge session is.
        var isReader = seatedHere
            && seat.IsTaken
            && string.Equals(seat.PlayerName, self.XmageName, StringComparison.Ordinal);

        return new SeatView
        {
            Index = index,
            DisplayName = seat.PlayerName,
            Occupied = seat.IsTaken,
            // "Connected" is true for a seat XMage reports as taken: as far as the authority on this
            // state goes somebody is there. XMage does show a dropped player in the seat, and the bridge
            // has no field that separates the two - that is M3's presence mapping.
            Connected = seat.IsTaken,
            // A bot is a seated computer. An empty computer seat is a seat kept for a bot, which is
            // BotSeat; calling it a bot already would show a player at a chair nobody sits in.
            IsBot = seat.IsTaken && IsComputerSeat(seat),
            SessionId = isReader ? self.SessionId : null,
            DeckId = isReader ? deckId : string.Empty,
            DeckName = isReader ? deckName : string.Empty,
            // XMage has no per-seat ready flag in a waiting table; a player is seated only after the
            // deck travelled with roomJoinTable. An occupied seat is therefore ready by XMage's own
            // definition, and the host's Start must become available when every seat is filled.
            Ready = seat.IsTaken,
            BotSeat = IsComputerSeat(seat),
        };
    }

    /// <summary>
    /// The seat arrangement a game mode means. XMage's <c>gameType</c> is free text the server's own
    /// lobby draws, so the mapping reads the mode names it has to name (the 17 modes of
    /// <c>tests/fixtures/xmage/2026-12-11-beta/lobby-snapshot.txt</c>) and falls back on the seat count
    /// rather than guessing a team layout from a mode this bridge has never seen.
    /// </summary>
    public static string SeatArrangement(XmageTable table)
    {
        var commander = IsCommanderVariant(table.DeckType);
        var teams = Mentions(table.GameType, "Two-Headed", "2HG", "Assault on the Command Zone");
        if (teams && commander) return LobbyFormat.CommanderTwoVersusTwo;
        if (teams) return LobbyFormat.TwoVersusTwo;
        if (Mentions(table.GameType, "Free For All", "FreeForAll", "Chaos", "Commander's Quest"))
            return LobbyFormat.FreeForAll;
        if (Mentions(table.GameType, "Two Player Duel", "Duel") || table.MaxPlayers() <= 2) return LobbyFormat.Duel;
        // A mode this mapping does not recognise with more than two seats: the honest reading is "more
        // than two players, no stated teams", which is what free-for-all means.
        return LobbyFormat.FreeForAll;
    }

    /// <summary>
    /// XMage's deck format name as this protocol's <c>GameFormat</c> token. The tokens are the Magic
    /// module's own (<c>constructed</c>, <c>limited</c>, <c>draft</c>, <c>commander</c>,
    /// <c>magic-brawl</c>, <c>magic-oathbreaker</c>, <c>magic-commander-draft</c>), and XMage's 52 deck
    /// types are finer than that: it distinguishes Standard, Modern, Pauper, Pilot and more, all of which
    /// this protocol's format field has no room for. The closest token is taken, and the exact XMage name
    /// stays visible to the player in the lobby name and in <c>DeckType</c> - never the other way round,
    /// because a token the client has never heard of would be a format its deck picker cannot offer.
    /// </summary>
    public static string DeckFormat(string deckType)
    {
        if (string.IsNullOrWhiteSpace(deckType)) return string.Empty;
        if (deckType.StartsWith("Limited", StringComparison.OrdinalIgnoreCase)) return "limited";
        if (deckType.Contains("Oathbreaker", StringComparison.OrdinalIgnoreCase)) return "magic-oathbreaker";
        if (deckType.Contains("Brawl", StringComparison.OrdinalIgnoreCase)) return "magic-brawl";
        if (deckType.Contains("Commander Draft", StringComparison.OrdinalIgnoreCase)
            || deckType.Contains("Cube Draft", StringComparison.OrdinalIgnoreCase)) return "magic-commander-draft";
        if (deckType.Contains("Draft", StringComparison.OrdinalIgnoreCase)
            || deckType.Contains("Sealed", StringComparison.OrdinalIgnoreCase)
            || deckType.Contains("Cube", StringComparison.OrdinalIgnoreCase)
            || deckType.Contains("Robot", StringComparison.OrdinalIgnoreCase)) return "draft";
        if (deckType.Contains("Commander", StringComparison.OrdinalIgnoreCase)) return "commander";
        // "Constructed - Standard", "Variant Magic - Pauper Standard" and the rest of the constructed
        // family: this protocol says "constructed" and stops there.
        return "constructed";
    }

    /// <summary>True when the format puts a commander (or an Oathbreaker or a Brawl creature) in the command zone.</summary>
    public static bool IsCommanderVariant(string deckType) => deckType.Contains("Commander", StringComparison.OrdinalIgnoreCase)
        || deckType.Contains("Oathbreaker", StringComparison.OrdinalIgnoreCase)
        || deckType.Contains("Brawl", StringComparison.OrdinalIgnoreCase)
        || deckType.Contains("Tiny Leaders", StringComparison.OrdinalIgnoreCase);

    /// <summary>The largest seat count a table offers: the seat rows when they are there, otherwise the number after the slash of <c>seatsInfo</c>.</summary>
    public static int MaxPlayers(this XmageTable table)
    {
        if (table.Seats.Count > 0) return table.Seats.Count;
        var slash = table.SeatsInfo.IndexOf('/');
        if (slash > 0 && int.TryParse(table.SeatsInfo[(slash + 1)..].Trim(), out var offered) && offered > 0)
            return offered;
        return 2;
    }

    /// <summary>True when any of the given words appears in the text, case-insensitively.</summary>
    private static bool Mentions(string text, params string[] words)
        => words.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Folds a client display name into a name XMage will accept: 1-40 characters of ASCII letters,
    /// digits and underscores (<c>XmageSession.ValidateGuest</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A letter XMage cannot store becomes one underscore, so <c>Jöran</c> reads as <c>J_ran</c> - close
    /// enough that the player recognises their own name at the table. Everything that is not a letter, a
    /// digit, a space or an underscore is dropped: punctuation and symbols carry nothing a name needs, and
    /// a name of nothing but marks folds to nothing and is refused rather than replaced. A player who typed
    /// "…" and got seated as "Player1" would watch other players read a name they never chose.
    /// </para>
    /// <para>
    /// The folded name is what the bridge reports back in <c>WelcomeMessage.DisplayName</c>, so the player
    /// sees the name the table will show rather than the one they typed.
    /// </para>
    /// </remarks>
    public static string FoldToXmageName(string displayName)
    {
        var trimmed = displayName.Trim();
        var builder = new System.Text.StringBuilder(Math.Min(trimmed.Length, 40));
        foreach (var character in trimmed)
        {
            if (builder.Length == 40) break;
            if (char.IsAsciiLetterOrDigit(character) || character == '_')
            {
                builder.Append(character);
            }
            else if (char.IsWhiteSpace(character))
            {
                builder.Append('_');
            }
            else if (char.IsLetter(character))
            {
                builder.Append('_');
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// <c>mage.game.match.MatchOptions</c> for <c>roomCreateTable</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only the fields TCGEngine's <c>CreateLobbyMessage</c> can express are taken from the
    /// message.</b> The game mode and deck format are validated against what the server itself offers
    /// (<c>getServerState</c>) before they are sent, because XMage answers an unknown mode with a table
    /// that fails to start rather than with a sentence. Everything else is the reference client's own
    /// default for a new table - attack <c>MULTIPLE</c>, range <c>ALL</c>, no clock, no buffer, Casual,
    /// game-default mulligan, quit ratio 100, rating 0, one win needed
    /// (<c>scratch/xmage-bridge/xmage-rust/src/jwrite.rs:771-827</c> and
    /// <c>lobby.rs:329-349</c>) - and each of those is a knob the TCGEngine protocol has no field for.
    /// Where the protocol does have one it wins: <c>spectatorsAllowed</c>, <c>password</c>,
    /// <c>name</c>, the seat count and the rated flag from the message.
    /// </para>
    /// <para>
    /// <b>Not verified against a live server.</b> The M2 write budget forbids creating a table on a
    /// public server, so this builder is proven against the class contract
    /// (<c>tests/fixtures/xmage/xmage-java-classes.txt</c>) and against the reference's bytes, not
    /// against an answer. That is recorded in the project README and is M5's live-evidence job.
    /// </para>
    /// <para>
    /// <b>Bot seats are typed here or never.</b> <c>playerTypes</c> gives every seat its kind for the life
    /// of the table, and a computer can only take a seat of its own type. So <paramref name="botSeats"/>
    /// makes the last seats <paramref name="botType"/> and the rest <c>HUMAN</c> - the same choice XMage's
    /// own create dialog makes per seat.
    /// </para>
    /// </remarks>
    public static JavaObject MatchOptions(
        string name, string gameType, string deckType, int players, bool spectatorsAllowed, bool rated, string password,
        int botSeats = 0, string? botType = null, int winsNeeded = 1, int? clockMinutes = null, string mulligan = "auto")
    {
        if (botSeats > 0 && botType is null)
            throw new ArgumentException("bot seats need a computer player type", nameof(botType));
        var seats = XmageCalls.ArrayList(Enumerable.Range(0, players)
            .Select(index => (JavaValue)new JavaEnum(XmageClasses.PlayerType,
                index >= players - botSeats ? botType! : "HUMAN"))
            .ToList());
        var none = JavaObject.WithDefaults(XmageClasses.EmptySet);
        return JavaObject.WithDefaults(XmageClasses.MatchOptions)
            .SetField("customStartHandSize", JavaValue.Int(0))
            .SetField("customStartHandSizeEnabled", JavaValue.Bool(false))
            .SetField("customStartLife", JavaValue.Int(0))
            .SetField("customStartLifeEnabled", JavaValue.Bool(false))
            .SetField("edhPowerLevel", JavaValue.Int(0))
            // CR 103.5c: with more than two players the first mulligan is free. XMage leaves that to the table.
            .SetField("freeMulligans", JavaValue.Int(players > 2 ? 1 : 0))
            .SetField("limited", JavaValue.Bool(deckType.StartsWith("Limited", StringComparison.OrdinalIgnoreCase)))
            .SetField("minimumRating", JavaValue.Int(0))
            .SetField("multiPlayer", JavaValue.Bool(false))
            .SetField("planeChase", JavaValue.Bool(false))
            .SetField("quitRatio", JavaValue.Int(100))
            .SetField("rated", JavaValue.Bool(rated))
            // XMage only accepts a rollback request when the match allowed it, and this bridge's only
            // rollback path is the one with XMage's consent dialog at every opponent. Leaving this false
            // made the client's undo button a request XMage always refused.
            .SetField("rollbackTurnsAllowed", JavaValue.Bool(true))
            .SetField("spectatorsAllowed", JavaValue.Bool(spectatorsAllowed))
            .SetField("winsNeeded", JavaValue.Int(Math.Clamp(winsNeeded, 1, MostWins)))
            .SetField("attackOption", new JavaEnum(XmageClasses.MultiplayerAttackOption, "MULTIPLE"))
            .SetField("bannedUsers", none)
            .SetField("deckType", JavaValue.Text(deckType))
            .SetField("gameType", JavaValue.Text(gameType))
            .SetField("globalEmblemCards", none)
            .SetField("matchBufferTime", new JavaEnum(XmageClasses.MatchBufferTime, "NONE"))
            .SetField("matchTimeLimit", new JavaEnum(XmageClasses.MatchTimeLimit, TimeLimit(clockMinutes)))
            .SetField("mulliganType", new JavaEnum(XmageClasses.MulliganType, mulligan is "london" or "vancouver" or "paris"
                ? mulligan.ToUpperInvariant() : "GAME_DEFAULT"))
            .SetField("name", JavaValue.Text(name.Trim()))
            .SetField("password", JavaValue.Text(password))
            .SetField("perPlayerEmblemCards", none)
            .SetField("playerTypes", seats)
            .SetField("range", new JavaEnum(XmageClasses.RangeOfInfluence, "ALL"))
            .SetField("skillLevel", new JavaEnum(XmageClasses.SkillLevel, "CASUAL"));
    }

    /// <summary>
    /// The default XMage game mode for a lobby the client asked for without naming a mode: two seats
    /// play "Two Player Duel", more than two play "Commander Free For All" when the format has a
    /// commander, and otherwise the first mode the server offers whose player range fits.
    /// </summary>
    /// <remarks>
    /// XMage needs a mode name on creation and the TCGEngine message offers a seat count and a deck
    /// format instead, so the mode is chosen from the server's own list - never invented.
    /// </remarks>
    public static string? DefaultGameMode(IReadOnlyList<XmageGameMode> modes, int players, string deckType)
    {
        var wanted = players <= 2 ? "Two Player Duel"
            : IsCommanderVariant(deckType) ? "Commander Free For All"
            : null;
        if (wanted is not null
            && modes.Any(mode => string.Equals(mode.Name, wanted, StringComparison.Ordinal)
                && mode.MinPlayers <= players && players <= mode.MaxPlayers))
        {
            return wanted;
        }

        return modes
            .Where(mode => mode.MinPlayers <= players && players <= mode.MaxPlayers)
            .OrderBy(mode => Math.Abs(mode.MaxPlayers - players))
            .Select(mode => mode.Name)
            .FirstOrDefault();
    }
}

/// <summary>
/// Who is asking, and where they sit, so a lobby projection can mark the reader's own seat.
/// </summary>
/// <param name="SessionId">The bridge session id the client holds from its welcome.</param>
/// <param name="XmageName">The name XMage knows this session by, which is what the seat rows carry.</param>
/// <param name="SeatedTableId">The table the reader sits at, or null for nobody.</param>
/// <param name="DeckId">The deck id the reader handed over, so their seat can name it back.</param>
/// <param name="DeckName">Its label.</param>
/// <param name="Ready">Whether the reader said they are ready. See <c>XmageTableMap.ToSeat</c> for why only the reader's own readiness is ever claimed.</param>
/// <param name="HostedTableId">The table this session created, or null. Only a created table has a host the bridge can point at.</param>
/// <param name="PendingBots">The bots the reader set up for bot seats of the table they created, by seat index, not yet seated by XMage. Shown only to that reader.</param>
/// <param name="HostBots">The reader's own host bots seated at the table they created (servers without a game AI), by XMage player name. Shown only to that reader.</param>
public sealed record LobbySelf(
    string SessionId,
    string XmageName,
    Guid? SeatedTableId,
    string? DeckId,
    string? DeckName,
    bool Ready,
    Guid? HostedTableId,
    IReadOnlyDictionary<int, PendingBotSeat>? PendingBots = null,
    IReadOnlyDictionary<string, PendingBotSeat>? HostBots = null)
{
    /// <summary>A viewer who is not seated anywhere, which is what a lobby list is built for.</summary>
    public static LobbySelf Browsing(string sessionId, string xmageName)
        => new(sessionId, xmageName, null, null, null, false, null);
}

/// <summary>
/// A bot the host of a table set up for a bot seat, kept by the bridge until the start hands it to XMage.
/// </summary>
/// <param name="Name">The player name XMage will show, <c>Bot N</c> for seat index N-1.</param>
/// <param name="DeckId">The bridge deck id of its deck, when it has one the client can name.</param>
/// <param name="DeckName">Its deck's label.</param>
public sealed record PendingBotSeat(string Name, string? DeckId, string DeckName);
