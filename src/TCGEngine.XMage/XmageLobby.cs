namespace TCGEngine.XMage;

/// <summary>
/// The lobby views an XMage server sends, read out of the Java objects a reply carries.
///
/// WHY RECORDS RATHER THAN HANDING THE <see cref="JavaObject"/> AROUND. A reply is a graph of field
/// names that only exist on the far side of the protocol; the one place worth pinning them down is here,
/// once, with the capture line each name came from, so that a table's <c>seatsInfo</c> is not retyped at
/// six call sites. What the records deliberately do NOT do is interpret: <c>"2/4"</c> stays text, because
/// XMage writes it, and inventing a parsed seat count here would be this bridge reading its own meaning
/// into a server's string.
///
/// WHICH FIELDS ARE OPTIONAL is taken from the bytes, not from the class names. Several fields the class
/// contract presents as plain values are absent or null for a guest lobby (<c>flagName</c>,
/// <c>soundToPlay</c>, <c>turnInfo</c>), and two of them - <c>quitRatio</c> and <c>minimumRating</c> -
/// arrive as TEXT in a <c>TableView</c> ("100", "0") while the same names are integers in
/// <c>UserData</c>. Reading those two as integers throws; the helpers below take both and say why.
/// </summary>
public static class XmageLobby
{
    /// <summary>The class name of the server-state reply, checked rather than assumed because a wrong one means the server answered a different call.</summary>
    public const string ServerStateClass = "mage.interfaces.ServerState";

    private const string TableViewClass = "mage.view.TableView";
    private const string SeatViewClass = "mage.view.SeatView";
    private const string ChatMessageClass = "mage.view.ChatMessage";

    /// <summary>
    /// Reads the answer of <c>getServerState</c>: the server's protocol version, which the caller must
    /// check, and the lists a lobby screen is built from.
    /// </summary>
    /// <remarks>
    /// Evidence: reply 6 of <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_1_p17171.bin</c> -
    /// 52 deck types, 23 draft cubes, 17 game modes, 21 tournament modes, player types as an enum array,
    /// and <c>version</c> 1.4.63 "V2" built "2026-11-17 17:59".
    /// </remarks>
    public static XmageServerState ReadServerState(JavaValue state)
    {
        if (state is not JavaObject objectValue || objectValue.ClassName != ServerStateClass)
        {
            throw new XmageProtocolException($"expected {ServerStateClass}, got {state.ClassName}");
        }

        var version = objectValue.Field("version").AsObject();
        var protocol = $"{version.IntegerField("major")}.{version.IntegerField("minor")}.{version.IntegerField("release")}"
            + $"-{version.StringField("releaseInfo")}";
        return new XmageServerState(
            protocol,
            version.StringField("buildTime"),
            (int)objectValue.IntegerField("cardsContentVersion"),
            (int)objectValue.IntegerField("expansionsContentVersion"),
            objectValue.BooleanField("testMode"),
            TextList(objectValue.Field("deckTypes")),
            TextList(objectValue.Field("draftCubes")),
            TextList(objectValue.Field("playerTypes")),
            GameModes(objectValue.Field("gameTypes")),
            GameModes(objectValue.Field("tournamentTypes")));
    }

    /// <summary>
    /// Reads the answer of <c>roomGetAllTables</c>: one <c>mage.view.TableView</c> per table.
    /// </summary>
    /// <remarks>
    /// Evidence: reply 9 of the capture, 22 tables, every field
    /// <c>XmageJavaStreamTests.TableListDecodesIntoTheLobbyTheReferenceClientPrinted</c> pins - and the
    /// names line up with the columns of <c>lobby-snapshot.txt</c>, which is the same bytes read by the
    /// reference client.
    /// </remarks>
    public static IReadOnlyList<XmageTable> ReadTables(JavaValue tables)
        => Objects(tables, TableViewClass).Select(XmageTable.Read).ToList();

    /// <summary>
    /// Reads the answer of <c>roomGetUsers</c>: the room's counters and the players in it.
    /// </summary>
    /// <remarks>
    /// THE SHAPE, VERIFIED AGAINST THE LIVE SERVER on 2026-12-11 (beta.xmage.today), because the
    /// reference client's naming hides it: the answer is a one-element <c>ArrayList</c> holding a
    /// <c>mage.view.RoomUsersView</c> - <c>numberActiveGames</c>, <c>numberGameThreads</c>,
    /// <c>numberMaxGames</c> and <c>usersView</c> - and each row of <c>usersView</c> is a
    /// <c>mage.view.UsersView</c>. The row class is named as if it were the whole list; a reader that
    /// guessed <c>UserInView</c> from the reference's variable names refuses a perfectly good roster of
    /// 59 players. This is the one lobby reply the capture does not contain, so the live run is what
    /// settled it.
    /// </remarks>
    public static XmageRoomRoster ReadRoster(JavaValue users)
    {
        var room = JavaCollections.TryItems(users, out var rooms)
            ? rooms.FirstOrDefault() ?? JavaValue.Null
            : users;
        if (room.IsNull) return new XmageRoomRoster(Array.Empty<XmageRoomUser>(), 0, 0, 0);

        var view = room.AsObject();
        var rows = view.TryField("usersView", out var roster) && !roster.IsNull
            ? Objects(roster, "mage.view.UsersView")
            : Array.Empty<JavaObject>();
        var number = new Func<string, int>(field => (int)(OptionalInteger(view, field) ?? 0));
        return new XmageRoomRoster(
            rows.Select(XmageRoomUser.Read).ToList(),
            number("numberActiveGames"),
            number("numberGameThreads"),
            number("numberMaxGames"));
    }

    /// <summary>Reads a lobby or game chat line: the payload of a <c>CHATMESSAGE</c> push.</summary>
    /// <remarks>
    /// Evidence: the gzip payload of <c>wire_server_005718_3_p17179.bin</c> inflates to exactly one
    /// <c>mage.view.ChatMessage</c> - <c>messageType=STATUS</c>, <c>color=BLUE</c>,
    /// <c>message="TCGWireProbe has joined"</c>, <c>username</c>, <c>soundToPlay</c> and <c>turnInfo</c>
    /// null, and a <c>time</c> that is a <c>java.util.Date</c> whose only content is block data.
    /// </remarks>
    public static XmageChatMessage ReadChatMessage(JavaValue message)
    {
        if (message is not JavaObject objectValue || objectValue.ClassName != ChatMessageClass)
        {
            throw new XmageProtocolException($"expected {ChatMessageClass}, got {message.ClassName}");
        }

        return new XmageChatMessage(
            objectValue.Field("messageType").AsText(),
            OptionalText(objectValue, "username") ?? "",
            objectValue.StringField("message"),
            OptionalText(objectValue, "color"),
            OptionalText(objectValue, "soundToPlay"),
            OptionalText(objectValue, "turnInfo"),
            OptionalMillis(objectValue, "time"));
    }

    /// <summary>The objects of a list reply, each checked against the class the call is supposed to answer with.</summary>
    private static IReadOnlyList<JavaObject> Objects(JavaValue value, string expectedClass)
    {
        if (JavaCollections.TryItems(value, out var items))
        {
            return items.Select(item => Checked(item, expectedClass)).ToList();
        }

        if (value is JavaObject single && single.ClassName == expectedClass) return new[] { single };
        throw new XmageProtocolException($"expected a Java list of {expectedClass}, got {value.ClassName}");
    }

    private static JavaObject Checked(JavaValue item, string expectedClass)
        => item is JavaObject objectValue && objectValue.ClassName == expectedClass
            ? objectValue
            : throw new XmageProtocolException($"a lobby list carried {item.ClassName} where {expectedClass} belongs");

    /// <summary>A list or array of strings or enum constants, which is how the server sends both its deck-type list and its player-type array.</summary>
    private static IReadOnlyList<string> TextList(JavaValue value)
        => JavaCollections.TryItems(value, out var items)
            ? items.Select(item => item.AsText()).ToList()
            : throw new XmageProtocolException($"expected a Java list or array of names, got {value.ClassName}");

    /// <summary>The game and tournament modes, which arrive as a list of <c>GameTypeView</c> or <c>TournamentTypeView</c> with the same four fields that matter here.</summary>
    private static IReadOnlyList<XmageGameMode> GameModes(JavaValue value)
    {
        if (!JavaCollections.TryItems(value, out var list))
        {
            throw new XmageProtocolException($"expected a Java list of game modes, got {value.ClassName}");
        }

        var modes = new List<XmageGameMode>();
        foreach (var item in list)
        {
            var mode = item.AsObject();
            modes.Add(new XmageGameMode(
                mode.StringField("name"),
                (int)(OptionalInteger(mode, "minPlayers") ?? 0),
                (int)(OptionalInteger(mode, "maxPlayers") ?? 0))
            {
                // A TournamentTypeView's flags; a GameTypeView has none of them, and every one stays false there.
                Boosters = (int)(OptionalInteger(mode, "numBoosters") ?? 0),
                Draft = OptionalInteger(mode, "draft") == 1,
                Limited = OptionalInteger(mode, "limited") == 1,
                Cube = OptionalInteger(mode, "cubeBooster") == 1,
                Elimination = OptionalInteger(mode, "elimination") == 1,
                RandomSets = OptionalInteger(mode, "random") == 1 || OptionalInteger(mode, "reshuffled") == 1
                    || OptionalInteger(mode, "richMan") == 1,
                Jumpstart = OptionalInteger(mode, "jumpstart") == 1,
            });
        }

        return modes;
    }

    /// <summary>
    /// A named field the server may leave out, null out, or send empty: a text field such as a flag, or an
    /// enum constant such as a chat colour.
    /// </summary>
    /// <remarks>
    /// Both forms are on the wire in the same reply: the lobby chat push in
    /// <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_3_p17179.bin</c> carries
    /// <c>color=mage.view.ChatMessage$MessageColor.BLUE</c> as a <c>TC_ENUM</c> and
    /// <c>messageType=STATUS</c> likewise, while <c>soundToPlay</c> and <c>turnInfo</c> are strings and
    /// null. Reading only <c>TC_STRING</c> reports a coloured line as colourless, which is the kind of gap
    /// that survives review because nothing throws.
    /// </remarks>
    internal static string? OptionalText(JavaObject value, string field) => value.TryField(field, out var found) switch
    {
        false => null,
        _ when found is JavaString text => text.Value.Length > 0 ? text.Value : null,
        _ when found is JavaEnum constant => constant.Name,
        _ => null,
    };

    /// <summary>
    /// A number that may be missing, or may be sent as text - both of which the server does.
    ///
    /// The text case is not hypothetical: in reply 9 of the capture a <c>TableView</c> carries
    /// <c>quitRatio="100"</c> and <c>minimumRating="0"</c> as <c>java.lang.String</c> while
    /// <c>UserData</c> declares both as <c>int</c>. Insisting on one type would throw on a lobby that is
    /// perfectly well formed, so both are accepted and anything else is refused.
    /// </summary>
    internal static long? OptionalInteger(JavaObject value, string field)
    {
        if (!value.TryField(field, out var found) || found.IsNull) return null;
        if (found is JavaInteger number) return number.Value;
        if (found is JavaBoolean flag) return flag.Value ? 1 : 0;
        if (found is JavaString text)
        {
            return long.TryParse(text.Value.Trim(), out var parsed)
                ? parsed
                : throw new XmageProtocolException($"field '{field}' is the text '{text.Value}', which is not a number");
        }

        throw new XmageProtocolException($"field '{field}' is a {found.ClassName}, which is not a number");
    }

    /// <summary>A <c>java.util.Date</c> field that may be absent or null, as epoch milliseconds.</summary>
    internal static long? OptionalMillis(JavaObject value, string field)
        => value.TryField(field, out var found) && found is JavaObject date && date.ClassName == "java.util.Date"
            ? date.DateMillis()
            : (long?)null;

    /// <summary>A GUID field that may be absent or null.</summary>
    internal static Guid? OptionalGuid(JavaObject value, string field)
        => value.TryField(field, out var found) && found is JavaObject id && id.TryGetGuid(out var parsed)
            ? parsed
            : (Guid?)null;
}

/// <summary>
/// The answer of <c>getServerState</c>: the server's protocol version and the lists a lobby is drawn from.
/// </summary>
/// <param name="ProtocolVersion">The version in the form the client must agree with, such as <c>1.4.64-V1</c>.</param>
/// <param name="BuildTime">When the server's build was cut, in its own words: <c>2026-11-17 17:59</c>.</param>
/// <param name="CardsContentVersion">How many content updates the server's card data has - useful when a card the client cannot find is really a version gap.</param>
/// <param name="ExpansionsContentVersion">The same for expansions.</param>
/// <param name="TestMode">Whether the server says it is a test server.</param>
/// <param name="DeckTypes">The deck formats it accepts, in its own order (52 on beta.xmage.today).</param>
/// <param name="DraftCubes">The cubes a limited table can use.</param>
/// <param name="PlayerTypes">The seat types it offers, as enum constant names.</param>
/// <param name="GameModes">The game modes a table can be created with (17 on beta.xmage.today).</param>
/// <param name="TournamentModes">The tournament modes (21 there).</param>
public sealed record XmageServerState(
    string ProtocolVersion,
    string BuildTime,
    int CardsContentVersion,
    int ExpansionsContentVersion,
    bool TestMode,
    IReadOnlyList<string> DeckTypes,
    IReadOnlyList<string> DraftCubes,
    IReadOnlyList<string> PlayerTypes,
    IReadOnlyList<XmageGameMode> GameModes,
    IReadOnlyList<XmageGameMode> TournamentModes)
{
    /// <summary>The version to speak with this server.</summary>
    /// <remarks>
    /// An XMage protocol version is a Java class graph. The versions this layer has the class numbers of are spoken,
    /// and so is a newer one: a release changes cards far more often than a class this client writes. An older one,
    /// or a version text that is none, is refused before the login, in one sentence instead of an unreadable
    /// remoting exception.
    /// </remarks>
    /// <exception cref="XmageVersionMismatchException">The server's version is one this layer cannot speak.</exception>
    public XmageWireVersion RequireVersion()
        => XmageWireVersion.TryParse(ProtocolVersion, out var version) && !version.IsTooOld
            ? version
            : throw new XmageVersionMismatchException(ProtocolVersion);
}

/// <summary>A game or tournament mode a table can be created with.</summary>
/// <param name="Name">The mode as the server names it, which is also the string a created table has to send back.</param>
/// <param name="MinPlayers">The smallest seat count the mode allows.</param>
/// <param name="MaxPlayers">The largest seat count the mode allows.</param>
public sealed record XmageGameMode(string Name, int MinPlayers, int MaxPlayers)
{
    /// <summary>Packs per player of a Limited tournament mode.</summary>
    public int Boosters { get; init; }

    /// <summary>The mode drafts its packs (a booster draft) instead of opening them (sealed).</summary>
    public bool Draft { get; init; }

    /// <summary>The decks are built from packs at the event, not brought.</summary>
    public bool Limited { get; init; }

    /// <summary>The packs come from a cube instead of a set.</summary>
    public bool Cube { get; init; }

    /// <summary>Single elimination; otherwise Swiss rounds.</summary>
    public bool Elimination { get; init; }

    /// <summary>The packs are drawn from a random choice of sets (Random, Reshuffled, Rich Man).</summary>
    public bool RandomSets { get; init; }

    /// <summary>Jumpstart: half-decks instead of packs.</summary>
    public bool Jumpstart { get; init; }
}

/// <summary>
/// One row of the lobby: a <c>mage.view.TableView</c>.
/// </summary>
/// <param name="Id">The <c>tableId</c> every later call about this table quotes.</param>
/// <param name="Name">The table's name as its players chose it.</param>
/// <param name="SeatsInfo">The seat count as the server writes it, <c>"2/4"</c>. Kept as text: it is a display string XMage built, and a lobby shows it verbatim.</param>
/// <param name="State">The <c>mage.constants.TableState</c> constant: <c>WAITING</c>, <c>STARTING</c>, <c>DUELING</c>.</param>
/// <param name="StateText">The server's own sentence, such as <c>Waiting for players (1/2)</c>.</param>
/// <param name="GameType">The game mode, such as <c>Commander Free For All</c>.</param>
/// <param name="DeckType">The deck format, such as <c>Commander</c>.</param>
/// <param name="ControllerName">Who created the table.</param>
/// <param name="Seats">The seats, in seat order, empty ones included.</param>
/// <param name="Rated">Whether the table plays rated matches, which is what makes a quit count against a player.</param>
/// <param name="Tournament">Whether the table is running a tournament rather than a single match.</param>
/// <param name="Limited">Whether the deck format is limited, which is the server's own flag and not something a client infers from a format name.</param>
/// <param name="Passworded">Whether a password is needed to sit down.</param>
/// <param name="SpectatorsAllowed">Whether players who are not seated may watch.</param>
/// <param name="MinimumRating">The rating floor, when the table sets one. Text on the wire, a number here.</param>
/// <param name="QuitRatio">The highest quit percentage the table accepts, likewise text on the wire.</param>
/// <param name="SkillLevel">The <c>mage.constants.SkillLevel</c> constant name, such as <c>SERIOUS</c>.</param>
/// <param name="ShortInfo">The one-line summary the lobby column shows, such as <c>Wins: 2, Time: 40m, RB, SP</c>.</param>
/// <param name="FullInfo">The multi-line summary of the same facts, with the <c>&lt;br&gt;</c> separators the server wrote for a tooltip.</param>
/// <param name="CreatedMillis">When the table was created, from a <c>java.util.Date</c> whose only content is block data.</param>
public sealed record XmageTable(
    Guid Id,
    string Name,
    string SeatsInfo,
    string State,
    string StateText,
    string GameType,
    string DeckType,
    string ControllerName,
    IReadOnlyList<XmageSeat> Seats,
    bool Rated,
    bool Tournament,
    bool Limited,
    bool Passworded,
    bool SpectatorsAllowed,
    int? MinimumRating,
    int? QuitRatio,
    string? SkillLevel,
    string? ShortInfo,
    string? FullInfo,
    long? CreatedMillis)
{
    /// <summary>When the table was created, as far as the server's clock says.</summary>
    public DateTimeOffset? CreatedAt => CreatedMillis is { } millis
        ? DateTimeOffset.FromUnixTimeMilliseconds(millis)
        : null;

    /// <summary>True while the table still has an empty seat and is not already playing.</summary>
    public bool IsWaiting => State == "WAITING";

    /// <summary>
    /// True until the match starts: waiting for players, or full and waiting for its owner's start
    /// (<c>READY_TO_START</c>). XMage still lets a seated player leave then
    /// (<c>MageServerImpl.roomLeaveTableOrTournament</c>, <c>TableController.leaveTable</c>).
    /// </summary>
    public bool IsBeforeStart => State is "WAITING" or "READY_TO_START";

    /// <summary>Reads one <c>TableView</c>.</summary>
    public static XmageTable Read(JavaObject view)
    {
        var seats = view.TryField("seats", out var seatsValue) && JavaCollections.TryItems(seatsValue, out var sent)
            ? sent.Select(seat => XmageSeat.Read(seat.AsObject())).ToList()
            : (IReadOnlyList<XmageSeat>)Array.Empty<XmageSeat>();
        return new XmageTable(
            XmageLobby.OptionalGuid(view, "tableId") ?? Guid.Empty,
            view.StringField("tableName"),
            view.StringField("seatsInfo"),
            view.Field("tableState").AsText(),
            view.StringField("tableStateText"),
            view.StringField("gameType"),
            view.StringField("deckType"),
            view.StringField("controllerName"),
            seats,
            view.BooleanField("rated"),
            view.BooleanField("isTournament"),
            view.BooleanField("limited"),
            view.BooleanField("passworded"),
            view.BooleanField("spectatorsAllowed"),
            (int?)XmageLobby.OptionalInteger(view, "minimumRating"),
            (int?)XmageLobby.OptionalInteger(view, "quitRatio"),
            view.TryField("skillLevel", out var skill) && skill is JavaEnum constant ? constant.Name : null,
            XmageLobby.OptionalText(view, "additionalInfoShort"),
            XmageLobby.OptionalText(view, "additionalInfoFull"),
            XmageLobby.OptionalMillis(view, "createTime"));
    }
}

/// <summary>
/// One seat of a table: a <c>mage.view.SeatView</c>. An empty seat is present too, with an empty player
/// name, which is how the lobby's <c>"1/4"</c> and the seat rows agree.
/// </summary>
/// <remarks>
/// Evidence: the four seats of "Bracke 3" in reply 9 of the capture - <c>Fluxient</c>, <c>Angelic</c>,
/// and two empty ones - each carrying a <c>mage.players.PlayerType</c> constant.
/// </remarks>
public sealed record XmageSeat(
    Guid? PlayerId,
    string PlayerName,
    string PlayerType,
    string? Flag,
    string? History,
    int? ConstructedRating,
    int? GeneralRating,
    int? LimitedRating)
{
    /// <summary>True when a player sits here. XMage leaves the name empty rather than omitting the seat.</summary>
    public bool IsTaken => PlayerName.Length > 0;

    /// <summary>Reads one <c>SeatView</c>.</summary>
    public static XmageSeat Read(JavaObject seat)
    {
        if (seat.ClassName != "mage.view.SeatView")
        {
            throw new XmageProtocolException($"expected mage.view.SeatView, got {seat.ClassName}");
        }

        return new XmageSeat(
            // `playerId` is the player's UUID and not a seat number - reply 9 of the capture writes it as
            // a java.util.UUID - and it is null for a seat nobody has taken, which is why it is nullable
            // here rather than Guid.Empty for an empty chair.
            XmageLobby.OptionalGuid(seat, "playerId"),
            seat.StringField("playerName"),
            seat.Field("playerType").AsText(),
            XmageLobby.OptionalText(seat, "flagName"),
            XmageLobby.OptionalText(seat, "history"),
            (int?)XmageLobby.OptionalInteger(seat, "constructedRating"),
            (int?)XmageLobby.OptionalInteger(seat, "generalRating"),
            (int?)XmageLobby.OptionalInteger(seat, "limitedRating"));
    }
}

/// <summary>
/// </summary>
/// <remarks>
/// The row fields are the ones the reference client reads
/// (<c>xmage-rust/src/lobby.rs:156-179</c>) and the live server sends. They are kept as text because
/// XMage sends display strings - its own lobby draws them into columns unchanged - and turning
/// <c>"Matches: 25 (T:4 Q:5) (36%)"</c> into a number here would be inventing a format.
/// </remarks>
/// <summary>
/// The answer of <c>roomGetUsers</c>: who is in the room, and what the server says about its load.
/// </summary>
/// <param name="Users">The players, one row per player.</param>
/// <param name="ActiveGames">Games in progress in this room.</param>
/// <param name="GameThreads">The server's game threads, which differ from the active games while games
/// are sideboarding or dying - the stock lobby shows both.</param>
/// <param name="MaxGames">How many games the server is configured to run at once.</param>
public sealed record XmageRoomRoster(
    IReadOnlyList<XmageRoomUser> Users,
    int ActiveGames,
    int GameThreads,
    int MaxGames);

/// <summary>
/// One XMage room user: a row of the <c>usersView</c> list in the answer of <c>roomGetUsers</c>.
/// </summary>
/// <remarks>
/// The field names are the ones the reference client reads
/// (<c>xmage-rust/src/lobby.rs:156-179</c>) and the live server sends. They stay text on purpose: XMage
/// writes display strings, and its own lobby draws them into columns unchanged. Turning
/// <c>"Matches: 25 (T:4 Q:5) (36%)"</c> into numbers here would invent a format the server is free to
/// change.
/// </remarks>
public sealed record XmageRoomUser(
    string Name,
    string? Flag,
    string Activity,
    string MatchHistory,
    string TournamentHistory,
    int? ConstructedRating,
    int? LimitedRating,
    int? MatchQuitRatio,
    int? TournamentQuitRatio,
    string? Ping)
{
    /// <summary>Reads one user entry.</summary>
    public static XmageRoomUser Read(JavaObject user) => new(
        user.StringField("userName"),
        XmageLobby.OptionalText(user, "flagName"),
        XmageLobby.OptionalText(user, "infoGames") ?? "",
        XmageLobby.OptionalText(user, "matchHistory") ?? "",
        XmageLobby.OptionalText(user, "tourneyHistory") ?? "",
        (int?)XmageLobby.OptionalInteger(user, "constructedRating"),
        (int?)XmageLobby.OptionalInteger(user, "limitedRating"),
        (int?)XmageLobby.OptionalInteger(user, "matchQuitRatio"),
        (int?)XmageLobby.OptionalInteger(user, "tourneyQuitRatio"),
        XmageLobby.OptionalText(user, "infoPing"));
}

/// <summary>
/// One chat line, as a <c>CHATMESSAGE</c> push carries it.
/// </summary>
/// <param name="Kind">The <c>mage.view.ChatMessage$MessageType</c> constant: <c>TALK</c>, <c>STATUS</c>, <c>WHISPER_FROM</c>.</param>
/// <param name="Sender">Who said it, empty for a server status line.</param>
/// <param name="Message">The words.</param>
/// <param name="Color">The colour XMage asks for, when it asks for one.</param>
/// <param name="Sound">A sound name such as <c>PlayerLeft</c>, which is how the stock client notices a player arriving.</param>
/// <param name="Turn">The game turn stamp of a table's chat, such as <c>T3</c>.</param>
/// <param name="SentMillis">When it was said, from the <c>java.util.Date</c> the message carries.</param>
public sealed record XmageChatMessage(
    string Kind,
    string Sender,
    string Message,
    string? Color,
    string? Sound,
    string? Turn,
    long? SentMillis)
{
    /// <summary>When the line was said, as far as the server's clock says.</summary>
    public DateTimeOffset? SentAt => SentMillis is { } millis ? DateTimeOffset.FromUnixTimeMilliseconds(millis) : null;

    /// <summary>Reads one <c>mage.view.ChatMessage</c>.</summary>
    public static XmageChatMessage Read(JavaValue message) => XmageLobby.ReadChatMessage(message);
}
