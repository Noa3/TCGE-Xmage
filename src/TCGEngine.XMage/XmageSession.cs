namespace TCGEngine.XMage;

/// <summary>
/// A logged-in XMage guest, used for one lobby visit: read the server state, the room, the tables and
/// the players, and leave.
/// </summary>
/// <remarks>
/// <para>
/// WHAT THIS IS FOR. The bridge's lobby half needs exactly this sequence and nothing more, so the
/// sequence lives here, in the order the capture proves a server accepts it, and everything that would
/// need a table - joining, seating, decks, gameplay - stays out. A type that stops at the lobby is also
/// what lets the live gate be honest about how little it writes to a public server: a guest login, four
/// read-only calls, and a goodbye.
/// </para>
/// <para>
/// THE ORDER OF THE CALLS IS NOT INTERCHANGEABLE. Messages 5 to 9 of
/// <c>tests/fixtures/xmage/2026-12-11-beta/wire_client_005718_1_p17171.bin</c> are, in this order,
/// <c>connectUser</c>, <c>getServerState</c>, <c>connectSetUserData</c>, <c>serverGetMainRoomId</c> and
/// the first table list, and the reference client performs the same sequence
/// (<c>scratch/xmage-bridge/xmage-rust/src/client.rs:258-299</c>, then <c>:318-321</c>). It matters in
/// two places: the state comes first, because <c>connectUser</c> has to carry the server's own version and
/// <c>getServerState</c> is the one call that answers without a login and to every version
/// (<c>MageServerImpl.getServerState</c>: "must work without auth and with diff versions"), and
/// <c>serverGetMainRoomId</c> comes after <c>connectSetUserData</c>, since that is what the reference does and
/// what the server saw.
/// </para>
/// </remarks>
public sealed partial class XmageSession : IDisposable
{
    private static readonly TimeSpan RejectionNoticeWindow = TimeSpan.FromMilliseconds(700);

    private readonly BisocketConnection _connection;
    private int _closed;

    private XmageSession(BisocketConnection connection, string guestName, XmageServerState serverState, Guid mainRoomId)
    {
        _connection = connection;
        GuestName = guestName;
        ServerState = serverState;
        MainRoomId = mainRoomId;
    }

    /// <summary>The protocol version this session speaks, which is the server's own.</summary>
    public XmageWireVersion Version => _connection.Version;

    /// <summary>The guest name the server accepted.</summary>
    public string GuestName { get; }

    /// <summary>The server's state as read during the login, version included.</summary>
    public XmageServerState ServerState { get; }

    /// <summary>The main room, which every lobby call in XMage is about.</summary>
    public Guid MainRoomId { get; }

    /// <summary>The XMage session id the server knows this player by.</summary>
    public string SessionId => _connection.SessionId;

    /// <summary>The transport underneath, for a caller that needs a call this lobby type does not offer.</summary>
    public BisocketConnection Connection => _connection;

    /// <summary>The callback address this client advertised, as <c>host:port</c>. Read-only evidence for the operator: it is the local end of the control socket, and the server never dials it.</summary>
    public string CallbackAddress => $"{_connection.CallbackHost}:{_connection.CallbackPort}";

    /// <summary>True once <see cref="Disconnect"/> ran.</summary>
    public bool IsClosed => Volatile.Read(ref _closed) != 0 || _connection.IsClosed;

    /// <summary>
    /// Connects as a guest and reads what a lobby screen needs: the handshake, the server state with the
    /// version to speak, the login, the user data and the main room id.
    /// </summary>
    /// <remarks>
    /// A guest logs in with an empty password. That is not a secret worth warning about; what the plan
    /// warns about is an ACCOUNT login, whose password XMage sends in clear text
    /// (<c>execplan/xmage-bridge.md</c>: "XMage sends passwords and reset codes in plain text"), and that
    /// is deliberately not on this type.
    /// </remarks>
    /// <exception cref="ArgumentException">The guest name is not one XMage would accept.</exception>
    /// <exception cref="XmageRejectException">The server refused the login, with its own words when it sent any.</exception>
    /// <exception cref="XmageVersionMismatchException">The server's version is one this layer cannot speak.</exception>
    /// <param name="restoreSessionId">The <see cref="SessionId"/> of an earlier line of this guest, to get back what XMage still holds for it.</param>
    public static XmageSession ConnectGuest(string host, int port, string guestName, XmageConnectionOptions? options = null,
        string? restoreSessionId = null)
    {
        ValidateGuest(guestName);
        var connection = BisocketConnection.Connect(host, port, options);
        try
        {
            var serverState = XmageLobby.ReadServerState(connection.GetServerState());
            connection.Version = serverState.RequireVersion();
            if (!connection.ConnectUser(guestName, restoreSessionId: restoreSessionId))
            {
                throw Refusal(connection, "XMage declined the guest sign-in");
            }

            Guid mainRoom;
            try
            {
                if (!connection.ConnectSetUserData(XmageCalls.GuestUserData(connection.Version)))
                {
                    throw Refusal(connection, "XMage declined the session preferences");
                }

                mainRoom = connection.ServerGetMainRoomId();
            }
            catch (XmageException error) when (connection.Version.IsUntested)
            {
                // The settings are the first object of XMage's own classes the server has to read. A release newer
                // than this build that fails here has changed a class, and the version is what the player can act on.
                throw new XmageVersionMismatchException(serverState.ProtocolVersion, error);
            }

            return new XmageSession(connection, guestName, serverState, mainRoom);
        }
        catch
        {
            connection.Disconnect();
            throw;
        }
    }

    /// <summary>The tables of the main room: <c>roomGetAllTables</c>.</summary>
    public IReadOnlyList<XmageTable> ListTables() => XmageLobby.ReadTables(_connection.RoomGetAllTables(MainRoomId));

    /// <summary>The players of the main room: <c>roomGetUsers</c>. The room's game counters are on <see cref="ReadRoster"/>.</summary>
    public IReadOnlyList<XmageRoomUser> ListUsers() => ReadRoster().Users;

    /// <summary>The players of the main room together with what the server says about its own load.</summary>
    public XmageRoomRoster ReadRoster() => XmageLobby.ReadRoster(_connection.RoomGetUsers(MainRoomId));

    /// <summary>
    /// The application-level keep-alive, whose <c>false</c> answer means the server has already forgotten
    /// this session.
    /// </summary>
    public bool Ping() => _connection.Ping();

    /// <summary>
    /// Waits for any push the server sent over a callback socket.
    /// </summary>
    /// <remarks>
    /// Pumping is how a bridge proves its callback channel works: the one push a guest lobby reliably
    /// produces is the room's "X has joined" line, and the reference client uses the same window to catch
    /// a refusal notice after a declined call (<c>xmage-rust/src/client.rs:1367-1383</c>).
    /// </remarks>
    public bool TryDequeueCallback(TimeSpan timeout, out XmageCallback callback)
        => _connection.TryDequeueCallback(timeout, out callback);

    /// <summary>Waits for the next chat line, skipping a push that is not one.</summary>
    public bool TryDequeueChatMessage(TimeSpan timeout, out XmageChatMessage message)
    {
        var deadline = DateTime.UtcNow + timeout;
        message = null!;
        while (true)
        {
            var left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero) return false;
            if (!_connection.TryDequeueCallback(left, out var callback)) return false;
            if (callback.Method != "CHATMESSAGE" || callback.Payload is null) continue;
            message = XmageLobby.ReadChatMessage(callback.Payload);
            return true;
        }
    }

    /// <summary>
    /// Leaves: unregister the listener, close the lease, drop the sockets. Idempotent, and never throws -
    /// a session that is already gone has nothing left to agree with.
    /// </summary>
    public void Disconnect()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        _connection.Disconnect();
    }

    /// <summary>Ends the session. Same as <see cref="Disconnect"/>.</summary>
    public void Dispose() => Disconnect();

    /// <summary>
    /// Refuses a guest name XMage would not accept, before the server sees it.
    /// </summary>
    /// <remarks>
    /// One to forty ASCII letters, digits and underscores - the reference client's own rule
    /// (<c>xmage-rust/src/client.rs:1394-1403</c>), which mirrors what the XMage server checks. Checking
    /// locally turns a server-side "invalid user name" round trip into an <see cref="ArgumentException"/>
    /// at the call site, which matters most for the name typed by a player.
    /// </remarks>
    public static void ValidateGuest(string guestName)
    {
        if (string.IsNullOrEmpty(guestName) || guestName.Length > 40
            || !guestName.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            throw new ArgumentException(
                "a guest name must be 1-40 ASCII letters, digits or underscores", nameof(guestName));
        }
    }

    /// <summary>
    /// Turns a declined call into the reason, if the server sent one over the callback channel inside the
    /// reference client's 700 ms window (<c>xmage-rust/src/client.rs:20,1367-1383</c>).
    /// </summary>
    private static XmageRejectException Refusal(BisocketConnection connection, string fallback)
    {
        var deadline = DateTime.UtcNow + RejectionNoticeWindow;
        while (DateTime.UtcNow < deadline)
        {
            var left = deadline - DateTime.UtcNow;
            if (!connection.TryDequeueCallback(left, out var notice)) break;
            if (notice.Method is not ("SHOW_USERMESSAGE" or "SERVER_MESSAGE") || notice.Payload is not JavaObject payload) continue;
            var words = payload.ClassName switch
            {
                // SHOW_USERMESSAGE carries a two-element list: the title and the message.
                "java.util.ArrayList" when payload.ListItems().Count() >= 2 =>
                    $"{payload.ListItems().ElementAt(0).AsText()}: {payload.ListItems().ElementAt(1).AsText()}",
                // SERVER_MESSAGE carries a ServerMessage object whose `message` field is the text.
                _ when payload.TryField("message", out var field) && field is JavaString body => body.Value,
                _ => null,
            };
            if (words is not null) return new XmageRejectException("mage.view.UserRequestMessage", words, "connectUser");
            break;
        }

        return new XmageRejectException("java.lang.IllegalStateException", fallback);
    }
}
