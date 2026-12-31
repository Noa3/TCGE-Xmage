using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace TCGEngine.XMage;

/// <summary>How a <see cref="BisocketConnection"/> dials and keeps alive an XMage server.</summary>
public sealed class XmageConnectionOptions
{
    /// <summary>How long a TCP connect may take. The reference client uses eight seconds for every socket (<c>xmage-rust/src/wire.rs:18</c>).</summary>
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(8);

    /// <summary>How long the invoker socket waits for the answer to one call: the same eight seconds.</summary>
    public TimeSpan CallTimeout { get; init; } = TimeSpan.FromSeconds(8);

    /// <summary>
    /// How often the remoting lease is renewed. Left null, the connection renews at half the lease
    /// period the server granted, capped at 2.5 seconds - the reference client's rule
    /// (<c>xmage-rust/src/client.rs:377</c>: <c>(lease_period / 2).clamp(50, 2500)</c>). Half the
    /// period is what JBoss's own lease pinger does; the cap is the reference's choice, and the
    /// reference is what this server has actually been seen to keep happy.
    /// </summary>
    public TimeSpan? LeaseRenewInterval { get; init; }

    /// <summary>
    /// The sixth parameter of <c>connectUser</c>: a string identifying the client build to the server's
    /// logs. The reference sends <c>xmage-rust:&lt;uuid&gt;</c>; the prefix is free, the uniqueness per
    /// connect is what the server keys a few notices on.
    /// </summary>
    public string? ClientIdentity { get; init; }

    /// <summary>The bounds the Java reader and writer run with on this connection.</summary>
    public JavaStreamLimits? Limits { get; init; }

    /// <summary>The ceiling on simultaneously open callback sockets. Past it the session fails rather than quietly grows.</summary>
    public int MaxCallbackSockets { get; init; } = Bisocket.MaxCallbackSockets;
}

/// <summary>
/// One XMage Bisocket session: the invoker socket that answers calls, the control channel the server
/// uses to ask for callback connections, the callback sockets those answers arrive on, and the lease
/// pinger that keeps the whole thing from expiring.
/// </summary>
/// <remarks>
/// <para>
/// WHAT THE HANDSHAKE IS, step by step, each step proven by a file:
/// <list type="number">
///   <item><b>Dial the invoker port and write <c>AC ED 00 05</c>.</b> Both halves of
///   <c>wire_client_005718_1_p17171.bin</c> and <c>wire_server_005718_1_p17171.bin</c> open with it.</item>
///   <item><b>Begin the connection lease</b> with a <c>$PING$</c> request carrying
///   <c>timeStamp</c>, <c>leasePingerId</c> and <c>timeout=8000</c>. The server answers with a nested
///   <c>InvocationResponse</c> whose payload says <c>clientLeasePeriod=12000</c>. Without it the server
///   forgets the connection twelve seconds later and every later call arrives at nobody.</item>
///   <item><b>Ask for the secondary locator</b> (<c>getSecondaryInvokerLocator</c>) and take the port
///   out of the answer. beta.xmage.today answers 17179 on invoker port 17171 - not <c>port + 1</c> by
///   any rule a client could know, which is why the plan forbids deriving it
///   (<c>execplan/xmage-bridge.md</c>: "the control-channel port comes from the server reply").</item>
///   <item><b>Open the control channel on that port</b> and identify it with
///   <c>02 &lt;listenerId&gt;</c> (<c>wire_client_005718_2_p17179.bin</c>). The control channel is
///   <em>not</em> a Java stream: that file is 39 bytes and holds nothing but the greeting.</item>
///   <item><b>Register as a callback server</b> with <c>addListener</c>, whose locator and metadata
///   name this socket (message 3 of the client capture).</item>
///   <item><b>Initialize the callback session</b>: an <c>InvocationRequest</c> with everything null on
///   subsystem <c>CALLBACK</c> for our session id (message 4; the reference calls it
///   <c>initialize_callback_session</c>, <c>xmage-rust/src/client.rs:230-241</c>).</item>
///   <item><b>Answer the server's <c>04</c> commands</b> by dialing the same secondary port again and
///   identifying the new socket with <c>04 &lt;listenerId&gt;</c>. That socket is a Java stream, and it
///   is the only way XMage pushes reach us.</item>
///   <item><b>Leave</b> with <c>removeListener</c> then <c>$DISCONNECT$</c> - the last two messages of
///   the capture, in that order.</item>
/// </list>
/// </para>
/// <para>
/// THE CALLBACK ADDRESS, AND WHY IT IS NOT A LISTENING PORT. The locator <c>addListener</c> sends names
/// a host and a port, and the capture shows <c>bisocket://127.0.0.1:60050/callback</c>. That is not a
/// port the client listens on and not a port the server dials: it is the <em>local end of the control
/// socket</em>, which the reference builds from <c>control.local_addr()</c>
/// (<c>xmage-rust/src/client.rs:1355</c>, <c>jwrite.rs:449-466</c>). During the capture the client
/// dialed a local proxy, so the local end happened to be 127.0.0.1:60050; dialed at the public server
/// from an ordinary machine, the same code advertises that machine's source address and an ephemeral
/// port - an address a server on the other side of the internet could not dial even if it wanted to.
/// </para>
/// <para>
/// It does not want to. In the bisocket transport the client creates every connection: "all connections
/// for sending push callbacks are created by sending a message over the control connection to the
/// client side, asking it to make a connection to the secondary server socket", one of whose design
/// criteria was that "opening ports on the client side is undesirable"
/// (https://docs.jboss.org/jbossremoting/2.5.4/userguide/html/chapter-5-bisocket-transport.html; the
/// <c>BisocketClientInvoker</c> javadoc puts it as "All connections are created by a Socket constructor
/// or factory on the client side connecting to a ServerSocket on the server side"). The capture is the
/// third witness: the push arrived on <c>wire_server_005718_3_p17179.bin</c>, the server half of a
/// socket the client had dialed and identified with <c>04</c>, and the client half of that socket
/// contains nothing but its greeting and a Java stream header.
/// </para>
/// <para>
/// So the advertised host and port are an <em>identity</em> the listener registration is keyed by - the
/// same pair appears in the locator, in the metadata, and in the session id a push arrives with
/// (<c>&lt;session&gt;+&lt;listenerId&gt;</c> in <c>wire_server_005718_3_p17179.bin</c>) - and nothing
/// more. The listener id is what really binds the control channel, the callback sockets and the
/// registration together: both captured socket greetings carry exactly the <c>listenerId</c> of the
/// <c>addListener</c> metadata. Consequence for the bridge: no port forwarding, no NAT traversal and no
/// public address, in a lobby session or in a game session, because XMage never dials back.
/// </para>
/// <para>
/// Ported from <c>scratch/xmage-bridge/xmage-rust</c> (<c>src/wire.rs</c>, <c>src/client.rs</c>), MIT,
/// attribution kept in <c>TCGEngine.XMage.csproj</c>.
/// </para>
/// </remarks>
public sealed partial class BisocketConnection : IDisposable
{
    /// <summary>
    /// The five ids one session keeps apart. Every one of them is visible in the capture, and mixing
    /// two of them is invisible right up to the moment callbacks or renewals stop working:
    /// <list type="bullet">
    ///   <item><c>Invoker</c> - the remoting connection's session id, echoed back by the server in its
    ///   <c>$PING$</c> answer and carried by every <c>$PING$</c> and <c>$DISCONNECT$</c>
    ///   (<c>93765214-e609-47ba-9ec3-f6fc6239bad9</c> in the capture);</item>
    ///   <item><c>Rpc</c> - the session id the game calls are tagged with
    ///   (<c>58ff8ace-49f7-41ea-934a-139c003f87b7</c>);</item>
    ///   <item><c>Session</c> - the id XMage's game layer keys a player by: <c>connectUser</c>'s third
    ///   parameter, the callback registration, the answer of <c>ping</c>, and the first half of a push's
    ///   session id (<c>1f46c16d-e90f-4eb4-8663-615e59c6e0ac</c>);</item>
    ///   <item><c>Lease</c> - the lease pinger's id, so a renewal can be told from the first lease;</item>
    ///   <item><c>Listener</c> - the callback listener, and the identity on the <c>02</c>/<c>04</c>
    ///   socket greetings (<c>8f718e05-e7e0-40eb-9d73-8248810e8aa8</c>).</item>
    /// </list>
    /// </summary>
    private readonly record struct Ids(string Invoker, string Rpc, string Session, string Lease, string Listener);

    private readonly XmageConnectionOptions _options;
    private readonly Ids _ids;
    private readonly IPEndPoint _invokerEndpoint;
    private readonly RemotingChannel _invoker;
    private readonly RemotingChannel _control;
    private readonly object _invokerLock;
    private readonly object _callbackLock = new();
    private readonly List<(RemotingChannel Channel, Thread Reader)> _callbackChannels = new();
    private Thread? _controlReader;

    /// <summary>
    /// Pushed callbacks. Unbounded on purpose: the alternative - a bounded queue whose producer blocks -
    /// would let a bridge that stopped pumping stall a callback socket and then look like a protocol
    /// failure. A lobby visit produced one push in the capture, and a table produces a bounded burst per
    /// game event, so this grows only if the bridge stops reading, which is a bug to fix rather than a
    /// queue to size.
    /// </summary>
    private readonly BlockingCollection<XmageCallback> _callbacks = new();

    private readonly Thread _leaseThread;
    private readonly CancellationTokenSource _shutdown = new();
    private IPEndPoint _secondaryEndpoint;

    /// <summary>How many callback sockets the server has asked for and this client has opened. Read by the live gate as the proof that the push channel is live.</summary>
    private int _callbackSocketsOpened;

    /// <summary>The identity string the login used, reused for <c>connectSetUserData</c> so the server sees one client on both calls.</summary>
    private string? _clientIdentity;

    private int _disposed;
    private Exception? _fault;

    private BisocketConnection(
        XmageConnectionOptions options,
        Ids ids,
        IPEndPoint invokerEndpoint,
        IPEndPoint secondaryEndpoint,
        RemotingChannel invoker,
        RemotingChannel control,
        object invokerLock,
        long leasePeriodMillis)
    {
        _options = options;
        _ids = ids;
        _invokerEndpoint = invokerEndpoint;
        _secondaryEndpoint = secondaryEndpoint;
        _invoker = invoker;
        _control = control;
        _invokerLock = invokerLock;
        LeasePeriodMillis = leasePeriodMillis;
        var local = control.LocalEndpoint ?? throw new XmageProtocolException(
            $"the control socket to {secondaryEndpoint} has no local endpoint, so this client cannot name its callback address");
        CallbackHost = local.Address.ToString();
        CallbackPort = local.Port;
        _leaseThread = new Thread(LeaseLoop) { IsBackground = true, Name = "xmage-bisocket-lease" };
    }

    /// <summary>The remoting connection's session id, carried by <c>$PING$</c> and <c>$DISCONNECT$</c>.</summary>
    public string InvokerId => _ids.Invoker;

    /// <summary>The session id the game calls are tagged with. Distinct from <see cref="SessionId"/>, as the capture shows.</summary>
    public string RpcId => _ids.Rpc;

    /// <summary>The XMage session id: what a guest <c>connectUser</c> logs in under and what <c>ping</c> answers about.</summary>
    public string SessionId => _ids.Session;

    /// <summary>The lease pinger id.</summary>
    public string LeaseId => _ids.Lease;

    /// <summary>The callback listener id, written on every control and callback socket greeting.</summary>
    public string ListenerId => _ids.Listener;

    /// <summary>How long the server grants the connection lease, in milliseconds - 12000 on beta.xmage.today.</summary>
    public long LeasePeriodMillis { get; }

    /// <summary>The host this client advertised as its callback server: the local address of the control socket. Never dialed by the server; see the type remarks.</summary>
    public string CallbackHost { get; }

    /// <summary>The port of that advertisement: the ephemeral local port the control socket was given.</summary>
    public int CallbackPort { get; }

    /// <summary>The invoker endpoint, as resolved and dialed.</summary>
    public IPEndPoint InvokerEndpoint => _invokerEndpoint;

    /// <summary>The secondary endpoint the server named, which carries the control channel and every callback socket.</summary>
    public IPEndPoint SecondaryEndpoint => _secondaryEndpoint;

    /// <summary>
    /// How many callback sockets this session has opened so far - that is, how many times the server wrote
    /// <c>04</c> on the control channel and this client answered by dialing the secondary port again.
    /// Zero means the server had nothing to push, not that the channel is broken; a number above zero is
    /// the live proof that the callback direction works even though the address this client advertises is
    /// a private one.
    /// </summary>
    public int CallbackSocketsOpened => Volatile.Read(ref _callbackSocketsOpened);

    /// <summary>The first error a background thread met, if any. A bridge checks this to tell "the session ended" from "we were wrong".</summary>
    public Exception? Fault => Volatile.Read(ref _fault);

    /// <summary>True once the session is over, by our doing or the server's.</summary>
    public bool IsClosed => Volatile.Read(ref _disposed) != 0 || _invoker.IsClosed;

    /// <summary>
    /// Connects and handshakes a live session: invoker socket, lease, secondary port, control channel,
    /// listener registration, callback session. Nothing XMage-side has been called when this returns -
    /// no user is logged in - so a caller that fails afterwards still owes the server a
    /// <see cref="Disconnect"/>.
    /// </summary>
    public static BisocketConnection Connect(string host, int port, XmageConnectionOptions? options = null)
    {
        options ??= new XmageConnectionOptions();
        var endpoint = Resolve(host, port);
        var ids = new Ids(NewId(), NewId(), NewId(), NewId(), NewId());
        var invoker = RemotingChannel.Open(
            Dial(endpoint, options.ConnectTimeout), endpoint.ToString(), RemotingSocketKind.Invoker,
            readTimeout: options.CallTimeout, limits: options.Limits);
        RemotingChannel? control = null;
        var invokerLock = new object();
        try
        {
            var leasePeriod = BeginLease(invoker, ids, invokerLock);
            var secondary = new IPEndPoint(endpoint.Address, SecondaryPort(invoker, invokerLock));

            control = RemotingChannel.Open(
                Dial(secondary, options.ConnectTimeout), secondary + "/control", RemotingSocketKind.Control,
                limits: options.Limits);
            control.WriteRaw(Bisocket.Frame(Bisocket.CreateControlSocket, ids.Listener));

            var connection = new BisocketConnection(
                options, ids, endpoint, secondary, invoker, control, invokerLock, leasePeriod);
            connection.ListenerCommand("addListener");
            connection.InitializeCallbackSession();
            connection.StartControlReader();
            connection.StartLeasePinger();
            return connection;
        }
        catch
        {
            control?.Dispose();
            invoker.Dispose();
            throw;
        }
    }

    /// <summary>
    /// One XMage game call: a <c>NameBasedInvocation</c> inside an <c>InvocationRequest</c> on subsystem
    /// <c>MAGE.INTERFACES.MAGESERVER</c>, tagged with <see cref="RpcId"/>, answered by an
    /// <c>InvocationResponse</c> whose <c>result</c> is the answer.
    /// </summary>
    /// <remarks>
    /// This is the shape of all forty-odd remote methods the reference client uses
    /// (<c>xmage-rust/src/client.rs:243-256</c>) and of messages 5 to 9 of the capture.
    /// </remarks>
    /// <exception cref="XmageRejectException">The server threw: its class and its message come through.</exception>
    /// <exception cref="XmageDisconnectedException">The session ended while the call was outstanding.</exception>
    public JavaValue Call(string method, params (JavaValue Value, string Signature)[] args)
    {
        ThrowIfFaulted();
        NoteCall(method);
        var invocation = XmageCalls.NameBased(method, args);
        lock (_invokerLock)
        {
            var response = _invoker.Request(XmageCalls.Request(
                invocation, sessionId: _ids.Rpc, subsystem: XmageCalls.MageServerSubsystem));
            return RemotingChannel.Unwrap(response, method);
        }
    }

    /// <summary>The server's own state: version, game modes, deck types. <c>getServerState</c> takes no parameters at all.</summary>
    public JavaValue GetServerState() => Call("getServerState");

    /// <summary>The main chat room id: <c>serverGetMainRoomId</c>.</summary>
    public Guid ServerGetMainRoomId() => RemotingChannel.ReadGuid(Call("serverGetMainRoomId"), "serverGetMainRoomId");

    /// <summary>Every table of a room: <c>roomGetAllTables</c>. Message 9 of the capture sent it with exactly one parameter, the room id.</summary>
    public JavaValue RoomGetAllTables(Guid roomId) => Call("roomGetAllTables", XmageCalls.UuidArgument(roomId));

    /// <summary>The lobby roster of a room: <c>roomGetUsers</c>.</summary>
    public JavaValue RoomGetUsers(Guid roomId) => Call("roomGetUsers", XmageCalls.UuidArgument(roomId));

    /// <summary>
    /// The XMage application-level keep-alive, distinct from the remoting lease: the server answers a
    /// <c>java.lang.Boolean</c> and false means the session is gone on the game side even though the
    /// socket is still open (<c>xmage-rust/src/client.rs:341-349</c>).
    /// </summary>
    public bool Ping()
    {
        var answer = Call("ping", XmageCalls.StringArgument(_ids.Session), XmageCalls.StringArgument(""));
        return RemotingChannel.ReadBoolean(answer, "ping");
    }

    /// <summary>
    /// The version this session speaks, set from the server's own answer before the login
    /// (<see cref="XmageSession.ConnectGuest"/>). Everything written after that carries it.
    /// </summary>
    public XmageWireVersion Version { get; set; } = XmageWireVersion.Newest;

    /// <summary>
    /// Logs in a guest: <c>connectUser</c> with an empty password, our session id, the restore token, the
    /// protocol version, and the client identity.
    /// </summary>
    /// <remarks>
    /// The answer is a <c>java.lang.Boolean</c> and false means declined. XMage refuses a banned name
    /// with the same words it uses for a full lobby, which is the reference client's reason for giving
    /// the callback channel a moment to deliver a notice before reporting a bare refusal
    /// (<c>xmage-rust/src/client.rs:1367-1383</c>). <see cref="TryDequeueCallback"/> is how a caller
    /// makes that same check.
    /// </remarks>
    /// <param name="restoreSessionId">
    /// The session id of an earlier line of the same user, or null for a new user. XMage then hands this line the
    /// user it still holds under that name, tables and games included (<c>Session.connectUserHandling</c>).
    /// </param>
    public bool ConnectUser(string userName, string? clientIdentity = null, string? restoreSessionId = null)
    {
        var identity = clientIdentity ?? _options.ClientIdentity ?? "TCGEngine:" + NewId();
        var answer = Call(
            "connectUser",
            XmageCalls.StringArgument(userName),
            XmageCalls.StringArgument(""),
            XmageCalls.StringArgument(_ids.Session),
            XmageCalls.StringArgument(restoreSessionId ?? ""),
            (XmageCalls.MageVersion(Version), "mage.utils.MageVersion"),
            XmageCalls.StringArgument(identity));
        _clientIdentity = identity;
        return RemotingChannel.ReadBoolean(answer, "connectUser");
    }

    /// <summary>Hands the server this client's per-user settings: <c>connectSetUserData</c>.</summary>
    public bool ConnectSetUserData(JavaValue userData, string? clientIdentity = null)
    {
        var answer = Call(
            "connectSetUserData",
            XmageCalls.StringArgument(_ids.Session),
            (userData, "mage.players.net.UserData"),
            XmageCalls.StringArgument(Version.ToString()),
            XmageCalls.StringArgument(clientIdentity ?? _clientIdentity ?? _options.ClientIdentity ?? "TCGEngine:" + NewId()));
        return RemotingChannel.ReadBoolean(answer, "connectSetUserData");
    }

    /// <summary>Joins a chat session so its messages reach the callback channel: <c>chatJoin</c>.</summary>
    public Guid ChatJoin(Guid chatId)
    {
        Call("chatJoin", XmageCalls.UuidArgument(chatId), XmageCalls.StringArgument(_ids.Session), XmageCalls.StringArgument(""));
        return chatId;
    }

    /// <summary>
    /// Runs one of the game calls built by <see cref="XmageChoices"/> - the same invoker socket, the
    /// same subsystem, no extra framing: XMage's gameplay methods are ordinary methods of the
    /// <c>MageServer</c> interface
    /// (<c>scratch/xmage-bridge/mage-src/Mage.Common/src/main/java/mage/interfaces/MageServer.java:105-127</c>),
    /// which is why the reference client sends them through the same call helper it uses for the lobby
    /// (<c>xmage-rust/src/client.rs:683-795</c>).
    /// </summary>
    public JavaValue Call(XmageGameCall call) => Call(call.Method, call.Arguments.ToArray());

    /// <summary>
    /// Starts the match of a table this client is seated at: <c>matchStart(sessionId, roomId, tableId)</c>.
    /// </summary>
    /// <remarks>
    /// This is the boundary the M2 bridge stops at on purpose
    /// (<c>src/TCGEngine.XMage.Bridge/README.md</c>, "What is not implemented"). The wiring lives here
    /// so that M3 does not have to invent it; deciding to start a match is the bridge's, not this
    /// layer's, and no caller in this repository calls it against a public server.
    /// </remarks>
    public bool MatchStart(Guid roomId, Guid tableId)
        => RemotingChannel.ReadBoolean(
            Call("matchStart", XmageCalls.StringArgument(_ids.Session),
                XmageCalls.UuidArgument(roomId), XmageCalls.UuidArgument(tableId)),
            "matchStart");

    /// <summary>
    /// Joins a running game so its pushes reach this session: <c>gameJoin(gameId, sessionId)</c>. The
    /// method answers <c>void</c> - the server's way of saying yes is that the game pushes start
    /// arriving, which is why this returns nothing rather than a misleading <c>true</c>.
    /// </summary>
    public void GameJoin(Guid gameId)
        => Call("gameJoin", XmageCalls.UuidArgument(gameId), XmageCalls.StringArgument(_ids.Session));

    /// <summary>Starts watching a game without sitting at it: <c>gameWatchStart(gameId, sessionId)</c>.</summary>
    public bool GameWatchStart(Guid gameId)
        => RemotingChannel.ReadBoolean(
            Call("gameWatchStart", XmageCalls.UuidArgument(gameId), XmageCalls.StringArgument(_ids.Session)),
            "gameWatchStart");

    /// <summary>Stops watching: <c>gameWatchStop(gameId, sessionId)</c>.</summary>
    public void GameWatchStop(Guid gameId)
        => Call("gameWatchStop", XmageCalls.UuidArgument(gameId), XmageCalls.StringArgument(_ids.Session));

    /// <summary>
    /// Leaves the match of a game: <c>matchQuit(gameId, sessionId)</c>.
    /// </summary>
    /// <remarks>
    /// NAMED AS THE SOURCE NAMES IT. There is no <c>gameLeave</c> on the wire - <c>MageServer.java</c>
    /// declares <c>matchQuit</c> for a game and <c>roomLeaveTableOrTournament</c> for a table, and
    /// inventing a <c>gameLeave</c> here would be a call the server has never heard of.
    /// </remarks>
    public void MatchQuit(Guid gameId)
        => Call("matchQuit", XmageCalls.UuidArgument(gameId), XmageCalls.StringArgument(_ids.Session));

    /// <summary>The chat session of a game, whose id every game chat line is addressed to: <c>chatFindByGame(gameId)</c>.</summary>
    public Guid ChatFindByGame(Guid gameId)
        => RemotingChannel.ReadGuid(Call("chatFindByGame", XmageCalls.UuidArgument(gameId)), "chatFindByGame");

    /// <summary>
    /// Sends one player's answer. The five <c>sendPlayer…</c> methods and <c>sendPlayerAction</c> are
    /// the whole answer surface of the protocol; see <see cref="XmageChoices"/> for which prompt takes
    /// which, and <see cref="XmageAnswer.ToArgument"/> for why the value is a boxed object.
    /// </summary>
    public void SendPlayerAnswer(Guid gameId, XmageAnswer answer)
    {
        if (answer.Kind == XmageAnswerKind.Mana)
        {
            throw new XmageProtocolException(
                "a colour answer also names the player it belongs to; send it with SendPlayerManaType");
        }

        Call(answer.Method, XmageCalls.UuidArgument(gameId), XmageCalls.StringArgument(_ids.Session), answer.ToArgument());
    }

    /// <summary>Sends a mana colour, which is the one answer that also names the player it is for.</summary>
    public void SendPlayerManaType(Guid gameId, Guid playerId, string manaTypeConstant)
        => Call(
            "sendPlayerManaType",
            XmageCalls.UuidArgument(gameId),
            XmageCalls.UuidArgument(playerId),
            XmageCalls.StringArgument(_ids.Session),
            (XmageChoices.ManaType(manaTypeConstant), XmageChoices.Signature.ManaType));

    /// <summary>Sends a player action - concede, undo, a pass shortcut - with whatever data that action takes.</summary>
    public void SendPlayerAction(XmageGameCall action)
    {
        if (action.Method != "sendPlayerAction")
        {
            throw new XmageProtocolException($"{action.Method} is not a player action");
        }

        Call(action);
    }

    /// <summary>
    /// Waits for the next push the server sent over a callback socket.
    /// </summary>
    /// <remarks>
    /// A lobby session sees little: the captured visit received exactly one push, the chat line
    /// "TCGWireProbe has joined" (<c>wire_server_005718_3_p17179.bin</c>). It is still worth pumping,
    /// because that one line is the proof that the callback channel works end to end, and a declined
    /// sign-in arrives as a <c>SHOW_USERMESSAGE</c> notice rather than as the reason for the refusal.
    /// </remarks>
    public bool TryDequeueCallback(TimeSpan timeout, out XmageCallback callback)
    {
        var taken = _callbacks.TryTake(out var item, timeout);
        callback = item!;
        return taken;
    }

    /// <summary>
    /// Renews the remoting lease now, carrying the period the server granted. The pinger calls this; a
    /// caller does not need to, and a caller that does should know why the period it renews with is the
    /// server's number and not a local guess.
    /// </summary>
    public void RenewLease() => RenewLease(_invoker, _ids, _invokerLock, LeasePeriodMillis);

    /// <summary>
    /// Ends the session the way the capture ends it: unregister the callback listener, then close the
    /// lease, then let the sockets go. Every step is best-effort - a server that is already gone cannot
    /// be offended twice - and the method is safe to call more than once.
    /// </summary>
    public void Disconnect() => Close(unregister: true);

    /// <summary>The goodbye, with or without <c>removeListener</c> (see <see cref="LeaveKeepingSeat"/>).</summary>
    private void Close(bool unregister)
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        // The pinger is asked to stop and is then LEFT ALONE, deliberately. The earlier shape of this
        // method used a System.Threading.Timer and called Timer.Dispose(), whose parameterless overload
        // waits for the running callback - and a renewal that fails calls back into shutdown, so the
        // thread disposing the timer was the thread the timer was waiting for. That deadlocked the
        // goodbye on a live server, against beta.xmage.today, on 2026-12-11: the session was left open
        // and $DISCONNECT$ was never written. A background thread watching a cancellation event has no
        // such rendezvous: stopping is setting the event, and closing the sockets below is what releases
        // a renewal that is mid-read.
        _shutdown.Cancel();

        try
        {
            if (unregister) ListenerCommand("removeListener");
        }
        catch (XmageException)
        {
            // The listener goes with the session; failing to unregister is not worth a second failure.
        }

        try
        {
            lock (_invokerLock)
            {
                var response = _invoker.Request(XmageCalls.Request(
                    JavaValue.Text(XmageCalls.DisconnectCommand), sessionId: _ids.Invoker));
                // Unwrapped for its exception flag only. What follows it on the wire is the remoting's
                // own `77 02 FE FE` - the server saying the stream is finished - and it is not read,
                // because there is nothing left to ask for. See RemotingChannel.ReadMessage.
                RemotingChannel.Unwrap(response, XmageCalls.DisconnectCommand);
            }
        }
        catch (XmageException)
        {
            // Same reason: a server that already closed has nothing left to agree with.
        }

        DisposeChannels();
        _callbacks.CompleteAdding();
    }

    /// <summary>
    /// Ends the session if it is still live. Never throws.
    /// </summary>
    public void Dispose() => Disconnect();

    // ---- handshake steps ------------------------------------------------

    /// <summary>
    /// The first <c>$PING$</c>: opens the connection lease and reads the period the server grants.
    /// </summary>
    /// <remarks>
    /// Evidence for every field: message 0 of the client capture (<c>timeStamp</c>,
    /// <c>leasePingerId</c>, <c>timeout=8000</c> as text, all three in a <c>HashMap</c>, plus an empty
    /// <c>returnPayload</c>) and reply 0 of the server capture, whose nested payload carries
    /// <c>clientLeasePeriod</c> as a boxed <c>java.lang.Long</c> of 12000. The timeout is a string
    /// because the server reads it as one. The empty <c>returnPayload</c> is written as a map and not as
    /// null because that is what the capture does here, while <c>$DISCONNECT$</c> - the other command
    /// with no invocation - leaves it null (message 11): the two are different requests and the writer
    /// keeps them so.
    /// </remarks>
    private static long BeginLease(RemotingChannel invoker, Ids ids, object gate)
    {
        var request = XmageCalls.Request(
            JavaValue.Text(XmageCalls.PingCommand),
            requestPayload: XmageCalls.HashMap(
                ("timeStamp", JavaValue.Text(NowMillis())),
                ("leasePingerId", JavaValue.Text(ids.Lease)),
                ("timeout", JavaValue.Text("8000"))),
            returnPayload: XmageCalls.HashMap(),
            sessionId: ids.Invoker);

        JavaValue lease;
        lock (gate)
        {
            lease = RemotingChannel.Unwrap(invoker.Request(request), "$PING$ lease");
        }

        var answer = RemotingChannel.Unwrap(lease, "$PING$ lease");
        if (!RemotingChannel.ReadBoolean(answer, "$PING$ lease"))
        {
            throw new XmageRejectException("java.lang.IllegalStateException", "the XMage server refused the remoting lease");
        }

        if (lease is not JavaObject envelope
            || !envelope.TryField("payload", out var payloadValue)
            || payloadValue is not JavaObject payload
            || !payload.TryMapValue("clientLeasePeriod", out var period))
        {
            throw new XmageProtocolException("the XMage lease answer carries no clientLeasePeriod");
        }

        // The period arrives boxed (`java.lang.Long` under `java.lang.Number`, whose only content is the
        // long), which is the one place in the lease answer a reader has to unwrap rather than read.
        var millis = period is JavaObject boxed ? boxed.IntegerField("value") : period.AsInteger();
        if (millis < 100)
        {
            throw new XmageProtocolException($"XMage granted a lease of {millis} ms, too short to renew reliably");
        }

        return millis;
    }

    /// <summary>
    /// The port the control channel and the callback sockets live on, read out of the server's
    /// <c>getSecondaryInvokerLocator</c> answer.
    /// </summary>
    /// <remarks>
    /// Refusing to guess is the point. The locator also names a host, and the reference client
    /// deliberately ignores it and keeps the address it dialed, so a server behind a translating
    /// firewall still works (<c>xmage-rust/src/client.rs:1352-1353</c>: "Use the connected server's IP
    /// with its advertised secondary port so NAT works"). The capture's locator names
    /// <c>beta.xmage.today:17179</c> with an empty protocol and an <c>originalURL</c> of
    /// <c>null://beta.xmage.today:17179/?</c> - the protocol field is not even set, which is a further
    /// reason not to build an address out of it.
    /// </remarks>
    private static int SecondaryPort(RemotingChannel invoker, object gate)
    {
        JavaValue locator;
        lock (gate)
        {
            locator = RemotingChannel.Unwrap(
                invoker.Request(XmageCalls.Request(XmageCalls.Internal("getSecondaryInvokerLocator"))),
                "getSecondaryInvokerLocator");
        }

        if (locator is not JavaObject cls || cls.ClassName != "org.jboss.remoting.InvokerLocator")
        {
            throw new XmageProtocolException($"expected the Bisocket secondary locator, got {locator.ClassName}");
        }

        var port = cls.IntegerField("port");
        if (port is <= 0 or > ushort.MaxValue)
        {
            throw new XmageProtocolException($"the XMage secondary locator names port {port}, which is not usable");
        }

        return (int)port;
    }

    /// <summary>
    /// <c>addListener</c> and <c>removeListener</c>: the remoting-internal call that registers or
    /// forgets this client as the session's callback server.
    /// </summary>
    /// <remarks>
    /// The request carries a locator AND a metadata map; the locator's own <c>parameters</c> hold the
    /// four callback keys without a listener id, the metadata holds them with it (messages 3 and 10 of
    /// the capture, and <c>xmage-rust/src/jwrite.rs:468-508</c>). The session id is the game
    /// <see cref="SessionId"/> and not the remoting <see cref="InvokerId"/>; turning those two round is
    /// a registration the server accepts and never uses.
    /// </remarks>
    private void ListenerCommand(string command)
    {
        var request = XmageCalls.Request(
            XmageCalls.Internal(command),
            locator: XmageCalls.CallbackLocator(CallbackHost, CallbackPort),
            requestPayload: XmageCalls.CallbackMetadata(CallbackHost, CallbackPort, ListenerId),
            sessionId: _ids.Session,
            subsystem: XmageCalls.CallbackSubsystem);
        lock (_invokerLock)
        {
            RemotingChannel.Unwrap(_invoker.Request(request), command);
        }
    }

    /// <summary>Opens the callback session that belongs to the listener just registered: an empty request on subsystem <c>CALLBACK</c>.</summary>
    private void InitializeCallbackSession()
    {
        var request = XmageCalls.Request(arg: null, sessionId: _ids.Session, subsystem: XmageCalls.CallbackSubsystem);
        lock (_invokerLock)
        {
            RemotingChannel.Unwrap(_invoker.Request(request), "callback session");
        }
    }

    private static void RenewLease(RemotingChannel invoker, Ids ids, object gate, long leasePeriodMillis)
    {
        var holders = XmageCalls.HashMap((ids.Session, XmageCalls.ClientHolder(ids.Session, leasePeriodMillis)));
        var request = XmageCalls.Request(
            JavaValue.Text(XmageCalls.PingCommand),
            requestPayload: XmageCalls.HashMap(
                ("ClientHolderKey", holders),
                ("leasePingerId", JavaValue.Text(ids.Lease)),
                ("timeStamp", JavaValue.Text(NowMillis()))),
            sessionId: ids.Invoker);
        lock (gate)
        {
            // A renewal is the first $PING$ all over again, nested response and all
            // (xmage-rust/src/client.rs:157-181, and XmageJavaStreamTests.NestedResponseCarriesTheLeasePeriod).
            var lease = RemotingChannel.Unwrap(invoker.Request(request), "$PING$ renewal");
            var inner = RemotingChannel.Unwrap(lease, "$PING$ renewal");
            if (!RemotingChannel.ReadBoolean(inner, "$PING$ renewal"))
            {
                throw new XmageDisconnectedException("the XMage server refused the lease renewal, so the session is gone");
            }
        }
    }

    // ---- background readers ---------------------------------------------

    /// <summary>Reads the control channel until it stops: <c>01</c> is a ping and is ignored, <c>04</c> asks for a new callback socket, anything else is a protocol error.</summary>
    private void StartControlReader()
    {
        _controlReader = new Thread(ControlLoop) { IsBackground = true, Name = "xmage-bisocket-control" };
        _controlReader.Start(_control);
    }

    private void ControlLoop(object? state)
    {
        var control = (RemotingChannel)state!;
        try
        {
            while (!_shutdown.IsCancellationRequested && Volatile.Read(ref _disposed) == 0)
            {
                // Polling, not blocking: Disconnect joins this thread before it closes anything, and a
                // thread parked in a read the server never answers would never get to notice. See
                // RemotingChannel.IdlePollWindow.
                if (!control.TryReadControlByte(out var command)) continue;
                if (command == Bisocket.Ping) continue;
                if (command != Bisocket.CreateCallbackSocket)
                {
                    throw new XmageProtocolException(
                        $"unexpected Bisocket control command {command} on {_secondaryEndpoint}");
                }

                OpenCallbackSocket();
            }
        }
        catch (XmageDisconnectedException) when (Volatile.Read(ref _disposed) != 0 || _shutdown.IsCancellationRequested)
        {
            // We closed the socket to stop this loop: the plan working, not a failure.
        }
        catch (Exception error)
        {
            RecordFault(error);
        }
    }

    /// <summary>
    /// Answers one <c>04</c> command by dialing the secondary port again, identifying the new socket
    /// with <c>04 &lt;listenerId&gt;</c>, and reading pushes off it until the server retires it.
    /// </summary>
    /// <remarks>
    /// The ceiling is kept because the reference keeps it: past eight simultaneous callback sockets a
    /// session is broken rather than merely slower, and failing says so
    /// (<c>xmage-rust/src/wire.rs:280-284</c>). Finished sockets are pruned first, since JBoss hands a
    /// callback connection out per push and retires idle ones.
    /// </remarks>
    private void OpenCallbackSocket()
    {
        RemotingChannel channel;
        lock (_callbackLock)
        {
            _callbackChannels.RemoveAll(open => open.Channel.IsClosed);
            if (_callbackChannels.Count >= _options.MaxCallbackSockets)
            {
                throw new XmageProtocolException(
                    $"XMage asked for more than {_options.MaxCallbackSockets} callback sockets on {_secondaryEndpoint}");
            }

            // The order of these three lines is the capture's, and getting it wrong is invisible until a
            // server pushes something. wire_client_005718_3_p17179.bin is 43 bytes: `04`, the two-byte
            // length, the 36-character listener id, and only then AC ED 00 05. The server's callback
            // connector reads that id with readUTF before the remoting layer is handed the socket at all,
            // so a header written first is read as a 44 269-byte string: the greeting never finishes, no
            // push ever arrives, and from this side the socket looks perfectly open. The M1b live check
            // could only count the socket, so it could not see the order - a server that actually pushed
            // can, which is what the M2 bridge tests do with their stand-in server.
            channel = RemotingChannel.Open(
                Dial(_secondaryEndpoint, _options.ConnectTimeout), _secondaryEndpoint + "/callback",
                RemotingSocketKind.Callback, limits: _options.Limits, writeStreamHeader: false);
            channel.WriteRaw(Bisocket.Frame(Bisocket.CreateCallbackSocket, ListenerId));
            channel.WriteStreamHeader();
            Interlocked.Increment(ref _callbackSocketsOpened);
            var reader = new Thread(CallbackLoop) { IsBackground = true, Name = "xmage-bisocket-callback" };
            reader.Start(channel);
            _callbackChannels.Add((channel, reader));
        }
    }

    private void CallbackLoop(object? state)
    {
        var channel = (RemotingChannel)state!;
        try
        {
            while (!_shutdown.IsCancellationRequested && Volatile.Read(ref _disposed) == 0)
            {
                if (!channel.TryReadMessage(out var message)) continue;
                var callback = XmageCallbacks.Read(message);
                _callbacks.Add(callback);

                // Answering is the transport's business and depends on how the request was wrapped
                // (xmage-rust/src/wire.rs:333-342): a one-way invocation is never answered - the
                // captured push was one, which is why the client half of that socket holds no reply -
                // a request whose payload says oneway=true gets the version byte alone, and anything
                // else gets an InvocationResponse so the server's callback handler can finish.
                if (callback.OnewayInvocation) continue;
                if (callback.OnewayPayload) channel.WriteVersionByte(JavaStreamWriter.RemotingVersion);
                else channel.WriteMessage(XmageCalls.Response(callback.SessionId));
            }
        }
        catch (XmageDisconnectedException) when (Volatile.Read(ref _disposed) != 0 || _shutdown.IsCancellationRequested)
        {
            // Our own shutdown.
        }
        catch (XmageDisconnectedException)
        {
            // An EOF or a reset on a callback socket is normal: JBoss evicts an idle pooled connection
            // rather than waiting for one that will never come back (xmage-rust/src/wire.rs:289-300).
            // The control channel stays open and asks for another socket when it next has something to
            // send, so this thread simply retires its own socket.
        }
        catch (Exception error)
        {
            RecordFault(error);
        }
        finally
        {
            channel.Dispose();
        }
    }

    /// <summary>
    /// Keeps the remoting lease alive until the session is over. Half the granted period is what JBoss's
    /// own pinger renews at; the reference client caps that at 2.5 seconds
    /// (<c>xmage-rust/src/client.rs:377</c>) and that is the rate this server has seen from a working
    /// client, so it stays the default.
    /// </summary>
    private void StartLeasePinger()
    {
        var half = TimeSpan.FromMilliseconds(Math.Clamp(LeasePeriodMillis / 2, 50, 2_500));
        _renewInterval = _options.LeaseRenewInterval ?? half;
        _leaseThread.Start();
    }

    private TimeSpan _renewInterval = TimeSpan.FromSeconds(2.5);

    /// <summary>The pinger's loop: renew, wait out the interval or the shutdown, repeat until either ends.</summary>
    private void LeaseLoop()
    {
        while (!_shutdown.IsCancellationRequested && Volatile.Read(ref _disposed) == 0)
        {
            if (_shutdown.Token.WaitHandle.WaitOne(_renewInterval)) return;
            if (Volatile.Read(ref _disposed) != 0) return;
            try
            {
                RenewLease(_invoker, _ids, _invokerLock, LeasePeriodMillis);
            }
            catch (Exception error)
            {
                // A refused or unanswered renewal means the server has forgotten this connection, so the
                // session is over. The reason is recorded for whoever reads it, and the sockets are
                // closed - but the bookkeeping of Disconnect() is deliberately NOT run from here: this
                // thread is the one Disconnect is waiting on, and the deadlock that ordering once caused
                // is documented above.
                if (Volatile.Read(ref _disposed) != 0) return;
                RecordFault(error);
                DisposeChannels();
                return;
            }
        }
    }

    private void RecordFault(Exception error) => Interlocked.CompareExchange(ref _fault, error, null);

    private void ThrowIfFaulted()
    {
        if (Fault is { } fault) throw new XmageProtocolException($"the XMage session already failed: {fault.Message}", fault);
    }

    /// <summary>
    /// Lets the reader threads finish, then closes the sockets - in that order, and never waiting longer
    /// than the poll window plus a margin.
    /// </summary>
    /// <remarks>
    /// The order is the whole point. <c>Socket.Dispose</c> waits for the operations already started on
    /// that socket, so closing a channel under a reader that is blocked in it hangs the goodbye forever;
    /// that is exactly what happened against beta.xmage.today on 2026-12-11, after <c>$DISCONNECT$</c> had
    /// already been written, and it is why the readers poll (<see cref="RemotingChannel.IdlePollWindow"/>)
    /// and why the join here has a deadline. If a reader somehow misses it, the close moves to a
    /// background thread rather than holding the caller: an XMage session that leaks one socket on the way
    /// out is survivable, a bridge that cannot leave a table is not.
    /// </remarks>
    private void DisposeChannels()
    {
        JoinQuietly(_controlReader);

        // The pinger too: a renewal in flight holds a read on the invoker socket, and closing that socket
        // underneath it would make the goodbye wait for the renewal's own eight-second deadline instead of
        // the half-second it normally takes.
        JoinQuietly(_leaseThread);
        (RemotingChannel Channel, Thread Reader)[] callbacks;
        lock (_callbackLock)
        {
            callbacks = _callbackChannels.ToArray();
        }

        foreach (var (_, reader) in callbacks) JoinQuietly(reader);

        if (_leaseThread.IsAlive || callbacks.Any(entry => entry.Reader.IsAlive) || _controlReader is { IsAlive: true })
        {
            ThreadPool.QueueUserWorkItem(_ => CloseChannels());
            return;
        }

        CloseChannels();
    }

    private static void JoinQuietly(Thread? thread)
    {
        if (thread is null || thread == Thread.CurrentThread) return;
        try
        {
            thread.Join(TimeSpan.FromSeconds(2));
        }
        catch (Exception)
        {
            // A thread that will not be joined is reported by the fault it left behind, not by this one.
        }
    }

    private void CloseChannels()
    {
        lock (_callbackLock)
        {
            foreach (var (channel, _) in _callbackChannels) channel.Dispose();
            _callbackChannels.Clear();
        }

        _control.Dispose();
        _invoker.Dispose();
    }

    // ---- sockets ---------------------------------------------------------

    /// <summary>
    /// Resolves a server name to the IPv4 endpoint to dial.
    /// </summary>
    /// <remarks>
    /// IPv4 only, like the reference (<c>xmage-rust/src/client.rs:1341-1345</c>): the callback locator
    /// this client builds from the socket's local endpoint holds one address and the reference refuses
    /// anything but IPv4 (<c>jwrite.rs:449-453</c>), so a dual-stack host would otherwise make the
    /// advertised identity depend on which record DNS happened to answer with first.
    /// </remarks>
    public static IPEndPoint Resolve(string host, int port)
    {
        if (port is <= 0 or > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(port), $"an XMage invoker port reads 1-65535, got {port}");
        }

        if (IPAddress.TryParse(host, out var literal))
        {
            if (literal.AddressFamily != AddressFamily.InterNetwork)
            {
                throw new XmageProtocolException($"XMage is dialed over IPv4, and '{host}' is not an IPv4 address");
            }

            return new IPEndPoint(literal, port);
        }

        IPAddress[] addresses;
        try
        {
            addresses = Dns.GetHostAddresses(host);
        }
        catch (SocketException error)
        {
            throw new XmageProtocolException($"cannot resolve the XMage server '{host}': {error.Message}", error);
        }

        var v4 = Array.Find(addresses, address => address.AddressFamily == AddressFamily.InterNetwork)
            ?? throw new XmageProtocolException($"the XMage server '{host}' has no IPv4 address");
        return new IPEndPoint(v4, port);
    }

    /// <summary>
    /// Connects one socket of the session with a bounded connect, <c>TCP_NODELAY</c> on, and bounded
    /// reads and writes.
    /// </summary>
    /// <remarks>
    /// The write bound is the part an implementer forgets. A read that never answers is visible as a
    /// timeout; a write to a peer that stopped reading simply parks the thread with no error at all, and
    /// in this protocol the writes are small, so a stall there means the connection is gone. Both bounds
    /// are set to the connect timeout, which is the one number the caller configured for "how long a
    /// stalled XMage server may take"; a socket that has to wait longer than that to hand over a
    /// two-kilobyte call is not going to answer either.
    /// </remarks>
    private static TcpClient Dial(IPEndPoint endpoint, TimeSpan timeout)
    {
        var socket = new TcpClient(AddressFamily.InterNetwork)
        {
            NoDelay = true,
            SendTimeout = (int)Math.Ceiling(timeout.TotalMilliseconds),
        };
        try
        {
            var connecting = socket.ConnectAsync(endpoint.Address, endpoint.Port);
            if (!connecting.Wait(timeout))
            {
                throw new XmageProtocolException(
                    $"connecting to the XMage server at {endpoint} took longer than {timeout.TotalSeconds:0.#} s");
            }

            return socket;
        }
        catch (Exception error)
        {
            socket.Dispose();
            if (error is XmageException) throw;
            var inner = error is AggregateException aggregate ? aggregate.InnerException ?? error : error;
            throw new XmageProtocolException($"cannot reach the XMage server at {endpoint}: {inner.Message}", inner);
        }
    }

    private static string NewId() => Guid.NewGuid().ToString();

    private static string NowMillis() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
}
