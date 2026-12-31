// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using TCGEngine.Server;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;

namespace TCGEngine.Tests;

/// <summary>
/// A stand-in for a real XMage server, close enough that the bridge cannot tell the difference for the
/// calls the lobby half makes.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it answers with, and where those bytes come from.</b> The handshake and the lobby calls are
/// answered with <em>the real server's own bytes</em>: the twelve replies of
/// <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_1_p17171.bin</c> are cut apart with the
/// production reader and handed back message for message, framing included. So the lease answer, the
/// protocol version, the <c>ServerState</c> lists and the 22 tables with their seats are not this test's
/// idea of what XMage sends - they are what beta.xmage.today sent on 2026-12-11, and a mapping that
/// misreads them fails here rather than in front of a player.
/// </para>
/// <para>
/// <b>What it has to invent, and why that is legitimate.</b> Two things. The secondary port, which must be
/// the port this listener really opened and not the capture's 17179. And the calls this stage added
/// (<c>roomJoinTable</c>, <c>deckSubmit</c>, <c>roomCreateTable</c>, the chat lookups), which the capture
/// cannot contain: that visit sat in the lobby and left (<c>tests/fixtures/xmage/README.md</c>, "Limits").
/// Those are built from the class contract in <c>XmageClasses</c> and the shapes <c>XmageCallbacks</c>
/// reads, and a refusal is given the way XMage gives one - a <c>false</c> answer plus a
/// <c>SHOW_USERMESSAGE</c> notice (<c>scratch/xmage-bridge/xmage-rust/src/client.rs:1129-1181</c>).
/// </para>
/// <para>
/// <b>One Java stream per message.</b> Every message is preceded by <c>77 01 16</c> and a stream reset, so
/// a handle never crosses a message boundary and a captured message can be replayed on its own. That is
/// what makes the byte replay possible at all.
/// </para>
/// </remarks>
internal sealed partial class FakeXmageServer : IDisposable
{
    /// <summary>The calls the captured client stream made, in the order it made them - and so the reply index each one answers to.</summary>
    /// <remarks>
    /// The same list <c>XmageJavaStreamTests.ClientCaptureCarriesTheCallSequenceOfOneLobbyVisit</c> pins,
    /// read from the other side. <see cref="Start"/> asserts it, so a fixture that ever changes makes this
    /// server fail loudly instead of answering <c>connectUser</c> with a <c>getServerState</c>.
    /// </remarks>
    private static readonly string[] CapturedCalls =
    {
        "$PING$", "$PING$", "getSecondaryInvokerLocator", "addListener", "(none)", "connectUser",
        "getServerState", "connectSetUserData", "serverGetMainRoomId", "roomGetAllTables",
        "removeListener", "$DISCONNECT$",
    };

    private const string ServerCapture = "wire_server_005718_1_p17171.bin";
    private const string ClientCapture = "wire_client_005718_1_p17171.bin";

    /// <summary>The main room of the capture, which the replayed <c>serverGetMainRoomId</c> hands out.</summary>
    internal static readonly Guid MainRoom = new("6a23ef5f-26c0-4049-a237-5d49d9a18bfd");

    /// <summary>The game a started match names, so a test can assert the bridge joined this one.</summary>
    internal static readonly Guid Game = XmageGameFixture.GameId;

    /// <summary>This side's seat, as the <c>START_GAME</c> push names it.</summary>
    internal static readonly Guid Seat = XmageGameFixture.MyId;

    /// <summary>The chat session a game's lines are addressed to.</summary>
    internal static readonly Guid GameChat = new("cccccccc-cccc-cccc-cccc-cccccccccccc");

    /// <summary>The answers the bridge sent, typed the way the server would read them.</summary>
    private readonly ConcurrentQueue<string> _answers = new();

    /// <summary>The games this fake was asked to start, in order.</summary>
    private readonly ConcurrentQueue<Guid> _started = new();

    private readonly TcpListener _invoker;
    private readonly TcpListener _secondary;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly BlockingCollection<byte[]> _pushes = new();
    private readonly ConcurrentQueue<string> _methods = new();
    private readonly ConcurrentQueue<string> _sentChat = new();
    private readonly ConcurrentQueue<Guid> _sentChatTo = new();
    private readonly ConcurrentDictionary<Guid, bool> _joinedChats = new();
    private readonly ConcurrentDictionary<string, JavaObject> _lastCall = new(StringComparer.Ordinal);
    private readonly object _send = new();
    private readonly byte[][] _reply;
    private readonly List<XmageTable> _tables;
    private readonly ConcurrentQueue<string> _pushed = new();
    private readonly ConcurrentQueue<string> _diagnostics = new();
    private readonly XmageServerState _state;
    private readonly JavaObject? _serverStateAnswer;
    private NetworkStream? _control;

    /// <summary>
    /// Every control socket the clients have opened, held for the life of the fake.
    /// </summary>
    /// <remarks>
    /// Held in a field on purpose - and held for EVERY client, not just the newest: a TcpClient that becomes
    /// unreachable is finalised, and a finaliser closing a control socket takes every later command with it.
    /// With one field per server, a second client signing in dropped the first client's control socket and that
    /// bridge's session died with it.
    /// </remarks>
    private readonly List<TcpClient> _controlClients = new();
    /// <summary>
    /// Every callback socket the clients have opened, and one dispatcher that writes each push to all of them.
    /// </summary>
    /// <remarks>
    /// A live server has one session per callback socket and sends each client only its own messages. This fake
    /// cannot tell its clients apart - every guest it accepts is the same captured session - so it does the next
    /// honest thing: it fans a push out to every socket and leaves each bridge to ignore what is not its own
    /// table or game. Keeping only the newest socket, as an earlier version did, let a second client silently
    /// steal the first one's pushes, which no server does; and asking only when NO socket was open left a second
    /// client with no socket at all, so its own seat was never confirmed to it.
    /// </remarks>
    private readonly List<RemotingChannel> _callbacks = new();

    /// <summary>How many sessions have signed in, which is how many callback sockets the room should hold.</summary>
    private int _sessions;
    private XmageTable? _created;

    // ---- what a test can make it do -------------------------------------

    /// <summary>How this fake server should answer the calls a test cares about. Everything defaults to "yes, like a healthy server".</summary>
    internal sealed partial record FakeOptions
    {
        /// <summary>Answer <c>connectUser</c> with false, which is how XMage says a name is taken.</summary>
        internal bool DeclineSignIn { get; init; }

        /// <summary>Refuse a seat and send this as the notice XMage sends with the refusal ("Table is full").</summary>
        internal string? JoinTableNotice { get; init; }

        /// <summary>Refuse <c>deckSubmit</c> with this notice - XMage's way of naming cards it does not know.</summary>
        internal string? DeckSubmitNotice { get; init; }

        /// <summary>Throw on <c>roomCreateTable</c>, the way a server refuses a mode it does not offer.</summary>
        internal string? CreateTableFailure { get; init; }

        /// <summary>Answer the chat lookups with null, which is what a server without such a chat does.</summary>
        internal bool NoChat { get; init; }

        /// <summary>Send the <c>JOINED_TABLE</c> push that confirms a seat. Off only where a test asks what happens when it never comes.</summary>
        internal bool ConfirmJoin { get; init; } = true;

        /// <summary>How long after the answer the seat's confirmation follows: a server sends it on another socket, from another thread.</summary>
        internal TimeSpan ConfirmJoinAfter { get; init; }

        /// <summary>Refuse <c>matchStart</c> with this notice, the way a server does for a guest that may not start.</summary>
        internal string? MatchStartRefusal { get; init; }

        /// <summary>Push <c>START_GAME</c> when <c>matchStart</c> is asked, and <c>GAME_INIT</c> when <c>gameJoin</c> is.</summary>
        internal bool StartGame { get; init; }

        /// <summary>Answer <c>chatFindByGame</c> with null, which is what a server does for a game with no chat.</summary>
        internal bool NoGameChat { get; init; }

        /// <summary>
        /// Leave the created table out of <c>roomGetAllTables</c> while <c>roomGetTableById</c> still
        /// answers it. The live gate saw a full table do exactly that; this option pins the bridge's
        /// by-id confirmation so a room is not closed over a list omission.
        /// </summary>
        internal bool OmitCreatedTableFromList { get; init; }

        /// <summary>
        /// Answer <c>getServerState</c> with the captured state plus <c>COMPUTER_MAD</c> in its player types, the
        /// way a server with XMage's game AI installed answers. The captured reply is decoded, the one array is
        /// extended, and the object is written back with the library's own Java writer - every other field is
        /// still beta's.
        /// </summary>
        internal bool OfferComputerMad { get; init; }

        /// <summary>The protocol version <c>getServerState</c> reports; null keeps the captured 1.4.63-V2.</summary>
        internal string? Version { get; init; }

        /// <summary>Drop the connection instead of answering <c>connectSetUserData</c>: what a server does with a class whose number it does not know.</summary>
        internal bool DropOnUserData { get; init; }

        /// <summary>Refuse a computer player's <c>roomJoinTable</c> with this notice (false + <c>SHOW_USERMESSAGE</c>), the way XMage refuses a deck the format does not allow from a session that is not the table's owner.</summary>
        internal string? ComputerJoinNotice { get; init; }

        /// <summary>Answer <c>connectUser</c> with false for these names only, the way XMage refuses a name that is taken.</summary>
        internal IReadOnlyList<string> TakenNames { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Refuse a person's <c>roomJoinTable</c> from the users this names, with the notice it returns (false +
        /// <c>SHOW_USERMESSAGE</c>, the table kept) - the way XMage refuses a deck from a session that is not the
        /// table's owner. Null for a user it lets sit.
        /// </summary>
        internal Func<string, string?>? HumanJoinRefusal { get; init; }
    }

    /// <summary>One <c>roomJoinTable</c> the fake received: which signed-in user sent it, and what it asked for.</summary>
    internal sealed record JoinCall(string Caller, string Name, string PlayerType, long Skill, string DeckName, int Cards, bool Seated);

    private readonly ConcurrentQueue<JoinCall> _joins = new();

    /// <summary>Every <c>roomJoinTable</c>, in order, with the user whose connection sent it.</summary>
    internal IReadOnlyList<JoinCall> Joins => _joins.ToArray();

    /// <summary>Every game answer as <c>user:method:value</c>, so a test can tell whose connection answered.</summary>
    internal IReadOnlyList<string> AnswersByUser => _answersByUser.ToArray();

    private readonly ConcurrentQueue<string> _answersByUser = new();

    /// <summary>Every <c>roomLeaveTableOrTournament</c> as <c>user:table</c>.</summary>
    internal IReadOnlyList<string> Leaves => _leaves.ToArray();

    private readonly ConcurrentQueue<string> _leaves = new();

    /// <summary>Every call as <c>user:method</c>, the user being the name the connection signed in with.</summary>
    internal IReadOnlyList<string> CallsByUser => _callsByUser.ToArray();

    private readonly ConcurrentQueue<string> _callsByUser = new();

    /// <summary>Accept a <c>matchStart</c> without naming its game, the way a server does that then fails to start it.</summary>
    internal bool MuteStarts { get; set; }

    /// <summary>The table this fake created, as it stands now.</summary>
    internal XmageTable? Created => _created;

    private readonly FakeOptions _options;

    private FakeXmageServer(byte[][] reply, FakeOptions options)
    {
        _reply = reply;
        _options = options;
        _invoker = new TcpListener(IPAddress.Loopback, 0);
        _secondary = new TcpListener(IPAddress.Loopback, 0);
        _invoker.Start();
        _secondary.Start();
        InvokerPort = ((IPEndPoint)_invoker.LocalEndpoint).Port;
        SecondaryPort = ((IPEndPoint)_secondary.LocalEndpoint).Port;

        // The tables the bridge will be shown, read out of the replayed bytes so a test can name a table
        // that is really in them instead of one it made up.
        var objects = XmageCapture.ObjectsOf(ServerCapture);
        _tables = XmageLobby.ReadTables(objects[9].AsObject().Field("result")).ToList();
        _state = XmageLobby.ReadServerState(objects[6].AsObject().Field("result"));
        if (options.OfferComputerMad || options.Version is not null)
        {
            // The replayed object, not a hand-built one: decoded from the capture, one array extended with the
            // constant a server with the AI plugin lists, and re-encoded by JavaStreamWriter.
            // Copies, not the cached objects: XmageCapture shares its parse between tests, and SetField
            // changes an object in place.
            var captured = objects[6].AsObject();
            var response = new JavaObject(captured.Class, captured.Fields, captured.Custom);
            var original = captured.Field("result").AsObject();
            var state = new JavaObject(original.Class, original.Fields, original.Custom);
            response.SetField("result", state);
            if (options.OfferComputerMad)
            {
                var types = (JavaObjectArray)state.Field("playerTypes");
                var constant = (JavaEnum)types.Items[0];
                state.SetField("playerTypes", new JavaObjectArray(types.Class,
                    types.Items.Append(new JavaEnum(constant.Class, "COMPUTER_MAD")).ToList()));
            }

            if (options.Version is { } version) state.SetField("version", XmageCalls.MageVersion(XmageWireVersion.Parse(version)));
            _serverStateAnswer = response;
            _state = XmageLobby.ReadServerState(state);
        }

        new Thread(PushLoop) { IsBackground = true, Name = "fake-xmage-pushes" }.Start();
        new Thread(InvokerLoop) { IsBackground = true, Name = "fake-xmage-invoker" }.Start();
        new Thread(SecondaryLoop) { IsBackground = true, Name = "fake-xmage-secondary" }.Start();
    }

    /// <summary>The port a client dials.</summary>
    internal int InvokerPort { get; }

    /// <summary>The control-channel and callback-socket port, named to the client in the reply rather than derived.</summary>
    internal int SecondaryPort { get; }

    /// <summary>The tables the replayed list carries, in the capture's order.</summary>
    internal IReadOnlyList<XmageTable> Tables => _tables;

    /// <summary>The game modes the replayed <c>getServerState</c> offers, so a test can assert the bridge chose one of them.</summary>
    internal IReadOnlyList<string> GameModes => _state.GameModes.Select(mode => mode.Name).ToList();

    /// <summary>The deck formats the replayed <c>getServerState</c> offers.</summary>
    internal IReadOnlyList<string> DeckTypes => _state.DeckTypes;

    /// <summary>The callback methods this server pushed, in order.</summary>
    internal IReadOnlyList<string> PushedMethods => _pushed.ToArray();

    /// <summary>What this server did and what it caught, for a failing test to read.</summary>
    internal IReadOnlyList<string> Diagnostics => _diagnostics.ToArray();

    /// <summary>Every method the bridge called, in order.</summary>
    internal IReadOnlyList<string> Called => _methods.ToArray();

    /// <summary>What the bridge said in chat, in order.</summary>
    internal IReadOnlyList<string> SentChat => _sentChat.ToArray();

    /// <summary>The chat session each of <see cref="SentChat"/> was said in.</summary>
    internal IReadOnlyList<Guid> SentChatTo => _sentChatTo.ToArray();

    /// <summary>The chat sessions somebody is subscribed to right now.</summary>
    internal IReadOnlyCollection<Guid> JoinedChats => _joinedChats.Keys.ToArray();

    /// <summary>
    /// What the bridge answered with, one row per call, as <c>method:value</c>. The value is what the fake
    /// actually read out of the Java stream - a UUID, a boolean, an integer, a string or an enum constant -
    /// so a test asserts the typed call the server would have received, not what the bridge meant.
    /// </summary>
    internal IReadOnlyList<string> PlayerAnswers => _answers.ToArray();

    /// <summary>The tables a <c>matchStart</c> arrived for.</summary>
    internal IReadOnlyList<Guid> StartedMatches => _started.ToArray();

    /// <summary>The chat session id this server hands out for the main room.</summary>
    internal Guid RoomChatId { get; } = Guid.NewGuid();

    /// <summary>...and for a table.</summary>
    internal Guid TableChatId { get; } = Guid.NewGuid();

    /// <summary>The last parsed request for a method, for a test that asserts what was sent.</summary>
    internal JavaObject? LastCall(string method) => _lastCall.TryGetValue(method, out var call) ? call : null;

    /// <summary>The parameters of the last call of a method.</summary>
    internal IReadOnlyList<JavaValue> LastArguments(string method)
        => LastCall(method) is { } call ? call.Field("params").AsItems() : Array.Empty<JavaValue>();

    /// <summary>Starts a fake server whose lobby answers are the capture's bytes.</summary>
    internal static FakeXmageServer Start(FakeOptions? options = null)
    {
        var bytes = XmageCapture.Read(ServerCapture);
        var replies = Messages(bytes);
        var calls = XmageCapture.ObjectsOf(ClientCapture)
            .Select(value => MethodName(value.AsObject()))
            .ToArray();

        Assert.Equal(CapturedCalls, calls);
        Assert.Equal(CapturedCalls.Length, replies.Count);
        return new FakeXmageServer(replies.ToArray(), options ?? new FakeOptions());
    }

    /// <summary>
    /// Cuts a capture file into the bytes of each message, framing included.
    /// </summary>
    /// <remarks>
    /// The production reader finds the boundaries: reading <c>77 01 16 79</c> plus one object and then
    /// taking <c>BytesRead</c> is exactly how <see cref="RemotingChannel"/> reads a live socket, so the
    /// slices are the messages and not a guess at where they end. The file's closing <c>77 02 FE FE</c> is
    /// the remoting's own goodbye rather than an object, and the loop stops there.
    /// </remarks>
    private static IReadOnlyList<byte[]> Messages(byte[] bytes)
    {
        var messages = new List<byte[]>();
        using var stream = new MemoryStream(bytes, writable: false);
        var reader = new JavaStreamReader(stream);
        var start = (int)reader.BytesRead;
        while (true)
        {
            try
            {
                reader.ReadTransportByte();
                reader.ReadObject();
            }
            catch (JavaStreamException)
            {
                return messages;
            }

            var end = (int)reader.BytesRead;
            messages.Add(bytes[start..end]);
            start = end;
        }
    }

    // ---- the invoker socket ---------------------------------------------

    private void InvokerLoop()
    {
        while (!_shutdown.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = _invoker.AcceptTcpClient();
                // Without it an answer of several writes sits in the buffer until the next acknowledgement, and arrives
                // after the push that follows it - the order no server has.
                client.NoDelay = true;
                if (RefusedDial(client)) continue;
            }
            catch (SocketException)
            {
                return;
            }

            // One thread per session, so a second client cannot be made to queue behind the first.
            new Thread(ServeInvoker) { IsBackground = true, Name = "fake-xmage-session" }.Start(client);
        }
    }

    private void ServeInvoker(object? state)
    {
        using var client = (TcpClient)state!;
        // RemotingChannel is the transport the bridge itself uses, in the other chair: it writes the Java
        // stream header, frames each message with 77 01 16 plus a reset, and refuses a truncated object.
        var channel = RemotingChannel.Open(client, "fake-xmage/invoker", RemotingSocketKind.Invoker,
            readTimeout: TimeSpan.FromSeconds(60));
        var user = "?";
        var line = new FakeLine(client);
        try
        {
            while (!_shutdown.IsCancellationRequested)
            {
                if (!channel.TryReadMessage(out var message)) continue;
                var request = message.AsObject();
                var method = MethodName(request);
                if (method == "connectUser") user = Arguments(request)[0].AsText();
                Observe(line, method, request);
                // The connection a server closes right after a call it could not take: the answer never comes.
                if (DropsOn(method)) return;
                _methods.Enqueue(method);
                _callsByUser.Enqueue($"{user}:{method}");
                if (request.Field("arg") is JavaObject invocation) _lastCall[method] = invocation;

                switch (method)
                {
                    case { } when AnswerLimited(method, request, user, channel):
                        break;

                    case "connectUser" when _options.TakenNames.Contains(user, StringComparer.Ordinal):
                        channel.WriteMessage(Answer(Boxed(false)));
                        break;

                    case "connectSetUserData" when _options.DropOnUserData:
                        return;

                    case "getServerState" when _serverStateAnswer is { } offered:
                        channel.WriteMessage(offered);
                        break;

                    case "roomJoinTable" when Arguments(request)[4].AsText() != "HUMAN":
                    {
                        // A computer player: seated in a seat of its own type, never confirmed with
                        // JOINED_TABLE (XMage's ccJoinedTable is for human players only), and refused - by
                        // a session that is not the owner - with a false answer and a notice, the table kept.
                        var arguments = Arguments(request);
                        var botTable = TableArg(request, 2);
                        var refuse = _options.ComputerJoinNotice;
                        var seated = refuse is null && ApplySeat(botTable, arguments);
                        RecordJoin(user, arguments, seated);
                        channel.WriteMessage(Answer(Boxed(seated)));
                        if (!seated) PushNotice(refuse ?? "No available seats.", "Join Table");
                        break;
                    }

                    case "getSecondaryInvokerLocator":
                        // Names THIS listener's port: the plan's rule is that a client must not derive the
                        // secondary port from the first one (execplan/xmage-bridge.md, Surprises).
                        channel.WriteMessage(Answer(JavaObject.WithDefaults(XmageClasses.InvokerLocator)
                            .SetField("port", JavaValue.Int(SecondaryPort))
                            .SetField("host", JavaValue.Text("127.0.0.1"))
                            .SetField("protocol", JavaValue.Text("bisocket"))
                            .SetField("path", JavaValue.Text(string.Empty))
                            .SetField("uri", JavaValue.Text($"bisocket://127.0.0.1:{SecondaryPort}/?"))));
                        break;

                    case "connectUser" when _options.DeclineSignIn:
                        channel.WriteMessage(Answer(Boxed(false)));
                        break;

                    case "roomJoinTable" when _options.HumanJoinRefusal?.Invoke(user) is { } personNotice:
                        RecordJoin(user, Arguments(request), false);
                        channel.WriteMessage(Answer(Boxed(false)));
                        PushNotice(personNotice, "Join Table");
                        break;

                    case "roomLeaveTableOrTournament":
                    {
                        // A person leaving releases its own seat, and only that one (TableController.leaveTable).
                        var leftTable = TableArg(request, 2);
                        _leaves.Enqueue($"{user}:{leftTable:N}");
                        if (_created is { } current && current.Id == leftTable)
                        {
                            var seats = current.Seats.Select(seat => seat.PlayerName == user
                                ? seat with { PlayerName = string.Empty } : seat).ToList();
                            var taken = seats.Count(seat => seat.IsTaken);
                            _created = current with
                            {
                                Seats = seats,
                                SeatsInfo = $"{taken}/{seats.Count}",
                                StateText = $"Waiting for players ({taken}/{seats.Count})",
                            };
                        }

                        channel.WriteMessage(Answer(Boxed(true)));
                        break;
                    }

                    case "roomJoinTable" when _options.JoinTableNotice is { } joinNotice:
                        channel.WriteMessage(Answer(Boxed(false)));
                        PushNotice(joinNotice);
                        break;

                    case "deckSubmit" when _options.DeckSubmitNotice is { } deckNotice:
                        channel.WriteMessage(Answer(Boxed(false)));
                        PushNotice(deckNotice);
                        break;

                    case "roomCreateTable" when _options.CreateTableFailure is { } failure:
                        channel.WriteMessage(Throw(failure));
                        break;

                    case "roomJoinTable":
                        var seatedAt = TableArg(request, 2);
                        RecordJoin(user, Arguments(request), ApplySeat(seatedAt, Arguments(request)));
                        channel.WriteMessage(Answer(Boxed(true)));
                        if (_options.ConfirmJoinAfter > TimeSpan.Zero) Thread.Sleep(_options.ConfirmJoinAfter);
                        if (_options.ConfirmJoin) PushJoinedTable(seatedAt);
                        break;

                    case "roomCreateTable":
                        channel.WriteMessage(Answer(CreateTable(request, user)));
                        break;

                    case "roomGetTableById":
                        channel.WriteMessage(Answer(TableById(request)));
                        break;

                    case "roomGetUsers":
                        channel.WriteMessage(Answer(RoomUsers()));
                        break;

                    case "chatFindByRoom" or "chatFindByTable" when _options.NoChat:
                        channel.WriteMessage(Answer(JavaValue.Null));
                        break;

                    case "chatFindByRoom":
                        channel.WriteMessage(Answer(XmageCalls.Uuid(RoomChatId)));
                        break;

                    case "chatFindByTable":
                        channel.WriteMessage(Answer(XmageCalls.Uuid(TableChatId)));
                        break;

                    case "chatJoin":
                        _joinedChats[TableArg(request, 0)] = true;
                        channel.WriteMessage(Answer(JavaValue.Null));
                        break;

                    case "chatLeave":
                        _joinedChats.TryRemove(TableArg(request, 0), out _);
                        channel.WriteMessage(Answer(JavaValue.Null));
                        break;

                    case "chatSendMessage":
                        _sentChatTo.Enqueue(TableArg(request, 0));
                        _sentChat.Enqueue(Arguments(request)[2].AsText());
                        channel.WriteMessage(Answer(Boxed(true)));
                        break;

                    case "roomWatchTable":
                        var watched = TableArg(request, 2);
                        channel.WriteMessage(Answer(Boxed(true)));
                        PushWatchGame(watched);
                        break;

                    case "gameWatchStart":
                        // Watching a running game always gets its board: GameController.watch calls
                        // GameSessionWatcher.init, which fires GAME_INIT. The StartGame option governs
                        // matchStart, not the watch handshake.
                        channel.WriteMessage(Answer(Boxed(true)));
                        PushGameInit();
                        break;

                    case "matchStart" when _options.MatchStartRefusal is { } refusal:
                        channel.WriteMessage(Answer(Boxed(false)));
                        PushNotice(refusal);
                        break;

                    case "matchStart":
                        var startedAt = TableArg(request, 2);
                        _started.Enqueue(startedAt);
                        if (_created is { } table && table.Id == startedAt)
                            _created = table with { State = "PLAYING", StateText = "Playing" };
                        channel.WriteMessage(Answer(Boxed(true)));
                        if (_options.StartGame && !MuteStarts) PushStartGame(startedAt);
                        break;

                    case "gameJoin":
                        // Void on the wire: MageServer.java:109 declares `void gameJoin`, so the result slot is
                        // empty and the game pushes are the only acknowledgement there is.
                        channel.WriteMessage(Answer(JavaValue.Null));
                        if (_options.StartGame) PushGameInit();
                        break;

                    case "chatFindByGame" when _options.NoGameChat:
                        channel.WriteMessage(Answer(JavaValue.Null));
                        break;

                    case "chatFindByGame":
                        channel.WriteMessage(Answer(XmageCalls.Uuid(GameChat)));
                        break;

                    case "matchQuit" or "gameWatchStop" or "gameLeave":
                        channel.WriteMessage(Answer(JavaValue.Null));
                        break;

                    case "sendPlayerUUID" or "sendPlayerString" or "sendPlayerBoolean"
                        or "sendPlayerInteger" or "sendPlayerManaType" or "sendPlayerAction":
                        RecordAnswer(method, Arguments(request), user);
                        channel.WriteMessage(Answer(JavaValue.Null));
                        break;

                    case "$PING$":
                        // The captured lease answer, for renewals too: it is the one that carries
                        // clientLeasePeriod, which BeginLease insists on.
                        channel.WriteRaw(_reply[0]);
                        break;

                    // A live server lists the table you created with the rest of the room, so once this fake
                    // has created one the captured bytes cannot answer any more - they hold a room with no
                    // table this session made. The list is then built from the same parsed capture, plus the
                    // created table, so every name and id a test reads is still the server's own.
                    case "roomGetAllTables" when _created is { } created:
                        // A finished table answers by id only (GamesRoomImpl.updateLobby keeps it for the match list).
                        var listed = (_options.OmitCreatedTableFromList ? _tables : _tables.Append(created))
                            .Where(row => row.State != "FINISHED");
                        channel.WriteMessage(Answer(XmageCalls.ArrayList(
                            listed.Select(TableView).ToList())));
                        break;

                    case "connectUser":
                        Interlocked.Increment(ref _sessions);
                        line.SignedIn = true;
                        channel.WriteRaw(_reply[Array.IndexOf(CapturedCalls, method)]);
                        SignedIn(line, user, Arguments(request));
                        break;

                    case "(none)" or "addListener" or "removeListener" or "connectUser"
                        or "connectSetUserData" or "serverGetMainRoomId" or "getServerState"
                        or "roomGetAllTables" or "$DISCONNECT$":
                        channel.WriteRaw(_reply[Array.IndexOf(CapturedCalls, method)]);
                        // A session that left needs no callback socket any more (LineEnded).
                        if (method == "$DISCONNECT$") return;

                        break;

                    default:
                        channel.WriteMessage(Answer(Boxed(true)));
                        break;
                }
            }
        }
        catch (Exception error)
        {
            // One session ending badly says nothing about the next. The tests assert on the calls the
            // server recorded, not on what this thread caught - but a failing test can read this.
            _diagnostics.Enqueue($"invoker session ended: {error.GetType().Name}: {error.Message}");
        }
        finally
        {
            channel.Dispose();
            LineEnded(line);
        }
    }

    /// <summary>
    /// The answer of <c>roomGetUsers</c>, shaped as the live server sends it: one
    /// <c>RoomUsersView</c> in a list, and each player row a <c>UsersView</c>.
    /// </summary>
    private static JavaObject RoomUsers()
    {
        static JavaObject User(string name) => JavaObject.WithDefaults(UsersViewClass)
            .SetField("userName", JavaValue.Text(name))
            .SetField("infoGames", JavaValue.Text("Matches: 1 (T:0 Q:0) (0%)"))
            .SetField("infoPing", JavaValue.Text("42"))
            .SetField("constructedRating", JavaValue.Int(1600))
            .SetField("limitedRating", JavaValue.Int(1500));

        var rows = XmageCalls.ArrayList(new JavaValue[]
        {
            User("TCGBridgeTest"),
            User("OtherPlayer"),
        });
        var room = JavaObject.WithDefaults(RoomUsersViewClass)
            .SetField("numberActiveGames", JavaValue.Int(1))
            .SetField("numberGameThreads", JavaValue.Int(1))
            .SetField("numberMaxGames", JavaValue.Int(20))
            .SetField("usersView", rows);
        return XmageCalls.ArrayList(new JavaValue[] { room });
    }

    private JavaObject CreateTable(JavaObject request, string user)
    {
        // The table before this one stays known by its id, as it does on a server.
        if (_created is { } earlier) _tables.Add(earlier);
        var options = Arguments(request).ElementAtOrDefault(2) as JavaObject
            ?? throw new InvalidOperationException("roomCreateTable arrived without MatchOptions");
        var types = options.Field("playerTypes").AsObject().ListItems().Select(type => type.AsText()).ToList();
        var players = types.Count;
        _created = new XmageTable(
            Guid.NewGuid(), options.StringField("name"), $"0/{players}", "WAITING",
            $"Waiting for players (0/{players})", options.StringField("gameType"),
            options.StringField("deckType"), user,
            types.Select(type => new XmageSeat(null, string.Empty, type, null, null, null, null, null)).ToList(),
            options.BooleanField("rated"), false, options.BooleanField("limited"),
            options.StringField("password").Length > 0, options.BooleanField("spectatorsAllowed"),
            (int?)options.IntegerField("minimumRating"), (int?)options.IntegerField("quitRatio"),
            null, null, null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        return TableView(_created);
    }

    /// <summary>
    /// Moves the created table into a state: <c>SIDEBOARDING</c> between two games of a match, <c>FINISHED</c> after
    /// it (<c>TableController.endGameAndStartNextGame</c>).
    /// </summary>
    internal void SetCreatedState(string state)
        => _created = _created! with { State = state, StateText = state[..1] + state[1..].ToLowerInvariant() };

    private JavaObject TableById(JavaObject request)
    {
        var id = TableArg(request, 1);
        var table = _created is { } created && created.Id == id
            ? created
            : _tables.FirstOrDefault(row => row.Id == id)
              ?? throw new InvalidOperationException($"the fake server was asked for an unknown table {id}");
        return TableView(table);
    }

    /// <summary>The table id of a call, at the position that method carries it in.</summary>
    private static Guid TableArg(JavaObject request, int index)
        => Arguments(request)[index] is JavaObject uuid && uuid.TryGetGuid(out var id)
            ? id
            : throw new InvalidOperationException($"{request.StringField("methodName")} carries no table id at {index}");

    /// <summary>
    /// Puts the player in the first free seat of the row, the way a real table's state does after a
    /// successful <c>roomJoinTable</c>. Without it the fake server keeps serving the row from before the
    /// seat, and a bridge that reads the row back - which it must, or it tells a seated player their seat is
    /// empty - would look like the broken part.
    /// </summary>
    private bool ApplySeat(Guid tableId, IReadOnlyList<JavaValue> arguments)
    {
        var player = arguments[3].AsText();
        var type = arguments[4].AsText();
        var index = _tables.FindIndex(row => row.Id == tableId);
        var table = index >= 0 ? _tables[index] : _created is { } created && created.Id == tableId ? created : null;
        if (table is null) return false;

        var seats = table.Seats.ToList();
        // Table.getNextAvailableSeat: the first empty seat of exactly the joining player's type. The
        // captured tables are the server's own rows; a human join there keeps the old first-free rule so the
        // M2 tests keep reading the capture's seats as they always did.
        var free = index >= 0 && type == "HUMAN"
            ? seats.FindIndex(seat => !seat.IsTaken)
            : seats.FindIndex(seat => !seat.IsTaken && seat.PlayerType == type);
        if (free < 0) return false;
        seats[free] = seats[free] with { PlayerName = player };
        var taken = seats.Count(seat => seat.IsTaken);
        var seated = table with
        {
            Seats = seats,
            SeatsInfo = $"{taken}/{seats.Count}",
            StateText = $"Waiting for players ({taken}/{seats.Count})",
        };

        if (index >= 0) _tables[index] = seated;
        else _created = seated;
        return true;
    }

    private void RecordJoin(string caller, IReadOnlyList<JavaValue> arguments, bool seated)
    {
        var skill = arguments[5] is JavaObject boxed && boxed.TryField("value", out var value) ? value.AsInteger() : -1;
        var deck = arguments[6] as JavaObject;
        var cards = deck?.Field("cards").AsObject().ListItems()
            .Sum(card => (int)card.AsObject().IntegerField("amount")) ?? 0;
        _joins.Enqueue(new JoinCall(caller, arguments[3].AsText(), arguments[4].AsText(), skill,
            deck?.StringField("name") ?? string.Empty, cards, seated));
    }

    private static IReadOnlyList<XmageSeat> EmptySeats(int players)
        => Enumerable.Range(0, players)
            .Select(_ => new XmageSeat(null, string.Empty, "HUMAN", null, null, null, null, null))
            .ToList();

    // ---- the secondary port: control channel and callback sockets -------

    private void SecondaryLoop()
    {
        while (!_shutdown.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = _secondary.AcceptTcpClient();
                client.NoDelay = true;
            }
            catch (Exception error)
            {
                _diagnostics.Enqueue($"secondary loop ended: {error.GetType().Name}: {error.Message}");
                return;
            }

            _diagnostics.Enqueue($"secondary accepted {((IPEndPoint)client.Client.LocalEndPoint!).Port}");
            new Thread(Greet) { IsBackground = true, Name = "fake-xmage-greeting" }.Start(client);
        }
    }

    /// <summary>
    /// Reads one Bisocket greeting. <c>02</c> is the control channel, which carries commands and no Java
    /// stream; <c>04</c> is a callback socket the client opened because this server asked for one, and it
    /// carries Java messages after the greeting (<c>tests/fixtures/xmage/README.md</c>, "Reading them").
    /// </summary>
    private void Greet(object? state)
    {
        var client = (TcpClient)state!;
        RemotingChannel? channel = null;
        try
        {
            var stream = client.GetStream();
            var command = stream.ReadByte();
            if (command < 0) return;
            var length = (stream.ReadByte() << 8) | stream.ReadByte();
            var greeting = new byte[length];
            stream.ReadExactly(greeting);

            _diagnostics.Enqueue($"greeting {command} len {length}");
            if (command == Bisocket.CreateControlSocket)
            {
                lock (_controlClients)
                {
                    _controlClients.Add(client);
                    _control = stream;
                }

                RememberControl(Encoding.UTF8.GetString(greeting), stream);
                return;
            }

            if (command != Bisocket.CreateCallbackSocket) return;

            // The header of the push stream is written by RemotingChannel.Open at this point; the client's
            // callback reader builds its own reader when the first bytes arrive, which is what the live
            // server's delayed header taught it to tolerate.
            channel = RemotingChannel.Open(client, "fake-xmage/callback", RemotingSocketKind.Callback);
            lock (_send)
            {
                _callbacks.Add(channel);
                RememberCallback(Encoding.UTF8.GetString(greeting), channel);
                channel = null;
            }

            _diagnostics.Enqueue($"callback attached ({_callbacks.Count} for {_sessions} sessions)");
        }
        catch (Exception error)
        {
            // The socket is finished; the next push asks for another one. Said out loud, because a push that
            // goes to a socket the client has already closed is written into a void, and a test that waits for
            // it would otherwise have nothing to read.
            _diagnostics.Enqueue($"callback socket ended: {error.GetType().Name}: {error.Message}");
            channel?.Dispose();
        }
    }

    /// <summary>Hands every queued push to each callback socket that is still open.</summary>
    private void PushLoop()
    {
        while (!_shutdown.IsCancellationRequested)
        {
            byte[] push;
            try
            {
                if (!_pushes.TryTake(out push, Timeout.Infinite, _shutdown.Token)) continue;
            }
            catch (OperationCanceledException)
            {
                return;
            }

            RemotingChannel[] targets;
            lock (_send) targets = _callbacks.Where(open => !open.IsClosed).ToArray();
            if (targets.Length == 0)
            {
                // Written to nobody. Said out loud, because a test that waits for a push would otherwise have
                // nothing to read.
                _diagnostics.Enqueue($"dropped a {push.Length}-byte push: no callback socket open");
                continue;
            }

            foreach (var target in targets)
            {
                try
                {
                    target.WriteRaw(push);
                    _diagnostics.Enqueue($"wrote push {push.Length} bytes");
                }
                catch (Exception error)
                {
                    _diagnostics.Enqueue($"push failed: {error.GetType().Name}: {error.Message}");
                    lock (_send) _callbacks.Remove(target);
                }
            }
        }
    }

    /// <summary>Asks for a callback socket when none is open, then queues one push onto it.</summary>
    private void SendPush(string method, byte[] message)
    {
        _pushed.Enqueue(method);
        RememberPrompt(method, message);
        // One callback socket per signed-in session, asked for on the control channel and waited for by
        // counting sockets rather than on an event: two pushes in flight would otherwise race on the event and
        // one of them would time out on a socket that had in fact arrived.
        var wanted = Math.Max(1, _sessions);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        lock (_send)
        {
            _callbacks.RemoveAll(open => open.IsClosed);
            if (_callbacks.Count < wanted && !AskLinesWithoutCallback())
            {
                var control = _control ?? throw new InvalidOperationException("the fake server has no control channel");
                control.WriteByte(Bisocket.CreateCallbackSocket);
                control.Flush();
            }
        }

        while (DateTime.UtcNow < deadline)
        {
            lock (_send)
            {
                _callbacks.RemoveAll(open => open.IsClosed);
                if (_callbacks.Count >= wanted) break;
            }

            Thread.Sleep(25);
        }

        lock (_send)
        {
            if (_callbacks.Count == 0)
            {
                _diagnostics.Enqueue("no callback socket within 5 s");
                throw new InvalidOperationException("the client never opened the callback socket");
            }
        }

        _pushes.Add(message);
    }

    /// <summary>Pushes the <c>JOINED_TABLE</c> that confirms a seat, with the payload shape XMage uses.</summary>
    /// <remarks>
    /// The payload class and its fields are the reference's reading of the push
    /// (<c>xmage-rust/src/wire.rs:624-637</c>): a <c>mage.view.TableClientMessage</c> whose
    /// <c>currentTableId</c> is also the push's <c>objectId</c>.
    /// </remarks>
    internal void PushJoinedTable(Guid tableId)
        => SendPush("JOINED_TABLE", Push("JOINED_TABLE", tableId, JavaObject.WithDefaults(TableClientMessage)
            .SetField("flag", JavaValue.Bool(false))
            .SetField("currentTableId", XmageCalls.Uuid(tableId))
            .SetField("roomId", XmageCalls.Uuid(MainRoom))
            .SetField("tournamentId", JavaValue.Null)));

    /// <summary>Pushes a <c>TABLE_INFO</c>, which is how XMage says a table's row changed without sending the row.</summary>
    internal void PushTableInfo(Guid tableId)
        => SendPush("TABLE_INFO", Push("TABLE_INFO", tableId, JavaObject.WithDefaults(TableClientMessage)
            .SetField("flag", JavaValue.Bool(false))
            .SetField("currentTableId", XmageCalls.Uuid(tableId))
            .SetField("roomId", XmageCalls.Uuid(MainRoom))
            .SetField("tournamentId", JavaValue.Null)));

    /// <summary>Pushes a chat line into a chat session. The id it carries is the chat session, not a room.</summary>
    internal void PushChat(Guid chatId, string sender, string text,
        string kind = "TALK", string? color = null, string? turn = null)
    {
        // ChatSession.broadcast reaches the users who joined that chat, and a seat at the game is no subscription.
        if (!_joinedChats.ContainsKey(chatId)) return;
        SendPush("CHATMESSAGE", Push("CHATMESSAGE", chatId, JavaObject.WithDefaults(ChatMessageClass)
            .SetField("messageType", new JavaEnum(ChatMessageType, kind))
            .SetField("username", JavaValue.Text(sender))
            .SetField("message", JavaValue.Text(text))
            .SetField("color", color is null ? JavaValue.Null : new JavaEnum(ChatMessageColor, color))
            .SetField("soundToPlay", JavaValue.Null)
            .SetField("turnInfo", turn is null ? JavaValue.Null : JavaValue.Text(turn))
            .SetField("time", JavaValue.Null)));
    }

    /// <summary>Pushes a <c>SHOW_USERMESSAGE</c> notice: a two-element list of title and text.</summary>
    internal void PushNotice(string message, string title = "Table management")
        => SendPush("SHOW_USERMESSAGE", Push("SHOW_USERMESSAGE", null, XmageCalls.ArrayList(
            new JavaValue[] { JavaValue.Text(title), JavaValue.Text(message) })));

    // ---- the game side (stage M3b) ---------------------------------------

    /// <summary>
    /// Pushes the <c>START_GAME</c> that names a started match: payload
    /// <c>mage.view.TableClientMessage</c> whose <c>gameId</c> equals the push's <c>objectId</c> and whose
    /// <c>playerId</c> is this side's seat
    /// (<c>scratch/xmage-bridge/xmage-rust/src/wire.rs:557-575</c>, fields from
    /// <c>Mage.Common/src/main/java/mage/view/TableClientMessage.java:17-24</c>).
    /// </summary>
    internal void PushStartGame(Guid tableId)
        => SendPush(GameStartedAt(tableId, "START_GAME"), Push("START_GAME", Game, JavaObject.WithDefaults(XmageGameClasses.TableClientMessage)
            .SetField("flag", JavaValue.Bool(false))
            .SetField("time", JavaValue.Int(0))
            .SetField("currentTableId", XmageCalls.Uuid(tableId))
            .SetField("roomId", XmageCalls.Uuid(MainRoom))
            .SetField("gameId", XmageCalls.Uuid(Game))
            .SetField("playerId", XmageCalls.Uuid(Seat))
            .SetField("parentTableId", JavaValue.Null)
            .SetField("deck", JavaValue.Null)));

    /// <summary>
    /// Pushes the <c>WATCHGAME</c> that answers a successful <c>roomWatchTable</c>: the same
    /// <c>TableClientMessage</c> as <c>START_GAME</c>, with a null player id because a watcher has no seat.
    /// </summary>
    internal void PushWatchGame(Guid tableId)
        => SendPush("WATCHGAME", Push("WATCHGAME", Game, JavaObject.WithDefaults(XmageGameClasses.TableClientMessage)
            .SetField("flag", JavaValue.Bool(false))
            .SetField("time", JavaValue.Int(0))
            .SetField("currentTableId", XmageCalls.Uuid(tableId))
            .SetField("roomId", XmageCalls.Uuid(MainRoom))
            // No gameId: User.ccWatchGame puts it in the callback's objectId, not the payload.
            .SetField("playerId", JavaValue.Null)
            .SetField("parentTableId", JavaValue.Null)
            .SetField("deck", JavaValue.Null)));

    /// <summary>
    /// Pushes XMage's permission dialog: the rollback request an opponent receives, whose two buttons
    /// carry the <c>PlayerAction</c> constants the server expects back.
    /// </summary>
    internal void PushRollbackPermission()
        => SendPush("USER_REQUEST_DIALOG", Push("USER_REQUEST_DIALOG", Game,
            JavaObject.WithDefaults(XmageGameClasses.UserRequestMessage)
                .SetField("title", JavaValue.Text("Request by Opponent"))
                .SetField("message", JavaValue.Text("Allow rollback to the start of the previous turn?"))
                .SetField("gameId", XmageCalls.Uuid(Game))
                .SetField("button1Text", JavaValue.Text("Accept"))
                .SetField("button1Action", new JavaEnum(XmageClasses.PlayerAction, "ADD_PERMISSION_TO_ROLLBACK_TURN"))
                .SetField("button2Text", JavaValue.Text("Deny"))
                .SetField("button2Action", new JavaEnum(XmageClasses.PlayerAction, "DENY_PERMISSION_TO_ROLLBACK_TURN"))));

    /// <summary>Pushes the <c>GAME_INIT</c> that carries the board: a bare <c>mage.view.GameView</c>.</summary>
    internal void PushGameInit(int myLife = 20)
        => SendPush("GAME_INIT", Push("GAME_INIT", Game, XmageGameFixture.TableView(myLife: myLife)));

    /// <summary>Pushes a plain <c>GAME_UPDATE</c>, the way XMage says the table moved without saying why.</summary>
    internal void PushGameUpdate(int myLife, int opponentLife, int turn = 4)
        => SendPush("GAME_UPDATE", Push("GAME_UPDATE", Game,
            XmageGameFixture.TableView(myLife: myLife, opponentLife: opponentLife, turn: turn)));

    /// <summary>Pushes a <c>GAME_UPDATE_AND_INFORM</c>: the view plus a line for the log.</summary>
    internal void PushGameInform(int myLife, string line)
    {
        var message = XmageGameFixture.Message(null, XmageGameFixture.TableView(myLife: myLife))
            .SetField("message", JavaValue.Text(line));
        SendPush("GAME_UPDATE_AND_INFORM", Push("GAME_UPDATE_AND_INFORM", Game, message));
    }

    /// <summary>Pushes the <c>GAME_ASK</c> keep-or-mulligan question, with XMage's own two button labels.</summary>
    internal void PushGameMulliganPrompt()
        => SendPush("GAME_ASK", Push("GAME_ASK", Game, XmageGameFixture.MulliganPrompt()));

    /// <summary>Pushes a <c>GAME_TARGET</c> dialog: a question, a card window, and a forced answer.</summary>
    internal void PushGameTargetPrompt(int max = 1)
        => SendPush("GAME_TARGET", Push("GAME_TARGET", Game, XmageGameFixture.TargetPrompt(max: max)));

    /// <summary>Pushes a <c>GAME_CHOOSE_ABILITY</c> dialog, whose payload carries no view at all.</summary>
    internal void PushGameAbilityPrompt(params (Guid Id, string Label)[] abilities)
        => SendPush("GAME_CHOOSE_ABILITY", Push("GAME_CHOOSE_ABILITY", Game, XmageGameFixture.AbilityPrompt(abilities)));

    /// <summary>Pushes any game dialog or view: a <c>GameClientMessage</c> (or picker) under the method named.</summary>
    internal void PushGamePrompt(string method, JavaObject payload)
        => SendPush(method, Push(method, Game, payload));

    /// <summary>Pushes a dialog this build has no reading of: a method outside the game vocabulary.</summary>
    internal void PushUnsupportedGameDialog()
        => SendPush("VIEW_LIMITED_DECK", Push("VIEW_LIMITED_DECK", Game, XmageGameFixture.Message(prompt =>
            prompt.SetField("message", JavaValue.Text("Your deck?")))));

    /// <summary>Pushes the <c>SIDEBOARD</c> that asks a seat for its deck between two games (<c>User.ccSideboard</c>: the push names the table).</summary>
    internal void PushSideboard(Guid tableId, JavaObject? deck = null, int time = 180, bool limited = false, Guid? parent = null)
        => SendPush("SIDEBOARD", Push("SIDEBOARD", tableId, JavaObject.WithDefaults(XmageGameClasses.TableClientMessage)
            .SetField("flag", JavaValue.Bool(limited))
            .SetField("time", JavaValue.Int(time))
            .SetField("currentTableId", XmageCalls.Uuid(tableId))
            .SetField("parentTableId", parent is { } table ? XmageCalls.Uuid(table) : JavaValue.Null)
            .SetField("deck", deck is null ? JavaValue.Null : deck)));

    /// <summary>Pushes the end of the game: XMage's sentence and then the <c>END_GAME_INFO</c> summary.</summary>
    internal void PushGameOver(bool won, JavaObject? summary = null)
    {
        // GameImpl.getWinner, the words GameController.endGame sends to every seat and every watcher.
        var sentence = won ? "Player Me is the winner" : "Player Opponent is the winner";
        var message = XmageGameFixture.Message(prompt => prompt.SetField("message", JavaValue.Text(sentence)));
        SendPush("GAME_OVER", Push("GAME_OVER", Game, message));
        SendPush("END_GAME_INFO", Push("END_GAME_INFO", Game, summary ?? XmageGameFixture.GameEnd(won)));
    }

    /// <summary>
    /// Files one answer the bridge sent, typed the way the server reads it.
    /// </summary>
    /// <remarks>
    /// The value is decoded out of the received Java stream rather than echoed from the test, so the
    /// assertion is on the bytes: a <c>java.util.UUID</c> object, a boxed <c>java.lang.Boolean</c>, a boxed
    /// <c>java.lang.Integer</c>, a <c>java.lang.String</c>, or a <c>mage.constants.ManaType</c> /
    /// <c>mage.constants.PlayerAction</c> constant. That is the difference between "the bridge called
    /// something" and "XMage would have read this answer".
    /// </remarks>
    private void RecordAnswer(string method, IReadOnlyList<JavaValue> arguments, string user = "?")
    {
        // The interesting parameter differs: sendPlayerManaType names the colour fourth, sendPlayerAction
        // carries its PlayerAction constant first and its payload fourth (MageServer.java:123-126).
        var interesting = method switch
        {
            "sendPlayerAction" => $"{Describe(arguments.ElementAtOrDefault(0))},{Describe(arguments.ElementAtOrDefault(3))}",
            "sendPlayerManaType" => Describe(arguments.ElementAtOrDefault(3)),
            _ => Describe(arguments.Count > 0 ? arguments[^1] : JavaValue.Null),
        };
        _answers.Enqueue($"{method}:{interesting}");
        _answersByUser.Enqueue($"{user}:{method}:{interesting}");
    }

    private static string Describe(JavaValue value) => value switch
    {
        JavaNull => "null",
        JavaBoolean boolean => boolean.Value ? "true" : "false",
        JavaInteger integer => integer.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        JavaEnum constant => constant.Name,
        JavaString text => $"\"{text.Value}\"",
        JavaObject obj when obj.TryGetGuid(out var id) => id.ToString("N"),
        // A boxed java.lang.Boolean / java.lang.Integer holds its value in a `value` field, so the answer
        // is described by what XMage would read out of it, not by the wrapper's class name.
        JavaObject obj when obj.TryField("value", out var inner) => Describe(inner),
        JavaObject obj => obj.ClassName,
        _ => value.AsText(),
    };

    /// <summary>Wraps a payload in the callback envelope <c>XmageCallbacks.Read</c> expects, framed as one message.</summary>
    private static byte[] Push(string method, Guid? objectId, JavaValue payload)
    {
        var clientCallback = JavaObject.WithDefaults(ClientCallbackClass)
            .SetField("method", new JavaEnum(ClientCallbackMethod, method))
            .SetField("messageId", JavaValue.Long(1))
            .SetField("objectId", objectId is { } id ? XmageCalls.Uuid(id) : JavaValue.Null)
            .SetField("data", payload);
        var wrapper = JavaObject.WithDefaults(CallbackClass).SetField("arg", clientCallback);
        var invocation = JavaObject.WithDefaults(XmageClasses.NameBasedInvocation)
            .SetField("methodName", JavaValue.Text("handleCallback"))
            .SetField("params", new JavaObjectArray(XmageClasses.ObjectArray, new JavaValue[] { wrapper }))
            .SetField("sig", new JavaObjectArray(XmageClasses.StringArray, Array.Empty<JavaValue>()));
        var envelope = JavaObject.WithDefaults(XmageClasses.InvocationRequest)
            .SetField("arg", invocation)
            .SetField("sessionId", JavaValue.Null)
            .SetField("subsystem", JavaValue.Text("CALLBACK"))
            // oneway=true is what the captured push said, and it is why the client's half of that socket
            // holds nothing but a header (see XmageCalls.Response).
            .SetField("requestPayload", XmageCalls.HashMap(("oneway", JavaValue.Text("true"))));

        var bytes = new MemoryStream();
        var writer = new JavaStreamWriter(bytes) { ShareReferences = false };
        writer.WriteMessage(envelope);
        return bytes.ToArray();
    }

    // ---- answers ---------------------------------------------------------

    /// <summary>An <c>InvocationResponse</c> whose <c>result</c> is what the remoting layer hands back.</summary>
    private static JavaObject Answer(JavaValue result)
        => JavaObject.WithDefaults(XmageClasses.InvocationResponse)
            .SetField("isException", JavaValue.Bool(false))
            .SetField("payload", JavaValue.Null)
            .SetField("result", result)
            .SetField("sessionId", JavaValue.Null);

    private static JavaObject Boxed(bool value)
        => JavaObject.WithDefaults(XmageClasses.Boolean).SetField("value", JavaValue.Bool(value));

    /// <summary>The remoting shape of a server-side throw: <c>isException</c> with a throwable in <c>result</c>.</summary>
    /// <remarks>
    /// The shape <c>RemotingChannel.Unwrap</c> reads - the flag, and the throwable's <c>detailMessage</c>. A
    /// real XMage answer carries a whole <c>java.lang.Throwable</c> graph; this bridge quotes only the
    /// message, so writing the fields nobody reads would be testing furniture.
    /// </remarks>
    private static JavaObject Throw(string message)
        => JavaObject.WithDefaults(XmageClasses.InvocationResponse)
            .SetField("isException", JavaValue.Bool(true))
            .SetField("payload", JavaValue.Null)
            .SetField("result", JavaObject.WithDefaults(ThrowableClass)
                .SetField("detailMessage", JavaValue.Text(message)))
            .SetField("sessionId", JavaValue.Null);

    /// <summary>
    /// A <c>TableView</c> written in the shape <c>XmageTable.Read</c> reads. Fields the lobby does not use
    /// are null, which is what a guest lobby already sends for them.
    /// </summary>
    private static JavaObject TableView(XmageTable table)
    {
        var seats = XmageCalls.ArrayList(table.Seats.Select(seat => (JavaValue)JavaObject
            .WithDefaults(SeatViewClass)
            .SetField("playerId", seat.PlayerId is { } id ? XmageCalls.Uuid(id) : JavaValue.Null)
            .SetField("playerName", JavaValue.Text(seat.PlayerName))
            .SetField("playerType", new JavaEnum(PlayerTypeClass, seat.PlayerType))
            .SetField("flagName", JavaValue.Null)
            .SetField("history", JavaValue.Null)
            .SetField("constructedRating", JavaValue.Int(0))
            .SetField("generalRating", JavaValue.Int(0))
            .SetField("limitedRating", JavaValue.Int(0))).ToList());
        return JavaObject.WithDefaults(TableViewClass)
            .SetField("tableId", XmageCalls.Uuid(table.Id))
            .SetField("tableName", JavaValue.Text(table.Name))
            .SetField("seatsInfo", JavaValue.Text(table.SeatsInfo))
            .SetField("tableState", new JavaEnum(TableStateClass, table.State))
            .SetField("tableStateText", JavaValue.Text(table.StateText))
            .SetField("gameType", JavaValue.Text(table.GameType))
            .SetField("deckType", JavaValue.Text(table.DeckType))
            .SetField("controllerName", JavaValue.Text(table.ControllerName))
            .SetField("seats", seats)
            .SetField("rated", JavaValue.Bool(table.Rated))
            .SetField("isTournament", JavaValue.Bool(table.Tournament))
            .SetField("limited", JavaValue.Bool(table.Limited))
            .SetField("passworded", JavaValue.Bool(table.Passworded))
            .SetField("spectatorsAllowed", JavaValue.Bool(table.SpectatorsAllowed))
            // Text on the wire, as the live server sends it for a TableView - the same field name is an
            // integer in UserData, which is why XmageLobby reads both (see its remarks).
            .SetField("minimumRating", JavaValue.Text((table.MinimumRating ?? 0).ToString()))
            .SetField("quitRatio", JavaValue.Text((table.QuitRatio ?? 100).ToString()))
            .SetField("skillLevel", JavaValue.Null)
            .SetField("additionalInfoShort", JavaValue.Null)
            .SetField("additionalInfoFull", JavaValue.Null)
            // A java.util.Date whose whole content is block data; nothing in the lobby mapping needs it, and
            // null is a value the reader already tolerates.
            .SetField("createTime", JavaValue.Null);
    }

    /// <summary>The invocation carried by a request: name, parameters, declared types.</summary>
    private static string MethodName(JavaObject request) => request.Field("arg") switch
    {
        JavaNull => "(none)",
        JavaString marker => marker.Value,
        JavaObject invocation => invocation.StringField("methodName"),
        var other => throw new InvalidOperationException($"unexpected remoting argument {other.Kind}"),
    };

    private static IReadOnlyList<JavaValue> Arguments(JavaObject request)
        => request.Field("arg").AsObject().Field("params").AsItems();

    // ---- the classes this fake server writes ----------------------------

    // Read-side classes, which is why they are not in XmageClasses - that catalog is what the CLIENT writes.
    // The names and field lists are what XmageCallbacks and XmageLobby read out of a real stream; the
    // reader does not check serialization UIDs, so a stand-in server may declare them here as long as the
    // shapes agree. Each one is a piece of the capture's vocabulary, not a private invention.
    private static readonly JavaClassDesc CallbackClass =
        JavaClassDesc.Serializable("org.jboss.remoting.callback.Callback", 0x0C1F9A0E3D6E64A1,
            new JavaFieldDesc('L', "arg", "Ljava/lang/Object;"));

    private static readonly JavaClassDesc ClientCallbackClass =
        JavaClassDesc.Serializable("mage.interfaces.callback.ClientCallback", 0x6F0C3E4C7BE4A4F1,
            new JavaFieldDesc('L', "method", "Lmage/constants/ClientCallbackMethod;"),
            new JavaFieldDesc('J', "messageId"),
            new JavaFieldDesc('L', "objectId", "Ljava/util/UUID;"),
            new JavaFieldDesc('L', "data", "Ljava/lang/Object;"));

    private static readonly JavaClassDesc ClientCallbackMethod =
        JavaClassDesc.EnumClass("mage.constants.ClientCallbackMethod", XmageClasses.JavaEnum);

    private static readonly JavaClassDesc TableClientMessage =
        JavaClassDesc.Serializable("mage.view.TableClientMessage", 0x5A6B0A3E4D6C7B21,
            new JavaFieldDesc('Z', "flag"),
            new JavaFieldDesc('L', "currentTableId", "Ljava/util/UUID;"),
            new JavaFieldDesc('L', "roomId", "Ljava/util/UUID;"),
            new JavaFieldDesc('L', "tournamentId", "Ljava/util/UUID;"));

    private static readonly JavaClassDesc ChatMessageClass =
        JavaClassDesc.Serializable("mage.view.ChatMessage", 0x2E8A3C5D6F708192,
            new JavaFieldDesc('L', "messageType", "Lmage/view/ChatMessage$MessageType;"),
            new JavaFieldDesc('L', "username", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "message", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "color", "Lmage/view/ChatMessage$MessageColor;"),
            new JavaFieldDesc('L', "soundToPlay", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "turnInfo", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "time", "Ljava/util/Date;"));

    private static readonly JavaClassDesc ChatMessageType =
        JavaClassDesc.EnumClass("mage.view.ChatMessage$MessageType", XmageClasses.JavaEnum);

    private static readonly JavaClassDesc ChatMessageColor =
        JavaClassDesc.EnumClass("mage.view.ChatMessage$MessageColor", XmageClasses.JavaEnum);

    private static readonly JavaClassDesc TableViewClass =
        JavaClassDesc.Serializable("mage.view.TableView", 0x11C8E3F0A5B4C3D2,
            new JavaFieldDesc('Z', "rated"),
            new JavaFieldDesc('Z', "isTournament"),
            new JavaFieldDesc('Z', "limited"),
            new JavaFieldDesc('Z', "passworded"),
            new JavaFieldDesc('Z', "spectatorsAllowed"),
            new JavaFieldDesc('L', "tableId", "Ljava/util/UUID;"),
            new JavaFieldDesc('L', "tableName", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "controllerName", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "gameType", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "deckType", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "seatsInfo", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "tableState", "Lmage/constants/TableState;"),
            new JavaFieldDesc('L', "tableStateText", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "seats", "Ljava/util/List;"),
            new JavaFieldDesc('L', "minimumRating", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "quitRatio", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "skillLevel", "Lmage/constants/SkillLevel;"),
            new JavaFieldDesc('L', "additionalInfoShort", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "additionalInfoFull", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "createTime", "Ljava/util/Date;"));

    private static readonly JavaClassDesc SeatViewClass =
        JavaClassDesc.Serializable("mage.view.SeatView", 0x77A5B4C3D2E1F098,
            new JavaFieldDesc('L', "playerId", "Ljava/util/UUID;"),
            new JavaFieldDesc('L', "playerName", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "playerType", "Lmage/players/PlayerType;"),
            new JavaFieldDesc('L', "flagName", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "history", "Ljava/lang/String;"),
            new JavaFieldDesc('I', "constructedRating"),
            new JavaFieldDesc('I', "generalRating"),
            new JavaFieldDesc('I', "limitedRating"));

    private static readonly JavaClassDesc RoomUsersViewClass =
        JavaClassDesc.Serializable("mage.view.RoomUsersView", 0x51B7D0A4C2E96813,
            new JavaFieldDesc('I', "numberActiveGames"),
            new JavaFieldDesc('I', "numberGameThreads"),
            new JavaFieldDesc('I', "numberMaxGames"),
            new JavaFieldDesc('L', "usersView", "Ljava/util/List;"));

    private static readonly JavaClassDesc UsersViewClass =
        JavaClassDesc.Serializable("mage.view.UsersView", 0x3E9F12C7A4D88B56,
            new JavaFieldDesc('L', "flagName", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "userName", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "matchHistory", "Ljava/lang/String;"),
            new JavaFieldDesc('I', "matchQuitRatio"),
            new JavaFieldDesc('L', "tourneyHistory", "Ljava/lang/String;"),
            new JavaFieldDesc('I', "tourneyQuitRatio"),
            new JavaFieldDesc('L', "infoGames", "Ljava/lang/String;"),
            new JavaFieldDesc('L', "infoPing", "Ljava/lang/String;"),
            new JavaFieldDesc('I', "generalRating"),
            new JavaFieldDesc('I', "constructedRating"),
            new JavaFieldDesc('I', "limitedRating"));

    private static readonly JavaClassDesc TableStateClass =
        JavaClassDesc.EnumClass("mage.constants.TableState", XmageClasses.JavaEnum);

    private static readonly JavaClassDesc PlayerTypeClass =
        JavaClassDesc.EnumClass("mage.players.PlayerType", XmageClasses.JavaEnum);

    private static readonly JavaClassDesc ThrowableClass =
        JavaClassDesc.Serializable("java.lang.RuntimeException", 0xFB0978777D00955A,
            new JavaFieldDesc('L', "detailMessage", "Ljava/lang/String;"));

    public void Dispose()
    {
        _shutdown.Cancel();
        lock (_send)
        {
            lock (_send)
            {
                foreach (var open in _callbacks) open.Dispose();
                _callbacks.Clear();
            }
        }

        _invoker.Stop();
        _secondary.Stop();
    }
}

/// <summary>
/// A TCGEngine client as the tests drive one: a real <see cref="ClientWebSocket"/> against the bridge's
/// <c>/ws</c>, speaking the protocol through <see cref="WireProtocol"/> the way the Godot client's
/// <c>ServerConnection</c> does.
/// </summary>
/// <remarks>
/// Not a mock of the client. The value of the gate is that the frames on the socket are the ones the real
/// client sends and reads, so the shared serializer options and the discriminator rules are exercised
/// rather than bypassed.
/// </remarks>
internal sealed class BridgeClient : IAsyncDisposable
{
    private readonly ClientWebSocket _socket = new();
    private readonly MemoryStream _accumulated = new();

    private BridgeClient(int port) => Port = port;

    internal int Port { get; }

    internal string SessionId { get; private set; } = string.Empty;

    internal static async Task<BridgeClient> ConnectAsync(int port)
    {
        var client = new BridgeClient(port);
        await client._socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/ws"), CancellationToken.None);
        return client;
    }

    internal Task SendAsync(ClientMessage message)
        => _socket.SendAsync(Encoding.UTF8.GetBytes(WireProtocol.Serialize(message)),
            WebSocketMessageType.Text, true, CancellationToken.None);

    /// <summary>Sends a request with this client's session id and an explicit request id, so a correlated answer can be identified.</summary>
    internal Task SendAsync(ClientMessage message, string requestId) => SendAsync(WithIdentity(message, requestId));

    /// <summary>The next message of a given kind. Everything seen is reported if it does not arrive, because "no exception" is not the assertion.</summary>
    internal async Task<T> ReceiveAsync<T>(TimeSpan? timeout = null)
    {
        var seen = new List<string>();
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (DateTime.UtcNow < deadline)
        {
            var json = await ReadFrameAsync(deadline - DateTime.UtcNow);
            if (json is null) break;
            seen.Add(json);
            if (WireProtocol.Deserialize<ServerMessage>(json) is T typed)
            {
                if (typed is WelcomeMessage welcome) SessionId = welcome.SessionId;
                return typed;
            }
        }

        throw new Xunit.Sdk.XunitException(
            $"no {typeof(T).Name} arrived. Messages seen:{Environment.NewLine}{string.Join(Environment.NewLine, seen)}");
    }

    /// <summary>The next message of a given kind that satisfies <paramref name="accept"/>.</summary>
    /// <remarks>
    /// The bridge pushes room state on its own when XMage says a table moved, and such a push can arrive
    /// before the answer to what the test just asked for. Matching on the request id is how a test waits for
    /// its own answer without pretending the push did not happen.
    /// </remarks>
    internal async Task<T> ReceiveAsync<T>(Func<T, bool> accept, TimeSpan? timeout = null)
    {
        var seen = new List<string>();
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (DateTime.UtcNow < deadline)
        {
            var json = await ReadFrameAsync(deadline - DateTime.UtcNow);
            if (json is null) break;
            seen.Add(json);
            if (WireProtocol.Deserialize<ServerMessage>(json) is T typed && accept(typed))
            {
                if (typed is WelcomeMessage welcome) SessionId = welcome.SessionId;
                return typed;
            }
        }

        throw new Xunit.Sdk.XunitException(
            $"no accepted {typeof(T).Name} arrived. Messages seen:{Environment.NewLine}{string.Join(Environment.NewLine, seen)}");
    }

    /// <summary>The next message of any kind, so a test can say the answer was a refusal and not a lobby.</summary>
    internal async Task<ServerMessage> ReceiveAnyAsync(TimeSpan? timeout = null)
    {
        var seen = new List<string>();
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (DateTime.UtcNow < deadline)
        {
            var json = await ReadFrameAsync(deadline - DateTime.UtcNow);
            if (json is null) break;
            seen.Add(json);
            if (WireProtocol.Deserialize<ServerMessage>(json) is { } message)
            {
                if (message is WelcomeMessage welcome) SessionId = welcome.SessionId;
                return message;
            }
        }

        throw new Xunit.Sdk.XunitException(
            $"no message arrived in {timeout}. Messages seen:{Environment.NewLine}{string.Join(Environment.NewLine, seen)}");
    }

    /// <summary>Reads one text frame, or null when the bridge closed the socket.</summary>
    private async Task<string?> ReadFrameAsync(TimeSpan timeout)
    {
        using var cancel = new CancellationTokenSource(timeout <= TimeSpan.Zero ? TimeSpan.FromMilliseconds(1) : timeout);
        var buffer = new byte[16 * 1024];
        _accumulated.SetLength(0);
        try
        {
            while (true)
            {
                var received = await _socket.ReceiveAsync(buffer, cancel.Token);
                if (received.MessageType == WebSocketMessageType.Close) return null;
                _accumulated.Write(buffer, 0, received.Count);
                if (received.EndOfMessage) return Encoding.UTF8.GetString(_accumulated.ToArray());
            }
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (WebSocketException)
        {
            return null;
        }
    }

    /// <summary>
    /// Every message after the hello carries the session id, and the bridge checks it rather than trusting
    /// it, so the client has to stamp it - which is what the Godot client does.
    /// </summary>
    private ClientMessage WithIdentity(ClientMessage message, string requestId) => message switch
    {
        ListLobbiesMessage list => list with { SessionId = SessionId, RequestId = requestId },
        CreateLobbyMessage create => create with { SessionId = SessionId, RequestId = requestId },
        JoinLobbyMessage join => join with { SessionId = SessionId, RequestId = requestId },
        LeaveLobbyMessage leave => leave with { SessionId = SessionId, RequestId = requestId },
        RematchMessage again => again with { SessionId = SessionId, RequestId = requestId },
        ImportDeckMessage import => import with { SessionId = SessionId, RequestId = requestId },
        ChooseDeckMessage choose => choose with { SessionId = SessionId, RequestId = requestId },
        SetReadyMessage ready => ready with { SessionId = SessionId, RequestId = requestId },
        RefreshDeckInventoryMessage refresh => refresh with { SessionId = SessionId, RequestId = requestId },
        SendChatMessage chat => chat with { SessionId = SessionId, RequestId = requestId },
        ReadChatMessage read => read with { SessionId = SessionId, RequestId = requestId },
        StartMatchMessage start => start with { SessionId = SessionId, RequestId = requestId },
        SetSeatBotMessage bot => bot with { SessionId = SessionId, RequestId = requestId },
        KickSeatMessage kick => kick with { SessionId = SessionId, RequestId = requestId },
        RequestViewMessage view => view with { SessionId = SessionId, RequestId = requestId },
        _ => message with { SessionId = SessionId, RequestId = requestId },
    };

    public async ValueTask DisposeAsync()
    {
        if (_socket.State == WebSocketState.Open)
        {
            await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None)
                .ConfigureAwait(false);
        }

        _socket.Dispose();
        _accumulated.Dispose();
    }
}
