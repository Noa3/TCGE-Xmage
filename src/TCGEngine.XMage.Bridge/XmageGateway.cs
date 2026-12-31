// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// The bridge's hands on one XMage session: the calls the lobby half needs, and the pushes that lobby
/// half has to react to.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this type exists beside <see cref="XmageSession"/>.</b> M1b stopped at the lobby on purpose:
/// <c>XmageSession</c> reads state and leaves, and everything that would need a table stayed out of it
/// (<c>src/TCGEngine.XMage/XmageSession.cs</c>: "everything that would need a table - joining, seating,
/// decks, gameplay - stays out"). Sitting down is the bridge's business, so the calls for it live here,
/// on top of the transport <c>XmageSession</c> already exposes, and the protocol translation lives one
/// type further along in <c>BridgeSession</c>.
/// </para>
/// <para>
/// <b>Every method is one XMage call, quoted with its source.</b> The method names, parameter order and
/// parameter types are the reference client's
/// (<c>scratch/xmage-bridge/xmage-rust/src/client.rs</c>, cited per call) - not this bridge's guess at
/// what an XMage server probably accepts. A primitive parameter is boxed as <c>java.lang.Integer</c>
/// while its signature string stays <c>int</c>, which is how the reference sends a seat's skill level.
/// </para>
/// <para>
/// <b>The pump.</b> XMage pushes over callback sockets the client dials, so a bridge that only answers
/// requests would never learn that a table disappeared. One thread per session drains
/// <see cref="XmageSession.TryDequeueCallback"/>, turns pushes into events, and keeps the notices XMage
/// sends alongside a refusal so the refusal a player reads names a reason.
/// </para>
/// </remarks>
public sealed partial class XmageGateway : IDisposable
{
    /// <summary>The line to XMage; a restored line replaces it (<c>XmageGateway.Return.cs</c>).</summary>
    private volatile XmageSession _session;
    private readonly BridgeConfig _config;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly BlockingCollection<BridgeNotice> _notices = new(boundedCapacity: 32);
    private readonly ConcurrentDictionary<Guid, byte> _joinedTables = new();
    private Thread _pump;
    private int _pumpStarted;

    /// <summary>Set while one client request is in flight, so a notice lands on the request that caused it instead of on a later one.</summary>
    private int _inFlight;

    /// <summary>Raised when a push says the room's tables changed, so a lobby list can be re-read and pushed.</summary>
    public event Action? TablesChanged;

    /// <summary>Raised for a chat line, with the chat session it belongs to. That id, not a room id, is what a push's <c>objectId</c> carries.</summary>
    public event Action<Guid, XmageChatMessage>? ChatReceived;

    /// <summary>
    /// Raised when XMage names a game this session belongs to. The host's own start path consumes it
    /// through <see cref="AwaitGameStart"/>; a guest that was already seated has no request waiting and
    /// uses this event to join the game the host started.
    /// </summary>
    public event Action<Guid, Guid?, Guid>? GameStarted;

    /// <summary>XMage is waiting for this player to accept or refuse a permission request.</summary>
    public event Action<XmageUserRequest>? UserRequestReceived;

    /// <summary>Raised for a notice no request was waiting for - server prose about this player or their table.</summary>
    public event Action<BridgeNotice>? UnclaimedNotice;

    /// <summary>Raised once when the transport died or XMage said the session is gone. The reason is for the client to read, not for a log.</summary>
    public event Action<string>? ConnectionLost;

    public XmageGateway(XmageSession session, BridgeConfig config)
    {
        _session = session;
        _config = config;
        _pump = new Thread(PumpLoop) { IsBackground = true, Name = "xmage-bridge-pump" };
    }

    /// <summary>The session this gateway drives.</summary>
    public XmageSession Session => _session;

    /// <summary>The name XMage knows this player by.</summary>
    public string GuestName => _session.GuestName;

    /// <summary>The main room, which every table call quotes.</summary>
    public Guid MainRoomId => _session.MainRoomId;

    /// <summary>The server's state, read at sign-in: version, deck types, game modes.</summary>
    public XmageServerState ServerState => _session.ServerState;

    /// <summary>Starts the callback pump. Idempotent.</summary>
    public void Start()
    {
        if (Interlocked.Exchange(ref _pumpStarted, 1) != 0) return;
        _pump.Start();
    }

    /// <summary>
    /// The tables of the main room, from one <c>roomGetAllTables</c>. The answer already carries every
    /// table and every seat, so a lobby list never costs a round trip per table
    /// (<c>XmageLobby.ReadTables</c> reads 22 rows out of the single reply 9 of the capture).
    /// </summary>
    public IReadOnlyList<XmageTable> ListTables() => _session.ListTables();

    /// <summary>
    /// The players in XMage's main room: <c>roomGetUsers(mainRoom)</c>, the list its own lobby shows
    /// beside the chat. Names only - the ratings and activity columns are XMage's lobby decoration,
    /// and this bridge's chat needs the one field a whisper's command grammar takes.
    /// </summary>
    public IReadOnlyList<string> ListUsers() => _session.ListUsers()
        .Select(user => user.Name)
        .Where(name => name.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>One table by id: <c>roomGetTableById(room, table)</c> (<c>xmage-rust/src/client.rs:478-484</c>). Cheaper than the whole list when only one row moved.</summary>
    public XmageTable ReadTable(Guid tableId)
    {
        var answer = Call("roomGetTableById",
            XmageCalls.UuidArgument(MainRoomId), XmageCalls.UuidArgument(tableId));
        return XmageTable.Read(answer.AsObject());
    }

    /// <summary>
    /// Creates a table: <c>roomCreateTable(session, room, MatchOptions)</c>
    /// (<c>xmage-rust/src/client.rs:918-936</c>). XMage answers with the new table's <c>TableView</c>,
    /// which is the only way the caller learns the id it just got.
    /// </summary>
    public XmageTable CreateTable(JavaObject matchOptions)
        => XmageTable.Read(Call("roomCreateTable",
            XmageCalls.StringArgument(_session.SessionId),
            XmageCalls.UuidArgument(MainRoomId),
            (matchOptions, "mage.game.match.MatchOptions")).AsObject());

    /// <summary>
    /// Sits down: <c>roomJoinTable(session, room, table, name, playerType, skill, deck, password)</c>
    /// (<c>xmage-rust/src/client.rs:1103-1127</c>).
    /// </summary>
    /// <remarks>
    /// The deck travels on this call, and that is the fact the lobby mapping has to live with: XMage
    /// seats a player holding a deck, so this bridge cannot offer "sit down first, pick later" - it says
    /// so instead. A true answer means the seat was taken; the seat is <em>confirmed</em> by the
    /// <c>JOINED_TABLE</c> push, which is why the wait below exists
    /// (<c>await_join</c>, <c>xmage-rust/src/client.rs:1129-1181</c>).
    /// </remarks>
    public bool JoinTable(Guid tableId, XmageDeck deck, string password, bool waitForConfirmation,
        out string? refusal)
    {
        using var request = OpenNoticeWindow();
        JavaValue answer;
        try
        {
            answer = Call("roomJoinTable",
                XmageCalls.StringArgument(_session.SessionId),
                XmageCalls.UuidArgument(MainRoomId),
                XmageCalls.UuidArgument(tableId),
                XmageCalls.StringArgument(_session.GuestName),
                (new JavaEnum(XmageClasses.PlayerType, "HUMAN"), "mage.players.PlayerType"),
                (Boxed(1), "int"),
                (deck.ToDeckCardLists(), "mage.cards.decks.DeckCardLists"),
                XmageCalls.StringArgument(password));
        }
        catch (XmageRejectException error)
        {
            refusal = SeatRefusal(error, _session.GuestName);
            return false;
        }

        if (!RemotingChannel.ReadBoolean(answer, "roomJoinTable"))
        {
            refusal = request.Take("XMage declined the seat at this table.");
            return false;
        }

        if (!waitForConfirmation || AwaitJoinedTable(tableId, _config.JoinConfirmationWindow))
        {
            refusal = null;
            return true;
        }

        // Accepted and never confirmed. Standing up again is the reference's own recovery
        // (client.rs:1088-1096): leaving a held chair empty at a stranger's table for no reason is not a
        // bridge's contribution to a public server.
        var reason = request.Take("XMage accepted the seat but never confirmed it.");
        TryLeaveTable(tableId);
        refusal = reason;
        return false;
    }

    /// <summary>
    /// Seats one of XMage's computer players:
    /// <c>roomJoinTable(session, room, table, name, playerType, skill, deck, "")</c> - the call XMage's own
    /// client makes for every computer seat right after creating a table
    /// (<c>NewTableDialog.btnOKActionPerformed</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Meant for a helper session, never the table owner's.</b> XMage removes the whole table when its
    /// OWNER joins any player - a computer included - with a deck the format refuses
    /// (<c>TableController.joinTable</c>: "owner must create table with valid deck only"). The same refusal
    /// from any other session only answers false with a user message, so the bridge seats bots from a short
    /// session of its own and the worst a bad bot deck can do is fail that one join.
    /// </para>
    /// <para>
    /// <b>No confirmation push.</b> XMage tells only a human seat that it joined (<c>ccJoinedTable</c> is
    /// for <c>isHuman()</c> players), and a computer join checks no password; the caller confirms the seat by
    /// reading the table back.
    /// </para>
    /// </remarks>
    public bool JoinComputer(Guid tableId, string name, string playerType, int skill, XmageDeck deck,
        out string? refusal)
    {
        using var request = OpenNoticeWindow();
        JavaValue answer;
        try
        {
            answer = Call("roomJoinTable",
                XmageCalls.StringArgument(_session.SessionId),
                XmageCalls.UuidArgument(MainRoomId),
                XmageCalls.UuidArgument(tableId),
                XmageCalls.StringArgument(name),
                (new JavaEnum(XmageClasses.PlayerType, playerType), "mage.players.PlayerType"),
                (Boxed(skill), "int"),
                (deck.ToDeckCardLists(), "mage.cards.decks.DeckCardLists"),
                XmageCalls.StringArgument(string.Empty));
        }
        catch (XmageRejectException error)
        {
            refusal = SeatRefusal(error, name);
            return false;
        }

        if (RemotingChannel.ReadBoolean(answer, "roomJoinTable"))
        {
            refusal = null;
            return true;
        }

        refusal = request.Take($"XMage declined to seat {name} and sent no reason.");
        return false;
    }

    /// <summary>
    /// Why XMage threw instead of answering a seat. <c>Deck.load</c> throws for a card the server does not know, before any
    /// validation, and its first paragraph names the card; what follows are hints for XMage's own deck editor.
    /// </summary>
    internal static string SeatRefusal(XmageRejectException error, string name)
    {
        if (error.ServerMessage is { Length: > 0 } words) return XmageText.FirstParagraph(words);
        return $"XMage refused to seat {name} without a reason ({error.ServerClassName}); usually it does not know "
            + "a card of the deck by its set and number";
    }

    /// <summary>
    /// Hands a new deck to a table the player already sits at:
    /// <c>deckSubmit(session, table, DeckCardLists)</c> (<c>xmage-rust/src/client.rs:818-846</c>).
    /// </summary>
    public bool SubmitDeck(Guid tableId, XmageDeck deck, out string? refusal)
    {
        using var request = OpenNoticeWindow();
        var answer = Call("deckSubmit",
            XmageCalls.StringArgument(_session.SessionId),
            XmageCalls.UuidArgument(tableId),
            (deck.ToDeckCardLists(), "mage.cards.decks.DeckCardLists"));
        if (RemotingChannel.ReadBoolean(answer, "deckSubmit"))
        {
            refusal = null;
            return true;
        }

        // XMage validates a deck on its own machine, and when it refuses one it sends the reason as a
        // notice whose words name the cards. That sentence goes to the player verbatim: the bridge has no
        // catalogue of its own, so it neither second-guesses the verdict nor drops the cards quietly.
        refusal = request.Take(
            $"XMage did not accept the deck \"{deck.Name}\". Nothing was changed at the table.");
        return false;
    }

    /// <summary>
    /// Finds a chat session and joins it: <c>chatFindByRoom</c>/<c>chatFindByTable</c> then
    /// <c>chatJoin(chat, session, name)</c> (<c>xmage-rust/src/client.rs:323-337</c>).
    /// </summary>
    /// <remarks>
    /// The id this returns is the id a chat push's <c>objectId</c> carries - the chat session, not the
    /// room. Routing a room's chat by room id instead is how a bridge ends up showing nobody's words.
    /// </remarks>
    public Guid? JoinChat(string lookupMethod, Guid scope)
    {
        var found = Call(lookupMethod, XmageCalls.UuidArgument(scope));
        if (found.IsNull) return null;
        var chatId = RemotingChannel.ReadGuid(found, lookupMethod);
        // M1b's transport already speaks the subscription, so it is reused rather than restated. One
        // difference to note: the reference passes the player's name as chatJoin's third argument
        // (client.rs:330-336) while this helper sends an empty client name; XMage keys the subscription on
        // the session id, and the name only labels the client for its own cleanup.
        _session.Connection.ChatJoin(chatId);
        return chatId;
    }

    /// <summary>Joins a chat session whose id is known already: <c>chatJoin(chat, session, name)</c>.</summary>
    public void JoinChat(Guid chatId) => _session.Connection.ChatJoin(chatId);

    /// <summary>Says something in a chat session: <c>chatSendMessage(chat, name, text)</c> (<c>xmage-rust/src/client.rs:876-890</c>).</summary>
    public void SendChat(Guid chatId, string text)
        => Call("chatSendMessage",
            XmageCalls.UuidArgument(chatId),
            XmageCalls.StringArgument(_session.GuestName),
            XmageCalls.StringArgument(text));

    /// <summary>Leaves a chat session: <c>chatLeave(chat, session)</c> (<c>xmage-rust/src/client.rs:900-906</c>).</summary>
    public void LeaveChat(Guid chatId)
        => Call("chatLeave", XmageCalls.UuidArgument(chatId), XmageCalls.StringArgument(_session.SessionId));

    /// <summary>
    /// Stands up: <c>roomLeaveTableOrTournament(session, room, table)</c>
    /// (<c>xmage-rust/src/client.rs:1196-1211</c>). A false answer means XMage kept the seat - normally
    /// because the match has already started - and the caller says that rather than pretending the player
    /// left.
    /// </summary>
    public bool TryLeaveTable(Guid tableId)
    {
        try
        {
            using var request = OpenNoticeWindow();
            var answer = Call("roomLeaveTableOrTournament",
                XmageCalls.StringArgument(_session.SessionId),
                XmageCalls.UuidArgument(MainRoomId),
                XmageCalls.UuidArgument(tableId));
            return RemotingChannel.ReadBoolean(answer, "roomLeaveTableOrTournament");
        }
        catch (XmageRejectException)
        {
            return false;
        }
    }

    /// <summary>
    /// One game call, with the transport's own verdict checked on the way in and on the way out.
    /// </summary>
    private JavaValue Call(string method, params (JavaValue Value, string Signature)[] arguments)
    {
        ThrowIfLost();
        try
        {
            return _session.Connection.Call(method, arguments);
        }
        catch (XmageException error) when (error is XmageDisconnectedException || _session.Connection.IsClosed)
        {
            // Whatever the reader called it (a cut stream is often a protocol error), a call that ended the line is a lost line.
            Volatile.Write(ref _dyingCall, method);
            if (LostInCall(error.Message) is { } lost) throw lost;
            throw;
        }
        finally
        {
            ThrowIfLost();
        }
    }

    // ---- the game side (stage M3b)

    /// <summary>
    /// Starts the match of a table this session is seated at: <c>matchStart(sessionId, roomId, tableId)</c>.
    /// </summary>
    /// <remarks>
    /// A <c>true</c> answer is not a started game. XMage confirms a match with a separate
    /// <c>START_GAME</c> push, exactly as it confirms a seat with <c>JOINED_TABLE</c>
    /// (<c>execplan/xmage-bridge.md</c>, Surprises: "every mutating call needs a window in which to notice
    /// that second message"), so the caller follows this with <see cref="AwaitGameStart"/>.
    /// </remarks>
    public bool StartMatch(Guid tableId, out string? refusal)
    {
        using var request = OpenNoticeWindow();
        try
        {
            var answer = Call("matchStart",
                XmageCalls.StringArgument(_session.SessionId),
                XmageCalls.UuidArgument(MainRoomId),
                XmageCalls.UuidArgument(tableId));
            if (RemotingChannel.ReadBoolean(answer, "matchStart"))
            {
                refusal = null;
                return true;
            }
        }
        catch (XmageRejectException error)
        {
            refusal = error.ServerMessage is { Length: > 0 } words
                ? words
                : $"XMage refused to start the match ({error.ServerClassName}).";
            return false;
        }

        refusal = request.Take("The XMage server did not start the match and gave no reason.");
        return false;
    }

    /// <summary>
    /// Waits for the <c>START_GAME</c>/<c>WATCHGAME</c> push that names the game this session belongs to.
    /// </summary>
    public bool AwaitGameStart(Guid tableId, TimeSpan window, out Guid gameId, out Guid? playerId)
    {
        var deadline = DateTime.UtcNow + window;
        while (true)
        {
            while (_started.TryDequeue(out var started))
            {
                // A start nobody asked for stays in the queue: a game this session joined as a guest, or the next
                // one of a longer match. Taken for the answer here, it sends the host into a finished game.
                if (started.Table != tableId) continue;
                gameId = started.Game;
                playerId = started.Player;
                return true;
            }

            var left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero) break;
            if (_session.TryDequeueCallback(left < AwaitPoll ? left : AwaitPoll, out var callback)) Route(callback);
        }

        gameId = Guid.Empty;
        playerId = null;
        return false;
    }

    /// <summary>Joins a running game so its pushes reach this session. The answer is void: the pushes are the acknowledgement.</summary>
    public void JoinGame(Guid gameId) => _session.Connection.GameJoin(gameId);

    /// <summary>
    /// Asks XMage to let this session watch a running table:
    /// <c>roomWatchTable(session, room, table)</c> (<c>xmage-rust/src/client.rs:630-647</c>).
    /// </summary>
    /// <remarks>
    /// A true answer is not the game: XMage follows it with a <c>WATCHGAME</c> push naming the game and a
    /// null player id. The bridge records the table as joined before asking, because that push can arrive
    /// while this call is still on the wire; a watcher who set the field afterwards would drop it.
    /// </remarks>
    public bool WatchTable(Guid tableId, out string? refusal)
    {
        using var request = OpenNoticeWindow();
        try
        {
            var answer = Call("roomWatchTable",
                XmageCalls.StringArgument(_session.SessionId),
                XmageCalls.UuidArgument(MainRoomId),
                XmageCalls.UuidArgument(tableId));
            if (RemotingChannel.ReadBoolean(answer, "roomWatchTable"))
            {
                refusal = null;
                return true;
            }
        }
        catch (XmageRejectException error)
        {
            refusal = error.ServerMessage is { Length: > 0 } words
                ? $"XMage refused the watch: {words}"
                : "XMage refused to let this connection watch the table.";
            return false;
        }

        refusal = request.Take("XMage declined the watch without saying why.");
        return false;
    }

    /// <summary>Starts watching a game without a seat.</summary>
    public bool WatchGame(Guid gameId)
        => RemotingChannel.ReadBoolean(Call("gameWatchStart",
            XmageCalls.UuidArgument(gameId), XmageCalls.StringArgument(_session.SessionId)), "gameWatchStart");

    /// <summary>Leaves the match of a game - XMage's only "leave a game" call, since there is no <c>gameLeave</c>.</summary>
    public void QuitGame(Guid gameId) => _session.Connection.MatchQuit(gameId);

    /// <summary>Stops watching a game.</summary>
    public void StopWatching(Guid gameId) => _session.Connection.GameWatchStop(gameId);

    /// <summary>The chat session of a game, which is what a game's chat lines are addressed to.</summary>
    public Guid GameChat(Guid gameId) => _session.Connection.ChatFindByGame(gameId);

    /// <summary>Sends one answer, action or prompt reply on the game side.</summary>
    public JavaValue Game(XmageGameCall call) => Call(call.Method, call.Arguments.ToArray());

    /// <summary>
    /// Game pushes that arrived before a room was listening: the ones between <c>START_GAME</c> and the
    /// moment the session could attach its room. Kept rather than dropped, because the first of them is
    /// <c>GAME_INIT</c> - the board the player is waiting to see.
    /// </summary>
    private readonly List<XmageGameEvent> _earlyGameEvents = new();

    /// <summary>How many early pushes the buffer holds, so a session that never attaches a room cannot grow it without bound.</summary>
    private const int EarlyGameEventCap = 64;

    /// <summary>How long a wait for a push sleeps per turn, the same poll the notice window uses.</summary>
    private static readonly TimeSpan AwaitPoll = TimeSpan.FromMilliseconds(50);

    /// <summary>A match this session was just put into, as the <c>START_GAME</c>/<c>WATCHGAME</c> push named it.</summary>
    private readonly ConcurrentQueue<(Guid Game, Guid? Player, Guid Table)> _started = new();

    /// <summary>
    /// The reason the upstream is gone, or null while it is alive.
    /// </summary>
    /// <remarks>
    /// <see cref="BisocketConnection.Fault"/> is set by the control reader, a callback reader or the lease
    /// pinger - threads that cannot throw at the bridge's caller - and
    /// <see cref="BisocketConnection.IsClosed"/> is the only sign a server that simply hung up leaves.
    /// Checking both around every call is what turns a dead upstream into a message a player reads instead
    /// of a lobby that quietly stops moving.
    /// </remarks>
    public string? LostReason
    {
        get
        {
            var connection = _session.Connection;
            if (connection.Fault is { } fault) return fault.Message;
            if (connection.IsClosed || _session.IsClosed) return "the XMage server closed the connection";
            return null;
        }
    }

    /// <summary>Throws when the upstream is gone, so the client's session ends instead of serving a dead lobby.</summary>
    private void ThrowIfLost()
    {
        if (RestoringRefusal() is { } restoring) throw restoring;
        if (LostReason is not { } reason) return;
        throw LostInCall(reason) ?? new XmageDisconnectedException($"the XMage server connection ended: {reason}");
    }

    /// <summary>A boxed <c>java.lang.Integer</c> for a primitive <c>int</c> parameter.</summary>
    private static JavaObject Boxed(int value)
        => JavaObject.WithDefaults(XmageClasses.Integer).SetField("value", JavaValue.Int(value));

    /// <summary>
    /// Opens a notice window for one request: anything XMage pushes between here and the end of the
    /// request belongs to it, and anything left over when it ends is handed to the client as server prose.
    /// </summary>
    /// <remarks>
    /// The alternative - a queue every reader drains whenever it likes - attributes a refusal to whichever
    /// call happened to ask next, which is how a bridge tells a player their deck was rejected when it was
    /// their seat that was not taken.
    /// </remarks>
    private NoticeWindow OpenNoticeWindow()
    {
        while (_notices.TryTake(out var stale)) UnclaimedNotice?.Invoke(stale);
        Interlocked.Exchange(ref _inFlight, 1);
        return new NoticeWindow(this);
    }

    private sealed class NoticeWindow : IDisposable
    {
        private readonly XmageGateway _owner;
        private int _closed;

        internal NoticeWindow(XmageGateway owner) => _owner = owner;

        /// <summary>The reason for a refusal: the notice XMage sent, or the caller's own sentence.</summary>
        /// <remarks>
        /// The pump and this wait are two readers on one callback queue, and the pump usually wins - it is
        /// the one that files the notice where this loop can see it. So a poll that finds nothing in the
        /// queue is not "there is no reason"; only the deadline is. Returning on the first empty poll is how
        /// a bridge ends up quoting its own fallback while the server's sentence sat one row down the queue.
        /// </remarks>
        internal string Take(string fallback)
        {
            var deadline = DateTime.UtcNow + _owner._config.RefusalNoticeWindow;
            while (true)
            {
                if (_owner._notices.TryTake(out var notice)) return $"{notice.Title}: {notice.Message}";
                var left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero) return fallback;
                if (_owner._session.TryDequeueCallback(
                        left < PollWindow ? left : PollWindow, out var callback))
                {
                    _owner.Route(callback);
                }
            }
        }

        private static readonly TimeSpan PollWindow = TimeSpan.FromMilliseconds(50);

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            Interlocked.Exchange(ref _owner._inFlight, 0);
            while (_owner._notices.TryTake(out var left)) _owner.UnclaimedNotice?.Invoke(left);
        }
    }

    /// <summary>
    /// Waits for the <c>JOINED_TABLE</c> push that confirms a seat: payload
    /// <c>mage.view.TableClientMessage</c>, whose <c>currentTableId</c> is also the push's
    /// <c>objectId</c> (<c>xmage-rust/src/wire.rs:624-637</c>).
    /// </summary>
    private bool AwaitJoinedTable(Guid tableId, TimeSpan window)
    {
        // The pump may well take the push first, and it records it here rather than dropping it, because
        // two readers on one queue means the seat confirmation belongs to whoever got it.
        if (_joinedTables.ContainsKey(tableId)) return true;
        var deadline = DateTime.UtcNow + window;
        while (DateTime.UtcNow < deadline)
        {
            if (_joinedTables.TryRemove(tableId, out _)) return true;
            var left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero) break;
            // In short turns: when the pump takes the push, nothing wakes a wait for the next one, and the seat was
            // confirmed long ago while the player looked at a button for the whole window.
            if (!_session.TryDequeueCallback(left < AwaitPoll ? left : AwaitPoll, out var callback)) continue;
            if (callback.Method == "JOINED_TABLE" && callback.ObjectId == tableId)
            {
                // Taken here the push never reaches Route, so what it says about the room is passed on here: without it
                // the room was read again only when the pump happened to be the faster reader.
                TablesChanged?.Invoke();
                return true;
            }

            Route(callback);
        }

        return _joinedTables.TryRemove(tableId, out _);
    }

    /// <summary>Reads a <c>SHOW_USERMESSAGE</c> (a two-element list: title, text) or a <c>SERVER_MESSAGE</c> (an object with a <c>message</c> field).</summary>
    /// <remarks>
    /// Same shape <c>XmageSession.Refusal</c> reads, and the same two methods: the capture's one lobby
    /// push was a <c>CHATMESSAGE</c>, and the reference client's notice handling
    /// (<c>xmage-rust/src/wire.rs:639-663</c>) is the source for these two.
    /// </remarks>
    private static BridgeNotice? ReadNotice(XmageCallback callback)
    {
        if (callback.Payload is not JavaObject payload) return null;
        if (JavaObject.IsList(payload.Class))
        {
            var items = payload.ListItems().ToList();
            return items.Count >= 2
                ? new BridgeNotice(items[0].AsText(), items[1].AsText())
                : new BridgeNotice("XMage", string.Join(" ", items.Select(item => item.AsText())));
        }

        return payload.TryField("message", out var message) && message is JavaString text
            ? new BridgeNotice("Server message", text.Value)
            : null;
    }

    /// <summary>
    /// The room that is receiving game pushes right now, or null while no game of this session is attached.
    /// A field and a method rather than an event, because attaching has to take the buffered pushes with it:
    /// the <c>GAME_INIT</c> that carries the board can arrive in the moment between <c>gameJoin</c> and the
    /// room's creation, and a push that finds no listener is otherwise a board nobody will ever show.
    /// </summary>
    private Action<XmageGameEvent>? _gameSink;

    /// <summary>
    /// Points the game pushes at a room (null to detach) and hands back whatever arrived while nobody was
    /// listening, oldest first.
    /// </summary>
    public IReadOnlyList<XmageGameEvent> AttachGameSink(Action<XmageGameEvent>? sink)
    {
        lock (_earlyGameEvents)
        {
            _gameSink = sink;
            if (sink is null || _earlyGameEvents.Count == 0) return Array.Empty<XmageGameEvent>();
            var buffered = _earlyGameEvents.ToArray();
            _earlyGameEvents.Clear();
            return buffered;
        }
    }

    /// <summary>The pushes that mean the room's tables are not what the client was last told.</summary>
    /// <remarks>
    /// The names are XMage's <c>ClientCallbackMethod</c> constants as the reference routes them
    /// (<c>xmage-rust/src/wire.rs:400-410</c>). A name this bridge has not heard of is ignored here and
    /// stays visible in M3, which owns the game pushes; silently treating one as a table change would be
    /// inventing a meaning.
    /// </remarks>
    private static readonly HashSet<string> TablePushes = new(StringComparer.Ordinal)
    {
        "JOINED_TABLE", "LEFT_TABLE", "TABLE_INFO", "TABLE_REMOVE", "TABLE_SELECT",
        "PLAYER_JOINED", "PLAYER_LEFT", "GAME_START", "GAME_END",
    };

    /// <summary>
    /// Routes one push. Game pushes go to <see cref="GameEvent"/>; a push about a game this bridge cannot
    /// read is reported, never swallowed, because a table that stops moving and looks healthy is the
    /// failure this stage is judged on.
    /// </summary>
    private void Route(XmageCallback callback)
    {
        if (callback.Method == "JOINED_TABLE" && callback.ObjectId is { } joined) _joinedTables[joined] = 0;
        BridgeTrace.Note($"push {callback.MessageId} {callback.Method}");
        if (RouteLimited(callback)) return;
        switch (callback.Method)
        {
            case "CHATMESSAGE" when callback.Payload is not null && callback.ObjectId is { } chatId:
                ChatReceived?.Invoke(chatId, XmageLobby.ReadChatMessage(callback.Payload));
                return;
            case "USER_REQUEST_DIALOG" when callback.Payload is not null:
                try
                {
                    UserRequestReceived?.Invoke(XmageUserRequest.Read(callback.Payload));
                }
                catch (XmageProtocolException error)
                {
                    UnclaimedNotice?.Invoke(new BridgeNotice("XMage permission",
                        $"a permission dialog could not be read: {error.Message}"));
                }

                return;
            case "SHOW_USERMESSAGE":
            case "SERVER_MESSAGE":
                var notice = ReadNotice(callback);
                if (notice is null) return;
                // In a notice window the notice belongs to the request that is waiting. Outside one it is
                // server prose the player should still see.
                if (Volatile.Read(ref _inFlight) == 1) _notices.Add(notice.Value);
                else UnclaimedNotice?.Invoke(notice.Value);
                return;
            case "START_GAME" or "WATCHGAME":
                if (TryReadStarted(callback, out var game, out var player, out var table))
                {
                    var seat = callback.Method == "START_GAME" ? player : (Guid?)null;
                    // Recorded for whoever asked for the match, because the pump and the request are two
                    // readers on one queue: whoever gets the push first has to be able to hand it over.
                    _started.Enqueue((game, seat, table));
                    // A guest has no request waiting: the host started the match. The event is how that
                    // session learns to join the game its seat is already part of.
                    GameStarted?.Invoke(game, seat, table);
                }

                TablesChanged?.Invoke();
                return;
            default:
                if (GamePushes.Contains(callback.Method) && callback.Payload is not null)
                {
                    XmageGameEvent? read = null;
                    try
                    {
                        // A board that cannot be read costs the table its picture for one step; the question that came
                        // with it is still put to the player, because XMage waits for its answer and never repeats it.
                        read = XmageGame.Read(callback, fault =>
                        {
                            BridgeTrace.Note($"no board in {callback.Method}: {fault}");
                            UnclaimedNotice?.Invoke(new BridgeNotice("XMage game",
                                $"a {callback.Method} push could not be read: {fault.Message}"));
                        });
                    }
                    catch (XmageProtocolException error)
                    {
                        // A game push whose payload this reader has no shape for. The pump stays alive - a
                        // server that changed a class is not a lost connection - and the player hears about
                        // it rather than watching a board that stopped updating.
                        BridgeTrace.Note($"unread {callback.Method}: {error}");
                        UnclaimedNotice?.Invoke(new BridgeNotice("XMage game",
                            $"a {callback.Method} push could not be read: {error.Message}"));
                        return;
                    }

                    if (read is null) return;
                    // The decision "somebody is listening" and the decision "buffer it" are taken under one
                    // lock, because the room is attached on the session's request thread while this is the
                    // pump: reading the sink first and locking afterwards loses the GAME_INIT that lands in
                    // between, and that push is the board the player is waiting for.
                    Action<XmageGameEvent>? sink;
                    lock (_earlyGameEvents)
                    {
                        sink = _gameSink;
                        if (sink is null)
                        {
                            _earlyGameEvents.Add(read);
                            if (_earlyGameEvents.Count > EarlyGameEventCap) _earlyGameEvents.RemoveAt(0);
                        }
                    }

                    if (sink is null) return;

                    try
                    {
                        sink(read);
                    }
                    catch (Exception error)
                    {
                        // The pump is the only reader of XMage's pushes. One translation bug must not end it
                        // silently, because a dead pump is a table that stops moving while the bridge looks
                        // healthy - the exact failure this stage is judged on. The player gets the sentence,
                        // and the connection stays up for everything else XMage sends.
                        BridgeTrace.Note($"unshown {callback.Method}: {error}");
                        UnclaimedNotice?.Invoke(new BridgeNotice("XMage game",
                            $"the bridge could not show a {callback.Method} push: {error.GetType().Name}: {error.Message}"));
                    }

                    return;
                }

                if (TablePushes.Contains(callback.Method)) TablesChanged?.Invoke();
                else if (UnsupportedPushes.Contains(callback.Method)) UnsupportedPush?.Invoke(callback.Method);
                return;
        }
    }

    /// <summary>
    /// XMage waits for this seat's deck between two games of a match at that table (<c>User.ccSideboard</c>).
    /// </summary>
    public event Action<Guid>? SideboardingStarted;

    /// <summary>
    /// A push about something this bridge does not model at all - another player's deck or sideboard, watching a
    /// tournament, a replay. Raised so the player hears the refusal
    /// instead of waiting for a screen that will never arrive: the bridge has no state to answer these from,
    /// and inventing one is what the plan forbids.
    /// </summary>
    public event Action<string>? UnsupportedPush;

    /// <summary>The method names in that refusal set, from <c>mage.interfaces.callback.ClientCallbackMethod.java:12-80</c>.</summary>
    /// <remarks>
    /// <c>USER_REQUEST_DIALOG</c> is not here: it is XMage's "allow this player to roll back turns / see
    /// my hand" dialog and has its own reader and event, because a table that waits for an answer nobody
    /// was asked for is the failure this set exists to prevent.
    /// </remarks>
    private static readonly HashSet<string> UnsupportedPushes = new(StringComparer.Ordinal)
    {
        "VIEW_LIMITED_DECK", "VIEW_SIDEBOARD", "SHOW_TOURNAMENT",
        "REPLAY_GAME", "REPLAY_INIT", "REPLAY_UPDATE", "REPLAY_DONE",
    };

    /// <summary>
    /// The pushes that carry a game: the plain views, the dialogs, the error and the two end messages
    /// (<c>src/TCGEngine.XMage/XmageGame.cs:30-51</c>, the same set
    /// <c>ClientCallbackMethod.java</c> classifies as game traffic).
    /// </summary>
    /// <remarks>
    /// <c>GAME_REDRAW_GUI</c> is deliberately absent: it asks the client to redraw and carries neither a
    /// view nor a dialog, so handing it to the reader would be reporting a protocol error for a push that is
    /// simply not addressed to a state.
    /// </remarks>
    private static readonly HashSet<string> GamePushes = new(
        XmageGame.PromptMethods.Keys.Concat(XmageGame.ViewMethods)
            .Concat(new[] { "GAME_OVER", XmageGame.EndGameInfoMethod, "GAME_ERROR" }),
        StringComparer.Ordinal);

    /// <summary>Reads a <c>START_GAME</c>/<c>WATCHGAME</c> payload: the game, this side's seat, the table.</summary>
    private static bool TryReadStarted(XmageCallback callback, out Guid gameId, out Guid playerId, out Guid tableId)
    {
        gameId = Guid.Empty;
        playerId = Guid.Empty;
        tableId = Guid.Empty;
        if (callback.Payload is not JavaObject payload || callback.ObjectId is not { } id) return false;
        // START_GAME's TableClientMessage carries gameId; WATCHGAME's does not (User.ccWatchGame
        // builds it with withTable only and puts the game id in the callback's objectId). The field is
        // checked when present, and the callback id is the game either way.
        if (payload.TryField("gameId", out var declared) && !declared.IsNull
            && (declared is not JavaObject uuid || !uuid.TryGetGuid(out var parsed) || parsed != id))
            return false;
        gameId = id;
        if (payload.TryField("playerId", out var mine) && mine is JavaObject mineId) mineId.TryGetGuid(out playerId);
        if (payload.TryField("currentTableId", out var table) && table is JavaObject tableIdValue)
            tableIdValue.TryGetGuid(out tableId);
        return true;
    }

    /// <summary>Drains callbacks, keeps the game-side session alive, and reports the moment either stops working.</summary>
    private void PumpLoop()
    {
        var nextKeepAlive = DateTime.UtcNow + _config.KeepAliveInterval;
        var line = _session;
        while (!_shutdown.IsCancellationRequested && ReferenceEquals(line, _session))
        {
            try
            {
                // A line that died with nobody calling is found here, not only at the next keep-alive.
                if (LostReason is { } gone)
                {
                    if (Unreadable(line) is { } words)
                    {
                        if (UnreadableAgain()) RaiseLost(words);
                        else LineLost(words);
                        return;
                    }

                    LineLost(gone);
                    return;
                }

                if (line.TryDequeueCallback(TimeSpan.FromMilliseconds(250), out var callback))
                {
                    Route(callback);
                    continue;
                }

                if (DateTime.UtcNow < nextKeepAlive) continue;
                nextKeepAlive = DateTime.UtcNow + _config.KeepAliveInterval;
                if (!line.Ping())
                {
                    LineLost("XMage answered ping with false, so it has forgotten this session.");
                    return;
                }
            }
            catch (Exception error) when (error is XmageException or InvalidOperationException or ObjectDisposedException)
            {
                // InvalidOperationException is what an Add on a completed collection says and
                // ObjectDisposedException is what the session says while it is going away; both mean the
                // pump is finished, not that the player did something wrong.
                if (_shutdown.IsCancellationRequested || !ReferenceEquals(line, _session)) return;
                LineLost(error.Message);
                return;
            }
        }
    }

    /// <summary>Stops the pump and leaves the XMage session (which unregisters the listener and says goodbye).</summary>
    public void Dispose()
    {
        _shutdown.Cancel();
        _session.Dispose();
    }
}

/// <summary>
/// What XMage said in a notice: a title and a message, as <c>SHOW_USERMESSAGE</c> carries them. The title
/// is kept because XMage's own clients show it, and "Table management: table is full" reads differently
/// from bare "table is full".
/// </summary>
public readonly record struct BridgeNotice(string Title, string Message);
