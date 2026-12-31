// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// One client WebSocket, and the XMage session behind it.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this emulates, and how closely.</b> The client speaks the protocol in
/// <c>src/TCGEngine.Protocol/Protocol.cs</c> and expects a server that behaves like
/// <c>src/TCGEngine.Server/WebSocketSession.cs</c>: no greeting before the handshake, the session id in
/// the welcome and every message after it checked against the connection rather than trusted, a
/// correlated answer to every request, a refusal as an <see cref="ErrorMessage"/> instead of an
/// exception, and malformed input rejected without ending the socket. This class copies that shape
/// deliberately, because a bridge that invented its own dialect would need a client change, and the
/// whole plan rests on the client not changing
/// (<c>execplan/xmage-bridge.md</c>: "the bridge must not invent a dialect of its own protocol").
/// </para>
/// <para>
/// <b>What it does not emulate.</b> Anything whose state this bridge does not have. There is no rules
/// engine here and no replay store, so a sideboard editor and the tournament/draft/replay pushes are refused in
/// words that say what is missing; returning to a seat is XMage's own (<c>BridgeSession.Return.cs</c>). A
/// refusal is a real answer; a lobby invented from a table the bridge did not get is not.
/// </para>
/// <para>
/// <b>One WebSocket, one XMage user.</b> <c>Hello</c> signs the display name in as an XMage guest, and
/// the XMage session lives and dies with the socket. XMage's own session identity is never handed to the
/// client as an id: the client's session id is this bridge's. The one place it travels is inside a return
/// ticket, which the client keeps as the secret it is (<see cref="XmageReturnTicket"/>).
/// </para>
/// </remarks>
public sealed partial class BridgeSession
{
    private readonly System.Net.WebSockets.WebSocket _socket;
    private readonly BridgeConfig _config;
    private readonly BridgeDeckCatalog _deckCatalog;
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private readonly CancellationTokenSource _closing = new();
    private readonly Dictionary<string, XmageDeck> _decks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _deckNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BridgeChat> _chats = new(StringComparer.Ordinal);
    private readonly object _state = new();

    private BridgeIdentity? _identity;
    private XmageGateway? _gateway;
    private Guid? _joined;
    private Guid? _hosted;
    private XmageDeck? _deck;
    private bool _ready;
    private bool _startingMatch;
    private LobbyView? _lobby;
    private XmageGameRoom? _game;
    private IReadOnlyList<XmageTable> _tables = Array.Empty<XmageTable>();
    private string? _lost;

    /// <summary>
    /// The computer player type this server can seat in a game (<c>COMPUTER_MAD</c>, else
    /// <c>COMPUTER_MONTE_CARLO</c>), or null when it has no game AI. Read once from the sign-in's server state.
    /// </summary>
    private string? _aiType;

    /// <summary>
    /// The bots the host set up for bot seats of the table this session created, by seat index. Not XMage
    /// state: nothing is sent until the start commits them, which is what lets the host add, remove and
    /// re-deck a bot freely - XMage cannot unseat a computer once it sits.
    /// </summary>
    private readonly SortedDictionary<int, BotDeck> _pendingBots = new();

    /// <summary>The deck chosen for each bot seat of the created table (ChooseDeck Seat / ImportDeck TargetSeat), with or without a bot set up yet.</summary>
    private readonly Dictionary<int, BotDeck> _botSeatDecks = new();

    /// <summary>
    /// The host's own bots seated at the table this session created, on a server without a game AI: each a guest
    /// XMage session of its own on a person's seat, played in-process (<see cref="XmageHostBot"/>). They belong to
    /// this connection and go when it goes.
    /// </summary>
    private readonly List<XmageHostBot> _hostBots = new();

    /// <summary>The settings of the table this session created last, for the table that follows its match (<see cref="ReopenTableAsync"/>).</summary>
    private CreateLobbyMessage? _hostedSettings;

    /// <summary>The password of the table this session created: a host bot is a non-owner and has to give it.</summary>
    private string HostedPassword => _hostedSettings?.Password ?? string.Empty;

    /// <summary>The decks of the computers XMage seated at that table, by seat index: once they sit they are pending no more.</summary>
    private readonly Dictionary<int, BotDeck> _seatedBots = new();

    /// <summary>
    /// A table whose room the client shows without a seat in it: its own before a deck took the host's seat, or the
    /// next one of the host it played with (<see cref="FollowHostAsync"/>).
    /// </summary>
    private Guid? _visited;

    /// <summary>A table this player left between two games of its match: XMage takes the goodbye only in the next game (<see cref="LeaveAsync"/>).</summary>
    private Guid? _abandoned;

    /// <summary>The table whose next game this seat has not agreed to yet (<see cref="OnSideboarding"/>).</summary>
    private Guid? _betweenGames;

    /// <summary>How many unread chat lines one room keeps, the same window the own server's chat channel keeps.</summary>
    private const int ChatHistory = 50;

    /// <summary>The longest line XMage's chat takes (the reference client refuses anything longer - <c>xmage-rust/src/client.rs:876-881</c>).</summary>
    private const int ChatLimit = 500;

    /// <summary>How often a burst of table pushes is turned into one refreshed list, so a busy room cannot make the bridge call per push.</summary>
    private static readonly TimeSpan RefreshCoalescing = TimeSpan.FromMilliseconds(300);

    public BridgeSession(System.Net.WebSockets.WebSocket socket, BridgeConfig config, BridgeDeckCatalog deckCatalog)
    {
        _socket = socket;
        _config = config;
        _deckCatalog = deckCatalog;
    }

    // ------------------------------------------------------------------ the socket

    /// <summary>
    /// Reads messages until the client goes away.
    /// </summary>
    /// <remarks>
    /// The frame handling is the real server's: no greeting before the handshake, a bound on the size of
    /// a message before it is buffered, a close frame answered with a close, and a vanished peer treated
    /// as ordinary. Copying it rather than reinventing it is the point - these are the cases where a
    /// client can tell a bridge from a server, and it must not be able to.
    /// </remarks>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);
        try
        {
            var buffer = new byte[16 * 1024];
            using var accumulated = new MemoryStream();
            while (_socket.State == WebSocketState.Open && !linked.Token.IsCancellationRequested)
            {
                accumulated.SetLength(0);
                WebSocketReceiveResult received;
                do
                {
                    received = await _socket.ReceiveAsync(buffer, linked.Token).ConfigureAwait(false);
                    if (received.MessageType == WebSocketMessageType.Close)
                    {
                        await CloseAsync("Bye.").ConfigureAwait(false);
                        return;
                    }

                    if (received.MessageType != WebSocketMessageType.Text
                        || accumulated.Length + received.Count > CardBackPixels.MaxClientMessageBytes)
                    {
                        _socket.Abort();
                        return;
                    }

                    accumulated.Write(buffer, 0, received.Count);
                }
                while (!received.EndOfMessage);

                await HandleAsync(Encoding.UTF8.GetString(accumulated.ToArray())).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Shutdown.
        }
        catch (WebSocketException)
        {
            // The peer vanished. Ordinary on a network.
        }
        finally
        {
            // The host's bots go with the host: a running game is conceded (and the others are told why), the
            // seat is released, the bot's session signs out. Nobody else is touched. The player's own seat in a
            // running game stays with XMage for the return ticket (EndXmageSide).
            ShutdownHostBots("its host left (the host's connection closed)");
            EndXmageSide();
        }
    }

    private async Task HandleAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        ClientMessage? message;
        try
        {
            message = WireProtocol.Deserialize<ClientMessage>(text);
        }
        catch (JsonException)
        {
            await Reject(null, "The message could not be parsed as JSON.").ConfigureAwait(false);
            return;
        }

        if (message is null)
        {
            await Reject(null, "The message named no known type, or carried no type field at all.")
                .ConfigureAwait(false);
            return;
        }

        // Checked, not trusted: the connection's own identity is the identity, exactly as the own server
        // does it. A client that sends somebody else's session id gets a refusal, not a seat.
        if (message is not HelloMessage && _identity is null)
        {
            await Reject(message.RequestId, "Say hello first.").ConfigureAwait(false);
            return;
        }

        if (await RefusedWhileRestoringAsync(message).ConfigureAwait(false)) return;

        if (message.SessionId.Length > 0 && _identity is { } known
            && !string.Equals(known.SessionId, message.SessionId, StringComparison.Ordinal))
        {
            await Reject(message.RequestId, "The session id does not match this connection.").ConfigureAwait(false);
            return;
        }

        try
        {
            await DispatchAsync(message).ConfigureAwait(false);
        }
        catch (XmageDisconnectedException error)
        {
            // The XMage side is gone. While the bridge restores the line the request is refused and can be made
            // again; otherwise the player is told in one sentence and the socket closes, because a lobby that keeps
            // answering from a dead session is the silent freeze this stage is judged on.
            if (_gateway is { IsRestoring: true })
                await RefuseWhileRestoringAsync(message.RequestId).ConfigureAwait(false);
            else await LostAsync(error.Message).ConfigureAwait(false);
        }
        catch (XmageRejectException error)
        {
            await Reject(message.RequestId, error.ServerMessage is { Length: > 0 } words
                ? $"{error.Call ?? "XMage"}: {words}"
                : $"XMage refused that request ({error.ServerClassName}).").ConfigureAwait(false);
        }
        catch (XmageProtocolException error)
        {
            await Reject(message.RequestId, $"The XMage server answered something this bridge cannot read: {error.Message}")
                .ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // A handler that throws is a bridge bug: it must say so and keep the socket, like the server.
            await Reject(message.RequestId, $"An unexpected bridge error occurred: {error.GetType().Name}: {error.Message}")
                .ConfigureAwait(false);
        }
    }

    // ------------------------------------------------------------------ the protocol

    private async Task DispatchAsync(ClientMessage message)
    {
        switch (message)
        {
            case HelloMessage hello:
                await HelloAsync(hello).ConfigureAwait(false);
                break;

            case ListLobbiesMessage list:
            {
                _tables = Gateway().ListTables();
                await SendAsync(new LobbyListMessage
                {
                    RequestId = list.RequestId,
                    Lobbies = Project(_tables),
                }).ConfigureAwait(false);
                break;
            }

            case CreateLobbyMessage create:
                await CreateLobbyAsync(create).ConfigureAwait(false);
                break;

            case JoinLobbyMessage join:
                await JoinLobbyAsync(join).ConfigureAwait(false);
                break;

            case LeaveLobbyMessage leave:
                await LeaveAsync(leave.RequestId).ConfigureAwait(false);
                break;

            case RefreshDeckInventoryMessage refresh:
            {
                // An empty lobby id is allowed here and in ChooseDeck, and it is the XMage shape of the
                // problem rather than a loose check: XMage needs a deck before it seats anybody, so a player
                // has to be able to look at their decks with no room to be in. A room id that is not this
                // connection's room is still refused.
                if (refresh.LobbyId.Length > 0 && !IsOurRoom(refresh.LobbyId))
                {
                    await Reject(refresh.RequestId, "You are not in that room.").ConfigureAwait(false);
                    break;
                }

                await SendAsync(DeckInventory(refresh.RequestId, refresh.LobbyId)).ConfigureAwait(false);
                break;
            }

            case ImportDeckMessage import:
                await ImportDeckAsync(import).ConfigureAwait(false);
                break;

            case ChooseDeckMessage choose:
                await ChooseDeckAsync(choose).ConfigureAwait(false);
                break;

            case SetReadyMessage ready:
                await SetReadyAsync(ready).ConfigureAwait(false);
                break;

            case SendChatMessage chat:
                await SendChatAsync(chat).ConfigureAwait(false);
                break;

            case ReadChatMessage read:
                await ReadChatAsync(read).ConfigureAwait(false);
                break;

            case ListLobbyUsersMessage users:
                await ListLobbyUsersAsync(users).ConfigureAwait(false);
                break;

            case RequestViewMessage view:
                // Two answers to "what do I have now", and which one is right depends on whether this room
                // is a table waiting or a table playing: a game gets the PlayerView XMage last pushed, a
                // lobby gets the seats. Answering a running game with the lobby would show a player a
                // waiting room while a spell sits on their stack.
                if (_game is { } room && room.LobbyId == view.LobbyId)
                {
                    await SendAsync(room.Snapshot(view.RequestId)).ConfigureAwait(false);
                    break;
                }

                await SendAsync(new LobbyStateMessage
                {
                    RequestId = view.RequestId,
                    Lobby = CurrentLobby() ?? LobbyView.Empty,
                }).ConfigureAwait(false);
                break;

            case StartMatchMessage start:
                await StartMatchAsync(start).ConfigureAwait(false);
                break;

            case SubmitActionMessage { Action: null }:
                await Reject(message.RequestId, "That request carried no action, so there was nothing to "
                    + "send to XMage.").ConfigureAwait(false);
                break;

            case SubmitActionMessage { Action: { } action }:
                await PlayAsync(message.RequestId, () => Game().Submit(action)).ConfigureAwait(false);
                break;

            case SubmitDecisionMessage answer:
                await PlayAsync(message.RequestId, () => Game().Answer(answer.DecisionId, answer.SelectedOptionIds))
                    .ConfigureAwait(false);
                break;

            case ConcedeMessage:
                await PlayAsync(message.RequestId, () => Game().Submit(new ConcedeAction())).ConfigureAwait(false);
                break;

            case RejoinLobbyMessage rejoin:
                await RejoinAsync(rejoin).ConfigureAwait(false);
                break;

            case RejoinTokenMessage token:
                await IssueTokenAsync(token).ConfigureAwait(false);
                break;

            case SetCardBackMessage or RequestCardBacksMessage:
                await Reject(message.RequestId, "Card backs are not shared at an XMage table.").ConfigureAwait(false);
                break;

            case SetSeatBotMessage bot:
                await SetSeatBotAsync(bot.RequestId, bot.LobbyId, bot.Seat, bot.IsBot).ConfigureAwait(false);
                break;

            case KickSeatMessage kick:
                await KickSeatAsync(kick).ConfigureAwait(false);
                break;

            case SetLobbyNameMessage rename:
                await Reject(rename.RequestId, "An XMage table keeps the name it was created with.").ConfigureAwait(false);
                break;

            case SaveReplayMessage:
                await Reject(message.RequestId, "This game runs on the XMage server, so there is no replay to "
                    + "save here.").ConfigureAwait(false);
                break;

            case RematchMessage again:
                await ContinueMatchAsync(again).ConfigureAwait(false);
                break;

            case RollbackMessage rollback:
                await RollbackAsync(rollback).ConfigureAwait(false);
                break;

            case HeartbeatMessage:
                break; // the bridge runs on the player's own device
            case SetReconnectPolicyMessage:
                await Reject(message.RequestId, "XMage decides how long it holds the seat of a player who lost the connection; "
                    + "there is nothing to choose at an XMage table.").ConfigureAwait(false);
                break;

            default:
                if (await DispatchMoreAsync(message).ConfigureAwait(false)) break;
                await Reject(message.RequestId,
                    $"An XMage table does not support this request ({WireName(message)}).").ConfigureAwait(false);
                break;
        }
    }

    /// <summary>The wire name of a message: its record type without the <c>Message</c> suffix, which is the same rule the converter uses.</summary>
    private static string WireName(ClientMessage message)
    {
        var name = message.GetType().Name;
        return name.EndsWith("Message", StringComparison.Ordinal) ? name[..^"Message".Length] : name;
    }

    /// <summary>Signs the client in as an XMage guest and answers with the welcome the client's screens expect.</summary>
    private async Task HelloAsync(HelloMessage hello)
    {
        if (_identity is { DisplayName: var already })
        {
            // One XMage session per socket, and a second hello would open a second one behind the first -
            // leaving a guest signed in on the XMage machine with no socket to sign it out through. Reconnect
            // means a new socket; that is also what the own server does, where a session belongs to a
            // connection.
            await Reject(hello.RequestId, $"You are already signed in as '{already}'. Disconnect first to sign in "
                + "under another name.")
                .ConfigureAwait(false);
            return;
        }

        var display = (hello.DisplayName ?? string.Empty).Trim();
        if (display.Length == 0)
        {
            await Reject(hello.RequestId, "A display name is required.").ConfigureAwait(false);
            return;
        }

        // Refused rather than ignored: a ticket is a claim to be an account, and a bridge that quietly
        // turned that claim into a guest would hand an account-only name to whoever typed it. XMage has no
        // TCGEngine accounts at all; signing into an XMage ACCOUNT is a separate decision behind a
        // plain-text warning (execplan/xmage-bridge.md, Decision Log).
        if (!string.IsNullOrEmpty(hello.AccountTicket))
        {
            await Reject(hello.RequestId, "On an XMage server you play as a guest; a TCGEngine account cannot be "
                + "used there.").ConfigureAwait(false);
            return;
        }

        // A return after the program ended: the ticket names the guest and the line XMage keeps the seat under.
        var ticket = ReturnTicketOf(hello, out var ticketRefusal);
        if (ticketRefusal is not null)
        {
            await Reject(hello.RequestId, ticketRefusal).ConfigureAwait(false);
            return;
        }

        var guest = ticket?.Guest ?? _config.GuestFor(display);
        if (guest.Length == 0)
        {
            await Reject(hello.RequestId, $"\"{display}\" has no letters, digits or underscores, and XMage stores "
                + "nothing else in a name. Choose another one.").ConfigureAwait(false);
            return;
        }

        XmageGateway gateway;
        try
        {
            // The blocking connect runs off the socket's I/O thread: it is a handshake to another
            // continent and Kestrel has other connections to serve while it is out.
            var session = await Task.Run(() => XmageLines.Open(_config, guest, ticket?.RestoreSessionId))
                .ConfigureAwait(false);
            gateway = new XmageGateway(session, _config);
        }
        catch (XmageVersionMismatchException error)
        {
            await Reject(hello.RequestId, error.ServerIsNewer
                ? $"The XMage server at {_config.XmageEndpoint} runs version {error.ServerVersion}, which is newer than "
                    + "this game. Look for a newer version of the game."
                : $"The XMage server at {_config.XmageEndpoint} runs version {error.ServerVersion}, which is too old for "
                    + "this game. Choose another server.").ConfigureAwait(false);
            return;
        }
        catch (XmageRejectException error)
        {
            // A declined guest sign-in is nearly always the name. XMage's own words, when it sent any,
            // come first; the fallback names the two reasons it has.
            await Reject(hello.RequestId, error.ServerMessage is { Length: > 0 } words
                ? $"The XMage server at {_config.XmageEndpoint} declined the name '{guest}': {words}"
                : $"The XMage server at {_config.XmageEndpoint} declined the name '{guest}'. It is taken "
                    + "there, or that server does not allow guest sign-ins.").ConfigureAwait(false);
            return;
        }
        catch (ArgumentException error)
        {
            await Reject(hello.RequestId, error.Message).ConfigureAwait(false);
            return;
        }
        catch (XmageException error)
        {
            await Reject(hello.RequestId, $"The XMage server at {_config.XmageEndpoint} could not be reached: "
                + $"{error.Message}").ConfigureAwait(false);
            return;
        }

        _gateway = gateway;
        gateway.TablesChanged += OnTablesChanged;
        gateway.SideboardingStarted += OnSideboarding;
        HookLimited(gateway);
        _showsSideboard = hello.SupportsSideboard;
        gateway.ChatReceived += OnChat;
        gateway.UnclaimedNotice += OnNotice;
        gateway.UnsupportedPush += OnUnsupportedPush;
        gateway.GameStarted += OnGameStarted;
        gateway.UserRequestReceived += OnUserRequest;
        gateway.ConnectionLost += reason => _ = LostAsync(reason);
        WatchLine(gateway);
        gateway.Start();
        if (ticket is not null && !await ClaimSeatAsync(hello.RequestId, gateway, ticket).ConfigureAwait(false)) return;

        // XMage's own client subscribes to the main room's chat on sign-in, not on the first click.
        // Doing the same here is what makes a joined/left notice or a whisper reach a player whose
        // chat panel is still closed: the bridge keeps the last fifty lines either way. A server
        // without a main chat is not a failed sign-in - the panel says so when it is opened.
        try
        {
            TryChat(string.Empty, out _, out _);
        }
        catch (XmageException)
        {
            // The chat is a conversation, not the connection. Opening it later asks again.
        }

        _identity = new BridgeIdentity(Guid.NewGuid().ToString("N"), guest);
        var state = gateway.ServerState;
        // The test switch reads a server with a game AI as one without, so the host-bot path can be run against
        // a local XMage server (which ships the AI). Never set in normal operation.
        _aiType = _config.IgnoreGameAi ? null : XmageTableMap.GameAiPlayerType(state.PlayerTypes);

        await SendAsync(new WelcomeMessage
        {
            RequestId = hello.RequestId,
            SessionId = _identity.SessionId,
            // XMage's spelling, which after folding may not be the one that was typed - the same reason the
            // own server answers with the account's own name instead of the typed one.
            DisplayName = guest,
            AuthenticatedAccount = null,
            ReplayToken = null,
            // The protocol version stays in front, because a client reads this to decide whether it may
            // talk to the server at all; the suffix says what is behind it.
            ServerVersion = $"0.1.0+xmage-bridge ({state.ProtocolVersion})",
            // The bridge owns no decks. It hands over the ones this client uploaded, and no others, so the
            // chooser cannot offer a deck the player does not have.
            AvailableDecks = DeckIds(),
            AvailableDecksByGame = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                [XmageTableMap.MagicGameId] = DeckIds(),
            },
            SupportsCommander = true,
            // False, and that is the answer rather than an omission: a client that offers card backs against
            // a bridge that never sends a confirmation waits on a dialog with no way out
            // (Protocol.cs, WelcomeMessage.SupportsCardBacks).
            SupportsCardBacks = false,
            // The canonical formats first, so the client's default stays stable, then XMage's own 52
            // deck-type names. The exact name is what lets a player choose Modern, Vintage, Commander or
            // Constructed - Freeform Unlimited instead of the bridge picking one variant for them; a
            // create with an exact name is matched before any token mapping.
            AvailableGameFormats = state.DeckTypes
                .Select(XmageTableMap.DeckFormat)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Concat(state.DeckTypes)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
            // XMage types every seat when a table is created, so a computer's seat is chosen then or never:
            // "reserved". A server whose only computer is the draft bot (beta.xmage.today) has nothing that
            // can play a game; there the host's bots are played by this bridge, each a guest of its own on a
            // person's seat, so any free seat can take one before the start: "any".
            BotSeats = _aiType is null ? BotSeatModes.Any : BotSeatModes.Reserved,
            TableOptions = Offered().Any() ? XmageTableMap.TableOptions.Append(TableOptionNames.LimitedEvents).ToList() : XmageTableMap.TableOptions,
        }).ConfigureAwait(false);
    }

    /// <summary>The XMage side, which only exists after a welcome.</summary>
    private XmageGateway Gateway() => _gateway
        ?? throw new InvalidOperationException("the bridge session has no XMage session yet");

    // ------------------------------------------------------------------ lobby

    private async Task CreateLobbyAsync(CreateLobbyMessage create)
    {
        if (OpenTable(create, out var refusal) is not { } table)
        {
            await Reject(create.RequestId, refusal!).ConfigureAwait(false);
            return;
        }

        // A TCGEngine host owns the room and holds a seat in it. An XMage table is created with empty
        // seats, and taking one needs a deck (roomJoinTable carries it), so the host here is a host who
        // has not sat down yet: the next deck this client uploads or chooses takes the seat.
        ShutdownHostBots("its host created another table");
        HostTable(table, create);
        _visited = table.Id;
        _lobby = table.ToLobby(Self());
        await SendAsync(new LobbyStateMessage { RequestId = create.RequestId, Lobby = _lobby })
            .ConfigureAwait(false);
    }

    /// <summary>Makes this session the host of a table it just created. No bots yet: the ones set up for an earlier table belonged to it.</summary>
    private void HostTable(XmageTable table, CreateLobbyMessage settings)
    {
        _hosted = table.Id;
        _hostedSettings = settings;
        lock (_state)
        {
            _pendingBots.Clear();
            _botSeatDecks.Clear();
            _seatedBots.Clear();
        }

        _tables = Append(_tables, table);
    }

    /// <summary>Creates the XMage table a client's request describes, or returns null with the refusal. Changes nothing in this session.</summary>
    private XmageTable? OpenTable(CreateLobbyMessage create, out string? refusal)
    {
        var gateway = Gateway();
        var players = Math.Max(2, create.MaxPlayers);
        // Checked before any call: a seat's type is fixed by roomCreateTable, so a wrong count would be a
        // table nobody can fill the way the host meant.
        if (create.BotSeats != 0 && _aiType is null)
        {
            refusal = $"The XMage server at {_config.XmageEndpoint} has no computer player "
                + $"that can play a game (it offers {string.Join(", ", gateway.ServerState.PlayerTypes)}). "
                + "Create the table without bot seats.";
            return null;
        }

        if (create.BotSeats < 0 || create.BotSeats > players - 1)
        {
            refusal = $"A table of {players} seats can keep 0 to {players - 1} of them for "
                + "bots: one seat is always the host's.";
            return null;
        }

        var deckType = PickDeckType(create.GameFormat);
        if (deckType is null)
        {
            refusal = $"The XMage server at {_config.XmageEndpoint} has no deck format for "
                + $"\"{create.GameFormat}\", so this table cannot be created there.";
            return null;
        }

        var gameType = XmageTableMap.DefaultGameMode(gateway.ServerState.GameModes, players, deckType);
        if (gameType is null)
        {
            refusal = $"The XMage server has no game mode for {players} players, so this table "
                + "cannot be created there.";
            return null;
        }

        refusal = null;
        return gateway.CreateTable(XmageTableMap.MatchOptions(
            create.Name.Length == 0 ? $"{_identity!.DisplayName} (TCGEngine)" : create.Name,
            gameType,
            deckType,
            players,
            create.AllowSpectators,
            rated: false,
            create.Password ?? string.Empty,
            create.BotSeats,
            create.BotSeats > 0 ? _aiType : null,
            create.WinsNeeded,
            create.PlayerClockMinutes,
            create.MulliganRule));
    }

    private async Task JoinLobbyAsync(JoinLobbyMessage join)
    {
        var gateway = Gateway();
        if (!Guid.TryParse(join.LobbyId, out var tableId))
        {
            await Reject(join.RequestId, $"\"{join.LobbyId}\" is not a table on this XMage server.").ConfigureAwait(false);
            return;
        }

        var table = FindTable(tableId);
        if (table is null)
        {
            await Reject(join.RequestId, "No such lobby.").ConfigureAwait(false);
            return;
        }

        if (table.Passworded && string.IsNullOrEmpty(join.Password))
        {
            await Reject(join.RequestId, $"The table \"{table.Name}\" asks for a password.").ConfigureAwait(false);
            return;
        }

        if (!table.IsWaiting)
        {
            // A table that already started is watched, not joined: XMage seats a player only before the
            // start, and its roomWatchTable is the call its own lobby's Show button makes. The client has
            // no spectator flag on a join, so "not waiting" plus an open spectators policy is the test.
            if (!table.SpectatorsAllowed)
            {
                await Reject(join.RequestId, $"The table \"{table.Name}\" is {table.StateText} and does not "
                    + "allow spectators.").ConfigureAwait(false);
                return;
            }

            if (join.AsBot)
            {
                await Reject(join.RequestId, "A bot cannot watch a table; only a person can.")
                    .ConfigureAwait(false);
                return;
            }

            // Recorded before the call: XMage's WATCHGAME push can arrive while roomWatchTable is still on
            // the wire, and a watcher whose seat field was set afterwards would ignore the game it asked for.
            _joined = tableId;
            _deck = null;
            _ready = false;
            if (!gateway.WatchTable(tableId, out var watchRefusal))
            {
                _joined = null;
                await Reject(join.RequestId, watchRefusal!).ConfigureAwait(false);
                return;
            }

            _lobby = SeatedView(tableId, table);
            await SendAsync(new LobbyStateMessage { RequestId = join.RequestId, Lobby = _lobby })
                .ConfigureAwait(false);
            return;
        }

        var deck = ResolveDeck(join.DeckId);
        if (deck is null)
        {
            // The mapping's one visible difference from a TCGEngine lobby, said plainly: XMage seats a
            // player holding a deck, so there is no empty-handed seat to take.
            await Reject(join.RequestId, "XMage needs your deck the moment you sit down. Choose or import a "
                + "deck, then join again.")
                .ConfigureAwait(false);
            return;
        }

        if (join.AsBot)
        {
            await Reject(join.RequestId, "A bot cannot join a table by itself. The table's host adds it.")
                .ConfigureAwait(false);
            return;
        }

        if (!gateway.JoinTable(tableId, deck, join.Password ?? string.Empty, waitForConfirmation: true,
                out var refusal))
        {
            await Reject(join.RequestId, refusal!).ConfigureAwait(false);
            return;
        }

        _joined = tableId;
        _visited = null;
        _deck = deck;
        _ready = false;
        // Read the row back once. The cached list is what the client clicked on, and it can only be older
        // than the seat just taken: answering "you are seated" from it would show the player a seat they do
        // not occupy until the next push arrived. One call for the seat the player asked for, never one per
        // table in the list.
        _lobby = SeatedView(tableId, table);
        await SendAsync(new LobbyStateMessage { RequestId = join.RequestId, Lobby = _lobby }).ConfigureAwait(false);
    }

    /// <summary>Takes the client out of the room it shows: a seat, a watched game, or a room it only looks at.</summary>
    /// <remarks>
    /// <para>
    /// <b>A host without a seat.</b> A table is created empty, and its host sits down with a deck. Before that the
    /// room is on the screen and there is no seat to give back, but XMage removes a waiting table its owner
    /// leaves, seated or not (<c>TableController.leaveTable</c>), so the goodbye is the same call.
    /// </para>
    /// <para>
    /// <b>Between two games of a match</b> XMage has no goodbye at all: the table is past its start, and the
    /// finished game no longer takes a <c>matchQuit</c>. The player goes now; this seat finishes its sideboarding
    /// so nobody waits for it, and the next game is left the moment XMage names it (<see cref="OnGameStarted"/>).
    /// </para>
    /// </remarks>
    private async Task LeaveAsync(string requestId)
    {
        if (_joined is null && _visited is { } visited)
        {
            if (_hosted == visited)
            {
                Gateway().TryLeaveTable(visited);
                ForgetHostedTable("its host left the table");
            }

            _visited = null;
            _lobby = null;
            LeaveChatFor(visited.ToString("N"));
            await SendAsync(new LobbyStateMessage { RequestId = requestId, Lobby = LobbyView.Empty })
                .ConfigureAwait(false);
            return;
        }

        if (_joined is not { } table)
        {
            await Reject(requestId, "You are not in a lobby.").ConfigureAwait(false);
            return;
        }

        // Leaving a running match means leaving the game first: XMage's call for that is matchQuit, and
        // there is no gameLeave to invent (MageServer.java:107). A watcher leaves with gameWatchStop
        // instead, which XmageGameRoom.Leave chooses from its own seat.
        var watched = false;
        if (_game is { } room)
        {
            watched = room.IsWatcher;
            if (!room.IsOver) room.Leave();
            _game = null;
            Gateway().AttachGameSink(null);
        }

        var betweenGames = _betweenGames == table;
        if (betweenGames)
        {
            _betweenGames = null;
            _abandoned = table;
            if (_deck is { } same) Gateway().SubmitDeck(table, same, out _);
        }

        // A watcher has no seat for roomLeaveTableOrTournament to release. Asking anyway is harmless, but
        // a false answer must not make a stopped watch look like a chair still held.
        if (!betweenGames && !Gateway().TryLeaveTable(table) && !watched)
        {
            await Reject(requestId, "XMage kept the seat, so you are still at the table. Leaving a running "
                + "match means conceding first; the table keeps the seat until the game is over.")
                .ConfigureAwait(false);
            return;
        }

        var lobbyId = table.ToString("N");
        _joined = null;
        _deck = null;
        _ready = false;
        _lobby = null;
        // XMage removes a waiting table its owner leaves; the bots set up for it go with it.
        if (_hosted == table) ForgetHostedTable("its host left the table");

        LeaveChatFor(lobbyId);
        await SendAsync(new LobbyStateMessage { RequestId = requestId, Lobby = LobbyView.Empty })
            .ConfigureAwait(false);
    }

    /// <summary>
    /// This session no longer hosts its table: the bots set up for it go with it. A host bot in a running game keeps
    /// playing - it belongs to this connection, which is still open.
    /// </summary>
    private void ForgetHostedTable(string why)
    {
        _hosted = null;
        lock (_state)
        {
            _pendingBots.Clear();
            _botSeatDecks.Clear();
            _seatedBots.Clear();
        }

        if (!HostBotsPlaying()) ShutdownHostBots(why);
    }

    // ------------------------------------------------------------------ bot seats

    /// <summary>
    /// Sets up or removes a bot in a bot seat of the table this session created. No XMage call either way:
    /// a pending bot is the bridge's note until <see cref="CommitBotsAsync"/> seats it at the start.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why nothing is sent before the start.</b> XMage cannot unseat a computer player: leaving a table
    /// only releases the caller's own human seat, and the owner leaving a waiting table removes the table
    /// with everybody at it. So a bot seated early could never be taken back or given another deck. Kept as
    /// a note, it can - and nobody is ever removed from the table to change one.
    /// </para>
    /// <para>
    /// <b>The deck.</b> A bot plays the deck chosen for its seat (ChooseDeck with <c>Seat</c>, ImportDeck with
    /// <c>TargetSeat</c>); without one it plays the host's own deck when the host already sits. XMage seats
    /// nobody without a deck, and the bridge does not invent one.
    /// </para>
    /// </remarks>
    private async Task SetSeatBotAsync(string requestId, string lobbyId, int seat, bool isBot)
    {
        if (_aiType is null)
        {
            // No game AI on this server: the bot is the host's own, a guest session on a person's seat.
            if (isBot) await AddHostBotAsync(requestId, lobbyId, seat).ConfigureAwait(false);
            else await RemoveHostBotAsync(requestId, lobbyId, seat, kick: false).ConfigureAwait(false);
            return;
        }

        if (!isBot)
        {
            await RemoveBotAsync(requestId, lobbyId, seat, kick: false).ConfigureAwait(false);
            return;
        }

        var refusal = BotSeatRefusal(lobbyId, seat, forDeck: false);
        if (refusal is not null)
        {
            await Reject(requestId, refusal).ConfigureAwait(false);
            return;
        }

        lock (_state)
        {
            if (!_botSeatDecks.TryGetValue(seat, out var deck))
            {
                if (_joined is { } seatedAt && seatedAt == _hosted && _deck is { } own)
                {
                    deck = new BotDeck(own, DeckIdOf(own));
                    _botSeatDecks[seat] = deck;
                }
                else
                {
                    refusal = "Choose a deck for the bot first: XMage seats nobody without one. If you sit down "
                        + "first, the bot plays your deck.";
                }
            }

            if (refusal is null) _pendingBots[seat] = deck!;
        }

        if (refusal is not null)
        {
            await Reject(requestId, refusal).ConfigureAwait(false);
            return;
        }

        await SendAsync(new LobbyStateMessage { RequestId = requestId, Lobby = HostLobby() }).ConfigureAwait(false);
    }

    private Task KickSeatAsync(KickSeatMessage kick)
        => _aiType is null
            ? RemoveHostBotAsync(kick.RequestId, kick.LobbyId, kick.Seat, kick: true)
            : RemoveBotAsync(kick.RequestId, kick.LobbyId, kick.Seat, kick: true);

    /// <summary>
    /// Takes a pending bot back (no XMage call), or says why the seat cannot be emptied: a computer XMage
    /// already seated stays, and a person's seat is that person's to leave.
    /// </summary>
    private async Task RemoveBotAsync(string requestId, string lobbyId, int seat, bool kick)
    {
        var removed = false;
        if (Guid.TryParse(lobbyId, out var tableId) && _hosted == tableId)
        {
            lock (_state) removed = _pendingBots.Remove(seat);
        }

        if (removed)
        {
            await SendAsync(new LobbyStateMessage { RequestId = requestId, Lobby = HostLobby() })
                .ConfigureAwait(false);
            return;
        }

        var refusal = BotSeatRefusal(lobbyId, seat, forDeck: false);
        if (refusal is null)
        {
            refusal = $"There is no bot at seat {seat} to remove.";
        }
        else if (kick && Guid.TryParse(lobbyId, out var table) && FindTable(table) is { } row
                 && seat >= 0 && seat < row.Seats.Count && !XmageTableMap.IsComputerSeat(row.Seats[seat]))
        {
            // A person's seat: XMage has no kick, and the refusal says that rather than the bot-seat reason.
            refusal = "XMage has no kick: a seat belongs to the player who took it, and only that player can "
                + "leave it.";
        }

        await Reject(requestId, refusal).ConfigureAwait(false);
    }

    /// <summary>
    /// Why this session may not set up a bot (or a bot's deck) in that seat, or null when it may: the host
    /// of a table this session created, a server with a game AI, a waiting table, a seat XMage typed for a
    /// computer and has not filled yet. Reads the table's row once, so the answer is not older than the seat.
    /// </summary>
    private string? BotSeatRefusal(string lobbyId, int seat, bool forDeck)
    {
        if (_aiType is null) return HostBotSeatRefusal(lobbyId, seat, forDeck ? HostBotUse.Deck : HostBotUse.Add, out _);
        if (!Guid.TryParse(lobbyId, out var tableId) || _hosted != tableId)
        {
            return forDeck
                ? $"Seat {seat} is not yours: every player brings their own deck, and only the table's host chooses "
                    + "the decks of its bots."
                : "Only the player who created this table can set up its bots.";
        }

        if (_aiType is null)
        {
            return $"The XMage server at {_config.XmageEndpoint} has no computer player that can play a game, "
                + "so there are no bot seats here.";
        }

        XmageTable? table;
        try
        {
            table = Gateway().ReadTable(tableId);
            _tables = Append(_tables, table);
        }
        catch (XmageRejectException)
        {
            table = null;
        }

        if (table is null) return "XMage no longer has that table, so there is no seat to set up.";
        if (!table.IsBeforeStart)
        {
            return $"The table is {table.StateText}; XMage seats players and bots only before the match starts.";
        }

        if (seat < 0 || seat >= table.Seats.Count)
        {
            return $"This table has no seat {seat}; its seats are 0 to {table.Seats.Count - 1}.";
        }

        var row = table.Seats[seat];
        if (!XmageTableMap.IsComputerSeat(row))
        {
            return forDeck
                ? $"Seat {seat} is for a person, who brings their own deck."
                : $"Seat {seat} is for a person. Only a seat that was kept for a bot when the table was created can "
                    + "take one; create the table with bot seats to play against bots.";
        }

        if (row.IsTaken)
        {
            return $"XMage has already seated {row.PlayerName} at seat {seat} and cannot take a computer player away "
                + "again. The bot stays, with the deck it has.";
        }

        return null;
    }

    // ------------------------------------------------------------------ host bots (servers without a game AI)

    /// <summary>What a host-bot request wants to do with a seat, which decides what is refused.</summary>
    private enum HostBotUse
    {
        Add,
        Remove,
        Deck,
    }

    /// <summary>
    /// Why this session may not add a host bot at, take one back from, or choose a bot deck for that seat, or null
    /// when it may: the host of a table this session created, the table waiting, the seat on the table - and for
    /// an add a free seat, for a deck a seat that is free or holds one of this host's bots. Reads the table once.
    /// </summary>
    private string? HostBotSeatRefusal(string lobbyId, int seat, HostBotUse use, out XmageTable? table)
    {
        table = null;
        if (!Guid.TryParse(lobbyId, out var tableId) || _hosted != tableId)
        {
            return use switch
            {
                HostBotUse.Deck => $"Seat {seat} is not yours: every player brings their own deck, and only the "
                    + "table's host chooses the decks of its bots.",
                HostBotUse.Remove => "Only the player who created this table can remove its bots.",
                _ => "Only the player who created this table can add a bot.",
            };
        }

        try
        {
            table = Gateway().ReadTable(tableId);
            _tables = Append(_tables, table);
        }
        catch (XmageRejectException)
        {
            table = null;
        }

        if (table is null) return "XMage no longer has that table, so there is no seat to set up.";
        if (seat < 0 || seat >= table.Seats.Count)
            return $"This table has no seat {seat}; its seats are 0 to {table.Seats.Count - 1}.";
        if (!table.IsBeforeStart)
        {
            return use == HostBotUse.Remove && HostBotAt(table, seat) is { } playing
                ? $"The match has started, and XMage keeps every seat until the game is over: {playing.Name} plays on."
                : $"The table is {table.StateText}; XMage seats players and bots only before the match starts.";
        }

        var row = table.Seats[seat];
        if (!row.IsTaken || use == HostBotUse.Remove) return null;
        if (HostBotAt(table, seat) is { } bot)
        {
            return use == HostBotUse.Add
                ? $"Seat {seat} already has {bot.Name}, a bot of yours."
                : null;
        }

        return use == HostBotUse.Deck
            ? $"Seat {seat} is {row.PlayerName}'s, who brings their own deck."
            : $"Seat {seat} is taken by {row.PlayerName}. A bot sits down in a free seat; nobody is moved to make "
                + "room for it.";
    }

    /// <summary>The host bot XMage shows at a seat (XMage seats it like a person, so it is found by its name).</summary>
    private XmageHostBot? HostBotAt(XmageTable table, int seat)
    {
        if (seat < 0 || seat >= table.Seats.Count || !table.Seats[seat].IsTaken) return null;
        var name = table.Seats[seat].PlayerName;
        lock (_state) return _hostBots.FirstOrDefault(bot => string.Equals(bot.Name, name, StringComparison.Ordinal));
    }

    /// <summary>
    /// Seats a bot of the host's own at the table this session created, on a server without a game AI: a guest
    /// session of its own (<c>host_h1</c>, ...) that joins as a person with the seat's bot deck, or the host's.
    /// </summary>
    /// <remarks>
    /// <b>A non-owner join.</b> XMage removes a whole table when its OWNER seats a deck the format refuses; the
    /// bot's session is not the owner, so a refused deck refuses the bot alone and says so with XMage's words.
    /// XMage puts a person into the first free person's seat, which is the asked seat when the client fills seats
    /// from the front (the room's bot button does); the view finds the bot by its name either way.
    /// </remarks>
    private async Task AddHostBotAsync(string requestId, string lobbyId, int seat)
    {
        var refusal = HostBotSeatRefusal(lobbyId, seat, HostBotUse.Add, out var table);
        if (refusal is not null)
        {
            await Reject(requestId, refusal).ConfigureAwait(false);
            return;
        }

        BotDeck? deck;
        lock (_state)
        {
            if (!_botSeatDecks.TryGetValue(seat, out deck)
                && _joined is { } seatedAt && seatedAt == _hosted && _deck is { } own)
                deck = new BotDeck(own, DeckIdOf(own));
        }

        if (deck is null)
        {
            await Reject(requestId, "Choose a deck for the bot first: XMage seats nobody without one. If you sit down "
                + "first, the bot plays your deck.").ConfigureAwait(false);
            return;
        }

        var taken = table!.Seats.Where(row => row.IsTaken).Select(row => row.PlayerName).ToList();
        lock (_state) taken.AddRange(_hostBots.Select(bot => bot.Name));
        var (bot, why) = await XmageHostBot.ConnectAsync(_config, _identity!.DisplayName, taken, NotifyHost,
            new XmageBotOptions { Trace = _config.HostBotTrace }).ConfigureAwait(false);
        if (bot is null)
        {
            await Reject(requestId, $"The bot was not seated: {why}. Nothing changed at the table.").ConfigureAwait(false);
            return;
        }

        var joinRefusal = await Task.Run(() => bot.Join(table.Id, deck.Deck, deck.DeckId, HostedPassword))
            .ConfigureAwait(false);
        if (joinRefusal is not null)
        {
            await Task.Run(() => bot.Shutdown("XMage did not seat it")).ConfigureAwait(false);
            await Reject(requestId, HostBotRefused(bot.Name, seat, joinRefusal)).ConfigureAwait(false);
            return;
        }

        lock (_state) _hostBots.Add(bot);
        await SendAsync(new LobbyStateMessage { RequestId = requestId, Lobby = FreshHostLobby() }).ConfigureAwait(false);
    }

    /// <summary>The refusal of a host bot XMage did not seat, in XMage's words.</summary>
    private static string HostBotRefused(string name, int seat, string why)
    {
        var words = why.TrimEnd();
        return $"{name} was not seated at seat {seat}; nobody else at the table is affected. XMage said: {words}"
            + (words.EndsWith('.') || words.EndsWith('!') || words.EndsWith('?') ? string.Empty : ".")
            + " Give the bot another deck and try again.";
    }

    /// <summary>
    /// Takes a host bot back: its session leaves the table (its own seat only) and signs out. A person's seat is
    /// refused - XMage has no kick.
    /// </summary>
    private async Task RemoveHostBotAsync(string requestId, string lobbyId, int seat, bool kick)
    {
        var refusal = HostBotSeatRefusal(lobbyId, seat, HostBotUse.Remove, out var table);
        if (refusal is not null)
        {
            await Reject(requestId, refusal).ConfigureAwait(false);
            return;
        }

        var bot = HostBotAt(table!, seat);
        if (bot is null)
        {
            var row = table!.Seats[seat];
            await Reject(requestId, !row.IsTaken
                ? $"There is no bot at seat {seat} to remove."
                : kick
                    ? "XMage has no kick: a seat belongs to the player who took it, and only that player can leave "
                        + "it."
                    : $"Seat {seat} is {row.PlayerName}'s, not a bot's.")
                .ConfigureAwait(false);
            return;
        }

        lock (_state) _hostBots.Remove(bot);
        var left = await Task.Run(() =>
        {
            var released = bot.Leave();
            bot.Shutdown("its host took it back");
            return released;
        }).ConfigureAwait(false);
        if (!left)
            NotifyHost($"XMage did not confirm that {bot.Name} left seat {seat}; its session was signed out, which "
                + "releases a seat at a waiting table.");
        await SendAsync(new LobbyStateMessage { RequestId = requestId, Lobby = FreshHostLobby() }).ConfigureAwait(false);
    }

    /// <summary>
    /// A new deck for a seat that holds a host bot, before the start: the bot leaves and sits down again with it
    /// (a seated player's deck changes only while sideboarding). Returns the refusal, or null.
    /// </summary>
    private async Task<string?> RedeckHostBotAsync(Guid tableId, int seat, BotDeck deck)
    {
        XmageTable table;
        try
        {
            table = Gateway().ReadTable(tableId);
            _tables = Append(_tables, table);
        }
        catch (XmageRejectException)
        {
            return null;
        }

        if (!table.IsBeforeStart || HostBotAt(table, seat) is not { } bot) return null;
        var why = await Task.Run(() =>
        {
            bot.Leave();
            return bot.Join(tableId, deck.Deck, deck.DeckId, HostedPassword);
        }).ConfigureAwait(false);
        if (why is null) return null;

        lock (_state) _hostBots.Remove(bot);
        await Task.Run(() => bot.Shutdown("XMage refused its new deck")).ConfigureAwait(false);
        var words = why.TrimEnd();
        return $"{bot.Name} left seat {seat} to take the new deck, and XMage refused it: {words}"
            + (words.EndsWith('.') || words.EndsWith('!') || words.EndsWith('?') ? string.Empty : ".")
            + " The seat is free again; nobody else at the table was touched.";
    }

    /// <summary>The host's view of the table they created, read fresh from XMage.</summary>
    private LobbyView FreshHostLobby()
    {
        if (_hosted is { } hosted)
        {
            try
            {
                _tables = Append(_tables, Gateway().ReadTable(hosted));
            }
            catch (XmageRejectException)
            {
                // The cached row answers.
            }
        }

        return HostLobby();
    }

    /// <summary>The host's bots as the lobby projection shows them, by XMage name, or null when there are none.</summary>
    private IReadOnlyDictionary<string, PendingBotSeat>? HostBotViews()
    {
        lock (_state)
        {
            if (_hostBots.Count == 0) return null;
            return _hostBots.ToDictionary(bot => bot.Name,
                bot => new PendingBotSeat(bot.Name, bot.DeckId, bot.Deck?.Name ?? string.Empty), StringComparer.Ordinal);
        }
    }

    /// <summary>Whether a game runs that one of this host's bots plays.</summary>
    private bool HostBotsPlaying()
    {
        lock (_state) return _hostBots.Any(bot => bot.Player?.IsPlaying == true);
    }

    /// <summary>
    /// Ends every host bot of this connection: a running game is conceded with the reason, the seat released, the
    /// session signed out. Never throws, and waits at most a few seconds.
    /// </summary>
    private void ShutdownHostBots(string reason)
    {
        List<XmageHostBot> bots;
        lock (_state)
        {
            bots = _hostBots.ToList();
            _hostBots.Clear();
        }

        if (bots.Count == 0) return;
        try
        {
            Task.WaitAll(bots.Select(bot => Task.Run(() => bot.Shutdown(reason))).ToArray(), TimeSpan.FromSeconds(10));
        }
        catch (Exception)
        {
            // Shutdown never throws; a wait that did is not worth failing the caller over.
        }
    }

    /// <summary>Tells the host something about its bots, as a notice on its socket.</summary>
    private void NotifyHost(string text) => _ = SendAsync(new ErrorMessage { Reason = text });

    /// <summary>Makes a deck the bot deck of a seat, and of the pending bot there if there is one. Caller holds <c>_state</c>.</summary>
    private void SetBotDeck(int seat, BotDeck deck)
    {
        _botSeatDecks[seat] = deck;
        if (_pendingBots.ContainsKey(seat)) _pendingBots[seat] = deck;
    }

    /// <summary>The host's view of the table they created, pending bots included.</summary>
    private LobbyView HostLobby()
        => _hosted is { } hosted && View(hosted) is { } row ? row.ToLobby(Self()) : CurrentLobby() ?? LobbyView.Empty;

    /// <summary>The pending bots as the lobby projection shows them, or null when there are none.</summary>
    private IReadOnlyDictionary<int, PendingBotSeat>? PendingBotViews()
    {
        lock (_state)
        {
            if (_pendingBots.Count == 0) return null;
            return _pendingBots.ToDictionary(
                pair => pair.Key,
                pair => new PendingBotSeat(BotName(pair.Key), pair.Value.DeckId, pair.Value.Deck.Name));
        }
    }

    /// <summary>The player name a bot gets in XMage: "Bot N" for seat index N-1.</summary>
    private static string BotName(int seat) => $"Bot {seat + 1}";

    /// <summary>
    /// Seats every pending bot through a short-lived helper session, before <c>matchStart</c>. Returns the
    /// refusal for the client, or null when every bot sits (or there were none).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why a second session.</b> XMage removes the whole table when its OWNER joins a player - a computer
    /// included - whose deck the format refuses (<c>TableController.joinTable</c>: "owner must create table
    /// with valid deck only"). The same join from any other session answers false with a user message and
    /// changes nothing. So the bots are seated by a guest session of the bridge's own, named after the host
    /// (<c>name_b</c>), which disconnects as soon as they sit; XMage does not map a computer to the user that
    /// seated it, so the computers stay when it goes.
    /// </para>
    /// <para>
    /// <b>All or stop.</b> The table is checked first - XMage starts only a full table - so a start that
    /// could not succeed does not seat bots that can then never be taken back. A bot XMage refuses stops the
    /// start with XMage's words; the bots seated before it stay (XMage cannot unseat them) and the rest stay
    /// pending.
    /// </para>
    /// </remarks>
    private async Task<string?> CommitBotsAsync(Guid tableId)
    {
        List<KeyValuePair<int, BotDeck>> pending;
        lock (_state) pending = _pendingBots.ToList();

        var gateway = Gateway();
        XmageTable table;
        try
        {
            table = gateway.ReadTable(tableId);
            _tables = Append(_tables, table);
        }
        catch (XmageRejectException)
        {
            return pending.Count == 0 ? null : "XMage no longer has this table, so there is nobody to seat the bots with.";
        }

        if (pending.Count == 0 && !table.Seats.Any(XmageTableMap.IsComputerSeat)) return null;

        for (var index = 0; index < table.Seats.Count; index++)
        {
            var row = table.Seats[index];
            if (row.IsTaken) continue;
            if (XmageTableMap.IsComputerSeat(row))
            {
                if (pending.Any(bot => bot.Key == index)) continue;
                return $"Seat {index} is kept for a bot and has none yet. Add one before starting: XMage starts a "
                    + "table only when every seat is taken.";
            }

            return $"Seat {index} is still empty. XMage starts a table only when every seat is taken, so the "
                + "bots were not seated yet and can still be changed.";
        }

        if (pending.Count == 0) return null;

        XmageSession? helper = null;
        string? declined = null;
        for (var attempt = 0; attempt < 5 && helper is null; attempt++)
        {
            var name = HelperName(_identity!.DisplayName, attempt);
            try
            {
                helper = await Task.Run(() => XmageSession.ConnectGuest(_config.XmageHost, _config.XmagePort, name))
                    .ConfigureAwait(false);
            }
            catch (XmageRejectException error)
            {
                // Nearly always the name is taken; the next attempt adds a digit.
                declined = error.ServerMessage is { Length: > 0 } words ? words : error.Message;
            }
            catch (XmageException error)
            {
                return "The bots could not be seated, so the match was not started and nothing changed at the table: "
                    + $"{error.Message}";
            }
        }

        if (helper is null)
        {
            return "The bots could not be seated, so the match was not started and nothing changed at the table: "
                + $"{declined}";
        }

        var seated = new List<string>();
        using var helperGateway = new XmageGateway(helper, _config);
        foreach (var (seat, deck) in pending)
        {
            var name = BotName(seat);
            bool joined;
            string? why;
            try
            {
                joined = helperGateway.JoinComputer(tableId, name, _aiType!, _config.AiSkill, deck.Deck, out why);
            }
            catch (XmageException error)
            {
                joined = false;
                why = error.Message;
            }

            if (joined && !await ConfirmBotSeatedAsync(tableId, name).ConfigureAwait(false))
            {
                joined = false;
                why = "XMage answered yes, but the table never showed the bot in a seat";
            }

            if (!joined) return BotJoinFailed(name, seat, why, seated);

            lock (_state)
            {
                _pendingBots.Remove(seat);
                _botSeatDecks.Remove(seat);
                _seatedBots[seat] = deck;
            }

            seated.Add(name);
        }

        return null;
    }

    /// <summary>The refusal of a start whose bot XMage did not seat.</summary>
    private static string BotJoinFailed(string name, int seat, string? why, IReadOnlyList<string> seated)
    {
        var words = (why ?? "nothing").TrimEnd();
        var text = $"{name} (seat {seat}) was not seated, so the match was not started. XMage said: {words}"
            + (words.EndsWith('.') || words.EndsWith('!') || words.EndsWith('?') ? string.Empty : ".");
        return seated.Count == 0
            ? $"{text} Give the bot another deck or remove it, then start again."
            : $"{text} Already seated and staying, because XMage cannot take a computer player away again: "
                + $"{string.Join(", ", seated)}. Give the bot another deck or remove it, then start again.";
    }

    /// <summary>
    /// Waits for a computer to appear in the table's row. A computer join gets no <c>JOINED_TABLE</c> push,
    /// so reading the table back is the only confirmation there is.
    /// </summary>
    private async Task<bool> ConfirmBotSeatedAsync(Guid tableId, string name)
    {
        var deadline = DateTime.UtcNow + _config.BotSeatConfirmationWindow;
        while (true)
        {
            try
            {
                var table = Gateway().ReadTable(tableId);
                _tables = Append(_tables, table);
                if (table.Seats.Any(seat => seat.IsTaken && XmageTableMap.IsComputerSeat(seat)
                        && string.Equals(seat.PlayerName, name, StringComparison.Ordinal)))
                    return true;
            }
            catch (XmageRejectException)
            {
                // Asked again until the deadline.
            }

            if (DateTime.UtcNow >= deadline) return false;
            await Task.Delay(200).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The guest name of the helper session that seats the bots: the host's XMage name folded to what the
    /// local XMage default allows (3-14 characters of <c>[a-z0-9_]</c>) plus <c>_b</c>, then <c>_b2</c>,
    /// <c>_b3</c>... when a name is taken.
    /// </summary>
    public static string HelperName(string hostName, int attempt)
    {
        var suffix = attempt == 0 ? "_b" : $"_b{attempt + 1}";
        var stem = new string(hostName.ToLowerInvariant()
            .Where(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')
            .ToArray());
        stem = stem[..Math.Min(stem.Length, 14 - suffix.Length)];
        var name = stem + suffix;
        return name.Length < 3 ? "bot" + suffix : name;
    }

    // ------------------------------------------------------------------ the game

    /// <summary>
    /// Starts the match of a table: <c>matchStart</c>, then the <c>START_GAME</c> push that names the game,
    /// then <c>gameJoin</c> so its pushes reach this session.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the push and not the answer.</b> <c>matchStart</c> answers <c>true</c> the way
    /// <c>roomJoinTable</c> answered <c>true</c> before a seat existed
    /// (<c>execplan/xmage-bridge.md</c>, Surprises), and <c>gameJoin</c> answers <c>void</c> at all
    /// (<c>scratch/xmage-bridge/mage-src/Mage.Common/src/main/java/mage/interfaces/MageServer.java:109</c>).
    /// The only thing that says a game started is the <c>START_GAME</c> callback carrying its id
    /// (<c>scratch/xmage-bridge/xmage-rust/src/wire.rs:557-575</c>), so the bridge waits for that and treats
    /// the arriving <c>GAME_INIT</c> as the acknowledgement of the join.
    /// </para>
    /// <para>
    /// <b>Who may start.</b> XMage lets the table's host start the match; a guest's <c>matchStart</c> is a
    /// refusal from the server. Saying it before the call is kinder than relaying the server's sentence, and
    /// the bridge knows which of the two it is because it created the table.
    /// </para>
    /// </remarks>
    private async Task StartMatchAsync(StartMatchMessage start)
    {
        if (!Guid.TryParse(start.LobbyId, out var tableId))
        {
            await Reject(start.RequestId, $"\"{start.LobbyId}\" is not a table on this XMage server.").ConfigureAwait(false);
            return;
        }

        if (_joined != tableId)
        {
            await Reject(start.RequestId, "You are not sitting at that table, so you cannot start its match.")
                .ConfigureAwait(false);
            return;
        }

        if (_game is { } running && !running.IsOver)
        {
            // A second start would ask XMage for a second game on the same table. The honest answer is that a
            // match is already running here; XMage's own next push would be the only witness otherwise. Once
            // the game has ended the guard opens again, because the next game of the same match is started
            // the same way.
            await Reject(start.RequestId, "A game is already running at this table.")
                .ConfigureAwait(false);
            return;
        }

        if (_hosted != tableId)
        {
            await Reject(start.RequestId, "Only the player who created this table can start its match.").ConfigureAwait(false);
            return;
        }

        var gateway = Gateway();

        // Bots first, and only now: until this moment they were the bridge's notes, which is what let the
        // host change them. A bot that XMage refuses stops the start here, before matchStart.
        var botRefusal = await CommitBotsAsync(tableId).ConfigureAwait(false);
        if (botRefusal is not null)
        {
            await Reject(start.RequestId, botRefusal).ConfigureAwait(false);
            return;
        }

        Guid gameId;
        Guid? playerId;
        // The request path owns the START_GAME it is waiting for. Without this flag the callback pump
        // would also see it, race this method to the join, and attach a second room for the same game.
        _startingMatch = true;
        try
        {
            if (!gateway.StartMatch(tableId, out var refusal))
            {
                await Reject(start.RequestId, refusal!).ConfigureAwait(false);
                return;
            }

            if (!gateway.AwaitGameStart(tableId, _config.GameStartWindow, out gameId, out playerId))
            {
                await Reject(start.RequestId, "XMage agreed to start the match, but then never named a game for this "
                    + "table.")
                    .ConfigureAwait(false);
                return;
            }
        }
        finally
        {
            _startingMatch = false;
        }

        // The pushes are the acknowledgement of the join (see the remarks above): the answer goes out before
        // the board exists, and the view follows as soon as GAME_INIT does.
        gateway.JoinGame(gameId);
        var room = new XmageGameRoom(start.LobbyId, tableId, gameId, playerId,
            call => gateway.Game(call), message => _ = SendAsync(message))
        {
            SessionId = gateway.Session.SessionId,
            GatewayStop = () => gateway.StopWatching(gameId),
        };
        _game = room;
        // Attaching takes the pushes that arrived while no room existed yet - among them the GAME_INIT that
        // carries the board - so no view is ever lost between the join and the room.
        room.Replay(gateway.AttachGameSink(room.Handle));
        JoinGameChat(start.LobbyId, gameId);
        await SendAsync(new LobbyStateMessage
        {
            RequestId = start.RequestId,
            Lobby = CurrentLobby() ?? LobbyView.Empty,
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// The client's "again" button: between the games of a match this seat is done sideboarding, after the match the
    /// host gets a new table like the finished one.
    /// </summary>
    /// <remarks>
    /// <b>XMage has no rematch call.</b> A match can be a series: when a game ends, the table enters
    /// <c>SIDEBOARDING</c>, each player submits a deck (or the sideboard clock expires and the old deck
    /// is used), and XMage starts the next game by itself. So "again" is <c>deckSubmit</c> there, with the deck
    /// this seat already brought - not a second <c>matchStart</c>, which the table would refuse outside
    /// <c>STARTING</c>. A match that is over has closed its table for good (<see cref="ReopenTableAsync"/>).
    /// </remarks>
    private async Task ContinueMatchAsync(RematchMessage again)
    {
        if (!Guid.TryParse(again.LobbyId, out var tableId) || _joined != tableId)
        {
            await Reject(again.RequestId, "You are not sitting at that table, so there is no next game to continue.")
                .ConfigureAwait(false);
            return;
        }
        // An open sideboard step answers the button with the deck as it stands, also for an event's match (no deck of its own).
        if (await KeepSideboardAsync(tableId, again.RequestId).ConfigureAwait(false)) return;

        if (_deck is not { } deck)
        {
            await Reject(again.RequestId, "You have no deck here for the next game.")
                .ConfigureAwait(false);
            return;
        }

        if (_game is { IsOver: false })
        {
            await Reject(again.RequestId, "A game is still running at this table.").ConfigureAwait(false);
            return;
        }

        // Asked for, not remembered: the row from before the end still says that the game is running.
        XmageTable? table = null;
        try
        {
            table = Gateway().ReadTable(tableId);
            _tables = Append(_tables, table);
        }
        catch (XmageRejectException)
        {
            // Gone by id: over for good, like a finished one.
        }

        if (_betweenGames != tableId && table is not { State: "SIDEBOARDING" })
        {
            if (_hosted == tableId) await ReopenTableAsync(again, deck).ConfigureAwait(false);
            else await Reject(again.RequestId, "The match is over, and only its host can open the next table.").ConfigureAwait(false);
            return;
        }

        _betweenGames = null;
        if (!Gateway().SubmitDeck(tableId, deck, out var refusal))
        {
            await Reject(again.RequestId, refusal!).ConfigureAwait(false);
            return;
        }

        await SendAsync(new LobbyStateMessage
        {
            RequestId = again.RequestId,
            Lobby = CurrentLobby() ?? LobbyView.Empty,
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// After the match: a new table with the settings of the finished one, the host seated with the same deck, and
    /// the host's bots set up again.
    /// </summary>
    /// <remarks>
    /// The other people are not seated by anybody: they join it like any table. A guest of this bridge is shown the
    /// new room (<see cref="FollowHostAsync"/>), and a player with XMage's own client finds the table in the lobby
    /// their client went back to.
    /// </remarks>
    private async Task ReopenTableAsync(RematchMessage again, XmageDeck deck)
    {
        if (_hostedSettings is not { } settings || OpenTable(settings, out var refusal) is not { } table)
        {
            await Reject(again.RequestId, "The match is over, and no new table could be opened for another one. "
                + "Go back to the lobby and create one.").ConfigureAwait(false);
            return;
        }

        var gateway = Gateway();
        if (!gateway.JoinTable(table.Id, deck, settings.Password ?? string.Empty, waitForConfirmation: true, out refusal))
        {
            // The player stays where they are and hears why; a table its owner leaves before the start goes away.
            gateway.TryLeaveTable(table.Id);
            await Reject(again.RequestId, refusal!).ConfigureAwait(false);
            return;
        }

        List<KeyValuePair<int, BotDeck>> computers;
        lock (_state) computers = _seatedBots.ToList();

        LeaveChatFor(again.LobbyId);
        _game = null;
        gateway.AttachGameSink(null);
        HostTable(table, settings);
        lock (_state)
        {
            foreach (var (seat, bot) in computers)
            {
                _pendingBots[seat] = bot;
                _botSeatDecks[seat] = bot;
            }
        }

        _ready = false;
        _joined = table.Id;
        _lobby = FreshHostLobby();
        await SendAsync(new LobbyStateMessage { RequestId = again.RequestId, Lobby = _lobby }).ConfigureAwait(false);
        await ReseatHostBotsAsync(table.Id).ConfigureAwait(false);
    }

    /// <summary>The host's own bots (a server without a game AI) sit down at the host's new table, each with the deck it played.</summary>
    private async Task ReseatHostBotsAsync(Guid tableId)
    {
        List<XmageHostBot> bots;
        lock (_state) bots = _hostBots.ToList();
        foreach (var bot in bots)
        {
            var why = await Task.Run(() => bot.Deck is { } deck
                ? bot.Join(tableId, deck, bot.DeckId, HostedPassword) : "it has no deck").ConfigureAwait(false);
            if (why is not null)
            {
                lock (_state) _hostBots.Remove(bot);
                await Task.Run(() => bot.Shutdown("XMage did not seat it at the new table")).ConfigureAwait(false);
                NotifyHost($"{bot.Name} did not sit down at the new table: {why}");
                continue;
            }

            var lobby = FreshHostLobby();
            // XMage puts a person into the first free seat, so the seat its deck belongs to is known only now.
            if (lobby.Seats.FirstOrDefault(seat => seat.Occupied && seat.DisplayName == bot.Name) is { } sat)
                lock (_state) _botSeatDecks[sat.Index] = new BotDeck(bot.Deck!, bot.DeckId);
            await SendAsync(new LobbyStateMessage { Lobby = lobby }).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// XMage waits for this seat between two games of a match. There is no sideboard editor here, so the deck goes in
    /// unchanged: when the player presses "again", or by itself after a pause to look at the result.
    /// </summary>
    /// <remarks>Without it a guest, whose "again" belongs to the host, would keep everybody waiting for XMage's three minutes.</remarks>
    private void OnSideboarding(Guid tableId)
    {
        if (OfferSideboard(tableId)) return;
        if (_joined != tableId || _deck is null || _game is { IsWatcher: true }) return;
        _betweenGames = tableId;
        var pause = _config.NextGamePause;
        _ = SendAsync(new ErrorMessage
        {
            Reason = $"The match goes on: the next game starts in about {Math.Ceiling(pause.TotalSeconds):0} seconds, with the same deck.",
        });
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(pause, _closing.Token).ConfigureAwait(false);
                if (_betweenGames != tableId || _joined != tableId || _deck is not { } deck) return;
                _betweenGames = null;
                if (!Gateway().SubmitDeck(tableId, deck, out var refusal))
                    await Reject(string.Empty, refusal!).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The client went away.
            }
            catch (XmageException)
            {
                // XMage's own clock submits the deck, or the connection's end is told by its own path.
            }
        });
    }

    /// <summary>
    /// After a match this guest sat in: shows the room of the host's next table, with its seats still to take.
    /// </summary>
    /// <remarks>
    /// XMage tells nobody about a new table, so the bridge looks at the list while the result is on the screen, as
    /// XMage's own lobby does all the time. Shown, never joined: XMage starts a full table without asking anybody,
    /// so a seat is the guest's to take. Nobody pushes a room to somebody without a seat either, so the same look
    /// keeps the shown room current until the guest sits down or leaves.
    /// </remarks>
    private async Task FollowHostAsync(Guid tableId, XmageGameRoom room)
    {
        try
        {
            while (!room.IsOver)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), _closing.Token).ConfigureAwait(false);
                if (_joined != tableId || !ReferenceEquals(_game, room)) return;
            }

            if (FindTable(tableId) is not { } finished) return;
            var until = DateTime.UtcNow + _config.NextTableWindow;
            string? shown = null;
            while (DateTime.UtcNow < until)
            {
                await Task.Delay(_config.NextTablePoll, _closing.Token).ConfigureAwait(false);
                if (_joined is null && _visited is { } visited && shown is not null)
                {
                    var row = Gateway().ListTables().FirstOrDefault(table => table.Id == visited);
                    if (Seating(row) == shown) continue;
                    shown = Seating(row);
                    await RefreshAndPushAsync().ConfigureAwait(false);
                    continue;
                }

                // Another game of the match, a seat elsewhere, or the lobby: nothing to follow any more.
                if (_joined != tableId || !ReferenceEquals(_game, room)) return;
                var next = Gateway().ListTables().FirstOrDefault(table => table.IsWaiting && table.Id != tableId
                    && table.Name == finished.Name && HostOf(table) == HostOf(finished)
                    && (table.CreatedMillis ?? long.MaxValue) > (finished.CreatedMillis ?? 0));
                if (next is null) continue;

                _game = null;
                Gateway().AttachGameSink(null);
                LeaveChatFor(tableId.ToString("N"));
                _joined = null;
                _ready = false;
                _visited = next.Id;
                _tables = Append(_tables, next);
                shown = Seating(next);
                _lobby = next.ToLobby(Self());
                await SendAsync(new LobbyStateMessage { Lobby = _lobby }).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // The client went away.
        }
        catch (XmageException)
        {
            // The result stays on the screen, with the way back to the lobby.
        }
    }

    /// <summary>Who created a table: XMage writes the other players behind its owner (<c>TableView</c>, <c>controllerName</c>).</summary>
    private static string HostOf(XmageTable table) => table.ControllerName.Split(',')[0].Trim();

    /// <summary>What a room shows of a table that can change before the start, or empty for a table that is gone.</summary>
    private static string Seating(XmageTable? table)
        => table is null ? string.Empty : table.State + "|" + string.Join('|', table.Seats.Select(seat => seat.PlayerName));

    /// <summary>
    /// Hands XMage's permission dialog to the game room, which presents its buttons as one decision.
    /// </summary>
    private void OnUserRequest(XmageUserRequest request)
    {
        if (_game is not { } game) return;
        if (request.GameId is { } gameId && gameId != game.GameId) return;
        game.OfferPermission(request);
    }

    /// <summary>
    /// A seated guest's side of a match the host started: XMage names the game, and nobody asked this
    /// session for it, so the push itself is the request. The host keeps its own path in
    /// <see cref="StartMatchAsync"/>.
    /// </summary>
    private void OnGameStarted(Guid gameId, Guid? playerId, Guid tableId)
    {
        if (ResumesGame(gameId, playerId, tableId)) return;
        if (_abandoned == tableId)
        {
            // The player left between two games, when XMage took no goodbye. This is the first moment it does.
            if (playerId is null) return;
            _abandoned = null;
            _ = Task.Run(() => new XmageGameRoom(tableId.ToString("N"), tableId, gameId, playerId,
                call => Gateway().Game(call), _ => { }) { SessionId = Gateway().Session.SessionId }.Leave());
            return;
        }

        if (_betweenGames == tableId) _betweenGames = null;
        if (_hosted == tableId)
        {
            // The first game is the host's own request path. A later START_GAME with no request in
            // flight is XMage's next game of the same match (after sideboarding) and the host has to
            // join it exactly as a guest does, or the host sits on the finished board.
            if (_startingMatch) return;
            if (_game is { IsOver: false }) return;
            if (playerId is not null) _ = Task.Run(() => JoinStartedGameAsync(gameId, playerId.Value, tableId));
            return;
        }

        if (_joined != tableId) return;
        // This runs on XMage's callback pump. gameJoin/gameWatchStart are blocking remoting calls, so
        // the work moves to the thread pool; the pump keeps draining the GAME_INIT that follows.
        if (playerId is null)
        {
            // WATCHGAME: this connection joined a running table as a spectator.
            _ = Task.Run(() => JoinWatchedGameAsync(gameId, tableId));
            return;
        }

        _ = Task.Run(() => JoinStartedGameAsync(gameId, playerId.Value, tableId));
    }

    /// <summary>
    /// Joins a game XMage started for this seated guest, attaches the room before the first board push
    /// can be lost, and tells the client the room moved from "waiting" to "running".
    /// </summary>
    private async Task JoinStartedGameAsync(Guid gameId, Guid playerId, Guid tableId)
    {
        var gateway = Gateway();
        var lobbyId = tableId.ToString("N");
        lock (_state)
        {
            if (_game is { IsOver: false }) return;
        }

        try
        {
            gateway.JoinGame(gameId);
            var room = new XmageGameRoom(lobbyId, tableId, gameId, playerId,
                call => gateway.Game(call), message => _ = SendAsync(message))
            {
                SessionId = gateway.Session.SessionId,
                GatewayStop = () => gateway.StopWatching(gameId),
            };
            lock (_state)
            {
                // A START_GAME for a game that is still running is a duplicate; one that follows an
                // ended game is a rematch, and the ended room is replaced by the new game.
                if (_game is { IsOver: false }) return;
                _game = room;
            }

            // Attach after the join: gameJoin answers void, and GAME_INIT may already have arrived.
            // AttachGameSink hands back those early pushes, so the board cannot be lost between the two.
            room.Replay(gateway.AttachGameSink(room.Handle));
            if (_hosted != tableId) _ = Task.Run(() => FollowHostAsync(tableId, room));
            JoinGameChat(lobbyId, gameId);
            await SendAsync(new LobbyStateMessage { Lobby = CurrentLobby() ?? LobbyView.Empty })
                .ConfigureAwait(false);
        }
        catch (Exception error)
        {
            await Reject(string.Empty, $"XMage started the match but this bridge could not join it: "
                + error.Message).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Attaches a running game this connection watches: <c>gameWatchStart</c> instead of <c>gameJoin</c>,
    /// then the board as XMage sends it to a spectator.
    /// </summary>
    /// <remarks>
    /// <b>A watcher is not a seat.</b> XMage's <c>WATCHGAME</c> names the game with a null player id; a
    /// <c>gameJoin</c> here would ask for a seat that does not exist. The room is built with a null
    /// player, which is also what makes <see cref="XmageGameRoom"/> refuse every action and every answer
    /// with one sentence instead of sending a move as nobody.
    /// </remarks>
    private async Task JoinWatchedGameAsync(Guid gameId, Guid tableId)
    {
        var gateway = Gateway();
        var lobbyId = tableId.ToString("N");
        lock (_state)
        {
            if (_game is { IsOver: false }) return;
        }

        try
        {
            if (!gateway.WatchGame(gameId))
            {
                _joined = null;
                await Reject(string.Empty, "XMage named a game to watch but refused to start the watch. "
                    + "The table may have ended before the watch began.").ConfigureAwait(false);
                return;
            }

            var room = new XmageGameRoom(lobbyId, tableId, gameId, null,
                call => gateway.Game(call), message => _ = SendAsync(message))
            {
                SessionId = gateway.Session.SessionId,
                GatewayStop = () => gateway.StopWatching(gameId),
            };
            lock (_state)
            {
                if (_game is { IsOver: false }) return;
                _game = room;
            }

            room.Replay(gateway.AttachGameSink(room.Handle));
            JoinGameChat(lobbyId, gameId);
            await SendAsync(new LobbyStateMessage { Lobby = CurrentLobby() ?? LobbyView.Empty })
                .ConfigureAwait(false);
        }
        catch (Exception error)
        {
            lock (_state)
            {
                if (_game is { IsWatcher: true }) _game = null;
            }

            gateway.AttachGameSink(null);
            _joined = null;
            await Reject(string.Empty, $"XMage named a game to watch but this bridge could not watch it: "
                + error.Message).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Points the room's chat at the game's chat session as well, so table talk and game talk reach one
    /// transcript.
    /// </summary>
    /// <remarks>
    /// XMage has two chats per table - one found by <c>chatFindByTable</c>, one by <c>chatFindByGame</c> - and
    /// its own client shows both in one window in different colours. This protocol has one chat per room, so
    /// the two sessions feed the room's one list. That is a merged transcript rather than a filtered one, and
    /// it loses which of XMage's two channels a line came from; it does not lose a line.
    /// <para>
    /// Finding a chat is not hearing it: XMage sends a line to the users who called <c>chatJoin</c> and to nobody
    /// else (<c>ChatSession.broadcast</c>), and a seat at the game is no subscription.
    /// </para>
    /// </remarks>
    private void JoinGameChat(string lobbyId, Guid gameId)
    {
        try
        {
            // The table's chat too, for a player who never opened it: somebody may still be talking there.
            TryChat(lobbyId, out var chat, out _);
            var gameChat = Gateway().GameChat(gameId);
            if (chat is null)
                lock (_state)
                    if (!_chats.TryGetValue(lobbyId, out chat)) _chats[lobbyId] = chat = new BridgeChat(gameChat, lobbyId);

            // Known before it is joined: the first line can be here before the call is answered.
            chat.PlayIn(gameChat);
            Gateway().JoinChat(gameChat);
        }
        catch (XmageException)
        {
            // A table whose game has no chat session is a table you can still play. The match does not fail
            // over a chat the server never opened.
        }
    }

    /// <summary>
    /// Asks XMage to roll the game back by the number of turns the client named.
    /// </summary>
    /// <remarks>
    /// XMage has no save points and no rollback token: it has a request on the requester's priority and a
    /// permission dialog at every other player. The bridge therefore refuses <c>SavePoint</c>/<c>Target</c>
    /// rather than pretending they mean something, and forwards the step count. The actual rollback's
    /// result arrives as the next game view; the opponent's buttons arrive as a permission dialog.
    /// </remarks>
    private async Task RollbackAsync(RollbackMessage rollback)
    {
        if (_game is not { } game || game.LobbyId != rollback.LobbyId)
        {
            await Reject(rollback.RequestId, "You are not in that game, so there is nothing to roll back.")
                .ConfigureAwait(false);
            return;
        }

        if (rollback.SavePoint || rollback.Target is not null)
        {
            await Reject(rollback.RequestId, "XMage has no save points. It goes back to the start of a turn, "
                + "and every player has to agree.")
                .ConfigureAwait(false);
            return;
        }

        if (rollback.Steps is < 0 or > 99)
        {
            await Reject(rollback.RequestId, "A rollback goes back between 0 and 99 turns.")
                .ConfigureAwait(false);
            return;
        }

        await PlayAsync(rollback.RequestId, () => game.RequestRollback(rollback.Steps)).ConfigureAwait(false);
    }

    /// <summary>Runs one play request that needs a live game, and refuses it in words when there is none.</summary>
    private async Task PlayAsync(string requestId, Func<string?> act)
    {
        if (_game is not { } room)
        {
            await Reject(requestId, "No match is running here.").ConfigureAwait(false);
            return;
        }

        var reason = act();
        if (reason is not null) await Reject(requestId, reason).ConfigureAwait(false);

        // On success nothing is answered: XMage's own push is the reply, exactly as the own server sends a
        // fresh view rather than a receipt for a move.
    }

    /// <summary>The game of this connection, which the dispatch only reaches when one exists.</summary>
    private XmageGameRoom Game() => _game
        ?? throw new InvalidOperationException("this bridge session has no running game");

    /// <summary>
    /// A push about something this bridge does not model: named, refused, and never answered from a state
    /// the bridge made up.
    /// </summary>
    private void OnUnsupportedPush(string method)
        => _ = SendAsync(new ErrorMessage
        {
            Reason = $"XMage sent {method}, which is not supported here: there is no draft, no sideboard editor, no "
                + "tournament and no replay at an XMage table.",
        });

    // ------------------------------------------------------------------ decks

    /// <summary>A deck's text with a printing XMage has for every card, or the sentence why there is none.</summary>
    private static bool TryReadDeck(ImportDeckMessage import, out XmageDeck? deck, out string? error)
        => XmageDeck.TryRead(import.Name, import.Text, out deck, out error)
            && deck!.TryWithPrintings(XmageCardIndex.Shared, out deck, out error);

    private async Task ImportDeckAsync(ImportDeckMessage import)
    {
        if (import.TargetSeat is { } seat)
        {
            // A deck for a bot seat of the table this session created: read it, keep it like any upload (so
            // the picture plan and the chooser know it), and make it that seat's bot deck. Anything else is a
            // seat that belongs to a person, and only that person hands XMage its deck.
            var botSeatRefusal = BotSeatRefusal(import.LobbyId, seat, forDeck: true);
            if (botSeatRefusal is not null)
            {
                await Reject(import.RequestId, botSeatRefusal).ConfigureAwait(false);
                return;
            }

            if (!TryReadDeck(import, out var botDeck, out var botParseError))
            {
                await Reject(import.RequestId, botParseError!).ConfigureAwait(false);
                return;
            }

            var botDeckId = Guid.NewGuid().ToString("N");
            lock (_state)
            {
                _decks[botDeckId] = botDeck!;
                _deckNames[botDeckId] = botDeck!.Name;
                SetBotDeck(seat, new BotDeck(botDeck!, botDeckId));
            }

            _deckCatalog.Add(botDeckId, botDeck!);
            // A host bot already sitting at that seat stands up and sits down again with the new deck.
            var redeck = _aiType is null && Guid.TryParse(import.LobbyId, out var redeckTable)
                ? await RedeckHostBotAsync(redeckTable, seat, new BotDeck(botDeck!, botDeckId)).ConfigureAwait(false)
                : null;
            await SendAsync(new DeckImportedMessage
            {
                RequestId = import.RequestId,
                DeckId = botDeckId,
                Name = botDeck!.Name,
                Format = FormatOf(import.LobbyId),
                Cards = botDeck!.MainCards,
                Unresolved = Array.Empty<string>(),
                Error = string.Empty,
                AvailableDecks = DeckIds(),
                DeckNames = DeckNames(),
            }).ConfigureAwait(false);
            if (redeck is not null)
            {
                await Reject(import.RequestId, redeck).ConfigureAwait(false);
                return;
            }

            await SendAsync(new LobbyStateMessage
            {
                RequestId = import.RequestId,
                Lobby = FreshHostLobby(),
            }).ConfigureAwait(false);
            return;
        }

        if (import.LobbyId.Length > 0 && !IsOurRoom(import.LobbyId))
        {
            await Reject(import.RequestId, "You are not in that room.").ConfigureAwait(false);
            return;
        }

        if (!TryReadDeck(import, out var deck, out var parseError))
        {
            await Reject(import.RequestId, parseError!).ConfigureAwait(false);
            return;
        }

        var deckId = Guid.NewGuid().ToString("N");
        lock (_state)
        {
            _decks[deckId] = deck!;
            _deckNames[deckId] = deck!.Name;
        }

        // The same deck, for the HTTP picture plan: the client's /decks/details request has no
        // session, and this is how a bridge-imported deck gets a card list to download.
        _deckCatalog.Add(deckId, deck!);

        await SendAsync(new DeckImportedMessage
        {
            RequestId = import.RequestId,
            DeckId = deckId,
            Name = deck!.Name,
            Format = import.LobbyId.Length == 0 ? string.Empty : FormatOf(import.LobbyId),
            Cards = deck!.MainCards,
            // Empty: a name without a printing refuses the deck above, and what a newer server says to a set and number
            // the bridge's index does not have is that server's answer on the join or deck call.
            Unresolved = Array.Empty<string>(),
            Error = string.Empty,
            AvailableDecks = DeckIds(),
            DeckNames = DeckNames(),
        }).ConfigureAwait(false);

        await SendAsync(new LobbyStateMessage
        {
            RequestId = import.RequestId,
            Lobby = CurrentLobby() ?? LobbyView.Empty,
        }).ConfigureAwait(false);
    }

    private async Task ChooseDeckAsync(ChooseDeckMessage choose)
    {
        if (choose.Seat is { } seat)
        {
            var botSeatRefusal = BotSeatRefusal(choose.LobbyId, seat, forDeck: true);
            if (botSeatRefusal is not null)
            {
                await Reject(choose.RequestId, botSeatRefusal).ConfigureAwait(false);
                return;
            }

            var chosen = ResolveDeck(choose.DeckId);
            if (chosen is null || choose.DeckId.Length == 0)
            {
                await Reject(choose.RequestId, $"No deck with the id \"{choose.DeckId}\" is registered on this "
                    + "connection. Upload it first.").ConfigureAwait(false);
                return;
            }

            // With a game AI no XMage call: the bot is handed to XMage, deck and all, only when the match starts.
            // Without one, a host bot already at that seat stands up and sits down again with the new deck.
            lock (_state) SetBotDeck(seat, new BotDeck(chosen, choose.DeckId));
            if (_aiType is null && Guid.TryParse(choose.LobbyId, out var redeckTable)
                && await RedeckHostBotAsync(redeckTable, seat, new BotDeck(chosen, choose.DeckId)).ConfigureAwait(false)
                    is { } redeck)
            {
                await Reject(choose.RequestId, redeck).ConfigureAwait(false);
                return;
            }

            await SendAsync(new LobbyStateMessage
            {
                RequestId = choose.RequestId,
                Lobby = FreshHostLobby(),
            }).ConfigureAwait(false);
            return;
        }

        if (choose.LobbyId.Length > 0 && !IsOurRoom(choose.LobbyId))
        {
            await Reject(choose.RequestId, "You are not in that room.").ConfigureAwait(false);
            return;
        }

        var deck = ResolveDeck(choose.DeckId);
        if (deck is null)
        {
            await Reject(choose.RequestId, $"No deck with the id \"{choose.DeckId}\" is registered on this "
                + "connection. Upload it first.").ConfigureAwait(false);
            return;
        }

        // choose.CommanderBracket is accepted and dropped: XMage has no per-seat power level. The nearest
        // thing is a table's MatchOptions edhPowerLevel, set when the table is created, and inventing a
        // translation of a 1-5 self-report into that field would be the bridge asserting a rating XMage
        // would then read as its own.

        if (_joined is { } table)
        {
            if (!Gateway().SubmitDeck(table, deck, out var refusal))
            {
                await Reject(choose.RequestId, refusal!).ConfigureAwait(false);
                return;
            }

            _deck = deck;
            _lobby = ViewOf(table) ?? _lobby;
            await SendAsync(new LobbyStateMessage
            {
                RequestId = choose.RequestId,
                Lobby = _lobby ?? LobbyView.Empty,
            }).ConfigureAwait(false);
            return;
        }

        if (_hosted is { } hosted)
        {
            // The host of a created table takes their seat here, because this is the first moment the bridge
            // has a deck to hand over.
            var created = View(hosted);
            // The table's own password: XMage checks it for its creator too ("Join Table: Wrong password."
            // was the live answer to an empty one at a passworded table this bridge had just created).
            if (!Gateway().JoinTable(hosted, deck, HostedPassword, waitForConfirmation: true, out var refusal))
            {
                await Reject(choose.RequestId, refusal!).ConfigureAwait(false);
                return;
            }

            _joined = hosted;
            _visited = null;
            _deck = deck;
            _ready = false;
            _lobby = SeatedView(hosted, created);
            await SendAsync(new LobbyStateMessage
            {
                RequestId = choose.RequestId,
                Lobby = _lobby ?? LobbyView.Empty,
            }).ConfigureAwait(false);
            return;
        }

        // No room: the choice is remembered as the deck the next join will carry. XMage needs a deck at
        // sit-down time, so remembering it is what lets a player pick a deck before finding a table.
        _deck = deck;
        await SendAsync(new LobbyStateMessage
        {
            RequestId = choose.RequestId,
            Lobby = CurrentLobby() ?? LobbyView.Empty,
        }).ConfigureAwait(false);
    }

    private async Task SetReadyAsync(SetReadyMessage ready)
    {
        if (_joined is not { } table)
        {
            await Reject(ready.RequestId, "XMage has no readiness outside a table: sit down first.").ConfigureAwait(false);
            return;
        }

        // No XMage call. A waiting XMage table is started by its host once the seats are filled - there is
        // no per-seat ready flag in a TableView to set - so the bridge records the player's own readiness
        // and shows it in the lobby, which is all this protocol asks of it here.
        _ready = ready.Ready;
        _lobby = ViewOf(table) ?? _lobby;
        await SendAsync(new LobbyStateMessage
        {
            RequestId = ready.RequestId,
            Lobby = _lobby ?? LobbyView.Empty,
        }).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------ chat

    private async Task SendChatAsync(SendChatMessage chat)
    {
        var room = RoomKey(chat.RoomId);
        if (chat.Text.Trim().Length == 0 || chat.Text.Length > ChatLimit)
        {
            await Reject(chat.RequestId, $"Chat is 1-{ChatLimit} characters, which is XMage's own limit.")
                .ConfigureAwait(false);
            return;
        }

        if (!TryChat(room, out var bridge, out var error))
        {
            await Reject(chat.RequestId, error!).ConfigureAwait(false);
            return;
        }

        // XMage's own client talks in the game's chat while a game runs, so that is where the others listen.
        var playing = _game is { IsOver: false } game && game.LobbyId == chat.RoomId;
        Gateway().SendChat(bridge!.Voice(playing), chat.Text);
        await SendAsync(new ChatAcceptedMessage
        {
            RequestId = chat.RequestId,
            RoomId = chat.RoomId,
            // The sequence XMage gives a line is its callback message id, which the bridge only learns when
            // the push comes back, so the accepted answer counts its own lines: the client uses it to match
            // its request, not to order the transcript.
            Sequence = bridge!.NextSequence(),
            Notice = null,
        }).ConfigureAwait(false);
    }

    private async Task ReadChatAsync(ReadChatMessage read)
    {
        var room = RoomKey(read.RoomId);
        if (!TryChat(room, out var bridge, out var error))
        {
            await Reject(read.RequestId, error!).ConfigureAwait(false);
            return;
        }

        await SendAsync(new ChatStateMessage
        {
            RequestId = read.RequestId,
            RoomId = read.RoomId,
            Entries = bridge!.Snapshot(),
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// Answers the chat's player list from XMage's own main-room roster.
    /// </summary>
    /// <remarks>
    /// <c>roomGetUsers</c> is the same call XMage's lobby uses for its user column, so the names here
    /// are the ones the server will accept in <c>/w name text</c>. It is asked on demand rather than
    /// pushed: a public server's roster changes with every sign-in and game, and a bridge that
    /// broadcast it would be inventing a presence feed the protocol has no room for.
    /// </remarks>
    private async Task ListLobbyUsersAsync(ListLobbyUsersMessage request)
    {
        IReadOnlyList<string> users;
        try
        {
            users = Gateway().ListUsers();
        }
        catch (XmageException error)
        {
            await Reject(request.RequestId, $"XMage could not list the lobby's players: {error.Message}")
                .ConfigureAwait(false);
            return;
        }

        await SendAsync(new LobbyUsersMessage
        {
            RequestId = request.RequestId,
            Users = users,
            // The server behind this bridge is XMage, whose chat parses /w and \w itself. The own
            // server answers the same request with false, because it has no private channel.
            SupportsWhispers = true,
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// The chat session for a room, joining it on first use.
    /// </summary>
    /// <remarks>
    /// XMage's chat is a session of its own: <c>chatFindByRoom</c> or <c>chatFindByTable</c> gives an id,
    /// <c>chatJoin</c> subscribes, and the pushes carry that id as <c>objectId</c> - not the room id. The
    /// main lobby's chat is found by the main room, so the room a client calls "no room" has a real chat
    /// behind it, which is what makes the lobby's chat wireable in this stage at all.
    /// </remarks>
    private bool TryChat(string roomKey, out BridgeChat? chat, out string? error)
    {
        lock (_state)
        {
            if (_chats.TryGetValue(roomKey, out var existing))
            {
                chat = existing;
                error = null;
                return true;
            }
        }

        var gateway = Gateway();
        string lookup;
        Guid scope;
        if (roomKey.Length == 0)
        {
            lookup = "chatFindByRoom";
            scope = gateway.MainRoomId;
        }
        else if (Guid.TryParse(roomKey, out var table) && (_joined == table || _hosted == table))
        {
            lookup = "chatFindByTable";
            scope = table;
        }
        else
        {
            chat = null;
            error = "There is no XMage chat here for a room you are not in. The lobby's own chat is the one "
                + "with no room selected.";
            return false;
        }

        Guid? chatId;
        try
        {
            chatId = gateway.JoinChat(lookup, scope);
        }
        catch (XmageRejectException reject)
        {
            chat = null;
            error = reject.ServerMessage is { Length: > 0 } words
                ? $"XMage refused the chat: {words}"
                : "XMage refused the chat.";
            return false;
        }

        if (chatId is null)
        {
            chat = null;
            error = $"That XMage server has no chat session for {(roomKey.Length == 0 ? "the main lobby" : "this table")}.";
            return false;
        }

        var created = new BridgeChat(chatId.Value, roomKey);
        lock (_state)
        {
            // The game may have started, and opened this room's transcript, while XMage was asked.
            if (_chats.TryGetValue(roomKey, out var raced))
            {
                raced.Adopt(chatId.Value);
                created = raced;
            }
            else _chats[roomKey] = created;
        }

        chat = created;
        error = null;
        return true;
    }

    /// <summary>A chat line XMage pushed, filed under the room its chat session belongs to.</summary>
    private void OnChat(Guid chatId, XmageChatMessage message)
    {
        BridgeChat? chat = null;
        XmageGameRoom? game = null;
        lock (_state)
        {
            chat = _chats.Values.FirstOrDefault(candidate => candidate.Holds(chatId));
            // XMage sends its game log as chat. It is the match's history, not table talk: a few turns of it would
            // push every spoken line out of the chat's window.
            if (chat is not null && message.Kind == "GAME" && _game is { } running && running.LobbyId == chat.OuterRoomId) game = running;
            else if (chat?.Append(message, ChatHistory, _identity?.DisplayName) != true) return;
        }

        if (game is not null)
        {
            game.Tell(message.Message);
            return;
        }

        if (chat is null) return;
        _ = SendAsync(new ChatStateMessage { RoomId = chat.OuterRoomId, Entries = chat.Snapshot() });
    }

    /// <summary>A notice no request was waiting for: server prose about this player, which the protocol has no better channel for.</summary>
    private void OnNotice(BridgeNotice notice)
        => _ = SendAsync(new ErrorMessage
        {
            Reason = $"{notice.Title}: {notice.Message}",
        });

    // ------------------------------------------------------------------ pushes

    /// <summary>
    /// A push said the room moved. The refreshed list is one <c>roomGetAllTables</c>, and the seated
    /// player's own view is read out of that same answer - never one call per table.
    /// </summary>
    /// <remarks>
    /// Coalesced on purpose: an XMage room with players coming and going pushes per event, and a bridge
    /// that called once per push would spend its session on the table list instead of on the player. The
    /// first push schedules one refresh; anything that arrives while it is waiting is covered by it,
    /// because the answer is the whole room. A <see cref="System.Threading.Timer"/> is deliberately not
    /// used - <c>BisocketConnection.Disconnect</c> documents the deadlock one caused here.
    /// </remarks>
    private void OnTablesChanged()
    {
        if (Interlocked.Exchange(ref _refreshScheduled, 1) != 0) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(RefreshCoalescing).ConfigureAwait(false);
                Interlocked.Exchange(ref _refreshScheduled, 0);
                await RefreshAndPushAsync().ConfigureAwait(false);
            }
            catch (XmageDisconnectedException error)
            {
                await LostAsync(error.Message).ConfigureAwait(false);
            }
            catch (XmageException)
            {
                // A refresh that failed says nothing new to the player: the next push tries again.
            }
        });
    }

    private int _refreshScheduled;

    /// <summary>Re-reads the room once and pushes both the list and, when seated, the reader's own room.</summary>
    private async Task RefreshAndPushAsync()
    {
        if (_gateway is not { } gateway || _lost is not null) return;
        var tables = gateway.ListTables();
        _tables = tables;
        var self = Self();
        var projected = tables.Select(table => table.ToLobby(self)).ToList();
        await SendAsync(new LobbyListMessage { Lobbies = projected }).ConfigureAwait(false);

        if ((_joined ?? _visited) is not { } table) return;
        // The own room from the by-id read, like the answer to a join (SeatedView): XMage's room list is a cached
        // overview that can still show a seat empty just after it was taken, and pushing that row put the host
        // who had just sat down by choosing a deck back among the spectators, with nothing left to correct it.
        LobbyView? mine;
        try
        {
            var fresh = gateway.ReadTable(table);
            _tables = Append(_tables, fresh);
            mine = fresh.ToLobby(Self());
        }
        catch (XmageRejectException)
        {
            // Gone by id: drop the cached row too, so the check below asks the server instead of the old list.
            _tables = _tables.Where(row => row.Id != table).ToList();
            mine = null;
        }

        // The room can change while XMage is asked (a new table after the match): the old one is no news then.
        if ((_joined ?? _visited) != table) return;
        if (mine is null && _game is { IsOver: false })
        {
            // A table whose match has begun is not necessarily in the room's list any more, and the game is
            // the authority now, not the lobby. Closing the room here would tell the player their seat is gone
            // in the middle of the match they are playing.
            return;
        }

        if (mine is null)
        {
            // <b>A full table can be absent from the room list and still be alive.</b> The live gate
            // measured exactly that: two seated players made `roomGetAllTables` stop naming the table,
            // and the old code read the omission as "your seat is gone" and closed a room XMage was
            // still holding. The by-id call is the authority; the list is a room overview, not a
            // membership check. Ask once before telling a seated player they were ejected.
            if (FindTable(table) is { } stillThere)
            {
                _lobby = stillThere.ToLobby(self);
                await SendAsync(new LobbyStateMessage { Lobby = _lobby }).ConfigureAwait(false);
                return;
            }

            // The table is gone by id too. The seat went with it, and saying so beats letting a player
            // click a room that no longer exists.
            if (_hosted == table) ForgetHostedTable("its table is gone");
            if (_joined is not null) _deck = null;
            _joined = null;
            _visited = null;
            _ready = false;
            await SendAsync(new LobbyStateMessage
            {
                Lobby = LobbyView.Empty,
                ClosedLobbyId = table.ToString("N"),
            }).ConfigureAwait(false);
            return;
        }

        _lobby = mine;
        await SendAsync(new LobbyStateMessage { Lobby = mine }).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>The reader as a lobby projection needs it: their session, their XMage name, where they sit.</summary>
    private LobbySelf Self() => new(
        _identity?.SessionId ?? string.Empty,
        _identity?.DisplayName ?? string.Empty,
        _joined,
        _deck is null ? null : DeckIdOf(_deck),
        _deck?.Name,
        _ready,
        _hosted,
        PendingBotViews(),
        HostBotViews());

    /// <summary>Every table projected for this reader.</summary>
    private List<LobbyView> Project(IReadOnlyList<XmageTable> tables)
    {
        var self = Self();
        return tables.Select(table => table.ToLobby(self)).ToList();
    }

    /// <summary>The reader's own lobby, or null when they sit at nothing.</summary>
    private LobbyView? CurrentLobby() => EventRoom() ?? (_joined is { } table ? ViewOf(table) ?? _lobby : _lobby);

    /// <summary>
    /// The row for a table the player has just been seated at, read back from the server and put into the
    /// cache, so the next list is no staler than the seat. Falls back on the cached row when the server will
    /// not answer: a player who IS seated must still be told they are seated.
    /// </summary>
    private LobbyView SeatedView(Guid tableId, XmageTable? fallback)
    {
        try
        {
            var fresh = Gateway().ReadTable(tableId);
            _tables = Append(_tables, fresh);
            return fresh.ToLobby(Self());
        }
        catch (XmageException)
        {
            return fallback?.ToLobby(Self()) ?? _lobby ?? LobbyView.Empty;
        }
    }

    /// <summary>The live row for one table, read from the last full answer rather than from another call.</summary>
    private XmageTable? View(Guid tableId) => _tables.FirstOrDefault(table => table.Id == tableId);

    private LobbyView? ViewOf(Guid tableId) => View(tableId)?.ToLobby(Self());

    /// <summary>
    /// A table by id: from the cached list when it is there, otherwise asked for once by
    /// <c>roomGetTableById</c> - the list is a snapshot the client may have been looking at for minutes.
    /// </summary>
    private XmageTable? FindTable(Guid tableId)
    {
        if (View(tableId) is { } cached) return cached;
        if (_gateway is not { } gateway) return null;
        try
        {
            var table = gateway.ReadTable(tableId);
            _tables = Append(_tables, table);
            return table;
        }
        catch (XmageRejectException)
        {
            return null;
        }
    }

    private static IReadOnlyList<XmageTable> Append(IReadOnlyList<XmageTable> tables, XmageTable table)
        => tables.Any(existing => existing.Id == table.Id)
            ? tables.Select(existing => existing.Id == table.Id ? table : existing).ToList()
            : tables.Append(table).ToList();

    /// <summary>The deck for an id, or the one this connection chose when no id was given. Null when neither exists.</summary>
    private XmageDeck? ResolveDeck(string? deckId)
    {
        lock (_state)
        {
            if (deckId is { Length: > 0 } wanted && _decks.TryGetValue(wanted, out var deck)) return deck;
            if (deckId is { Length: > 0 }) return null;
            return _deck;
        }
    }

    private string? DeckIdOf(XmageDeck deck)
    {
        lock (_state) return _decks.FirstOrDefault(pair => pair.Value == deck).Key;
    }

    private IReadOnlyList<string> DeckIds()
    {
        lock (_state) return _decks.Keys.ToList();
    }

    private IReadOnlyDictionary<string, string> DeckNames()
    {
        lock (_state) return new Dictionary<string, string>(_deckNames, StringComparer.Ordinal);
    }

    private DeckInventoryMessage DeckInventory(string requestId, string lobbyId)
    {
        var lobby = FindLobby(lobbyId);
        return new DeckInventoryMessage
        {
            RequestId = requestId,
            LobbyId = lobbyId,
            GameId = XmageTableMap.MagicGameId,
            GameFormat = lobby?.GameFormat ?? string.Empty,
            Decks = DeckIds(),
            DeckNames = DeckNames(),
        };
    }

    private LobbyView? FindLobby(string lobbyId)
    {
        if (!Guid.TryParse(lobbyId, out var table)) return null;
        return View(table)?.ToLobby(Self());
    }

    private string FormatOf(string lobbyId) => FindLobby(lobbyId)?.GameFormat ?? string.Empty;

    /// <summary>True when this connection is seated at - or hosts - that room.</summary>
    private bool IsOurRoom(string lobbyId)
        => Guid.TryParse(lobbyId, out var table) && (_joined == table || _hosted == table);

    /// <summary>
    /// The XMage deck type a requested format means: the exact name when the client sent one, otherwise
    /// the most permissive variant of that canonical format.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The previous rule preferred names without a dash and then sorted alphabetically. Every constructed
    /// name has a dash, so "Block Constructed - Amonkhet" came first and the bridge silently made every
    /// constructed table an Amonkhet-block table; a deck with any other card was then refused by XMage.
    /// That is exactly the opposite of playing all cards.
    /// </para>
    /// <para>
    /// The canonical <c>constructed</c> token now means "Constructed - Freeform Unlimited" when the server
    /// offers it: XMage's own no-ban-list, no-rotation variant. A player who wants Standard, Modern, Vintage
    /// or a block chooses that exact name from the expanded format list, and the exact match is used
    /// verbatim. The ranking below is a preference list, never a silent name substitution for an exact
    /// request.
    /// </para>
    /// </remarks>
    private string? PickDeckType(string gameFormat)
    {
        var wanted = string.IsNullOrWhiteSpace(gameFormat) ? "constructed" : gameFormat;
        var offered = _gateway?.ServerState.DeckTypes.ToList() ?? new List<string>();
        if (offered.FirstOrDefault(type => string.Equals(type, wanted, StringComparison.OrdinalIgnoreCase)) is { } exact)
            return exact;

        var matching = offered
            .Where(type => string.Equals(XmageTableMap.DeckFormat(type), wanted, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matching.Count == 0) return null;

        foreach (var preferred in PreferredDeckTypes(wanted))
            if (matching.FirstOrDefault(type => string.Equals(type, preferred, StringComparison.OrdinalIgnoreCase)) is { } found)
                return found;

        // A stable fallback: real Constructed before Block Constructed, then alphabetical.
        return matching
            .OrderBy(type => type.StartsWith("Block Constructed", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(type => type.Contains('-', StringComparison.Ordinal) ? 1 : 0)
            .ThenBy(type => type, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>The variants a canonical token prefers, most permissive first.</summary>
    private static IReadOnlyList<string> PreferredDeckTypes(string wanted) => wanted.ToLowerInvariant() switch
    {
        "constructed" => new[]
        {
            "Constructed - Freeform Unlimited",
            "Constructed - Freeform",
            "Constructed - Modern - No Banned List",
            "Constructed - Vintage",
            "Constructed - Legacy",
            "Constructed - Modern",
            "Constructed - Standard",
        },
        "commander" => new[]
        {
            "Variant Magic - Freeform Unlimited Commander",
            "Variant Magic - Freeform Commander",
            "Variant Magic - Commander",
        },
        "magic-brawl" => new[] { "Variant Magic - Brawl" },
        "magic-oathbreaker" => new[] { "Variant Magic - Oathbreaker" },
        _ => Array.Empty<string>(),
    };

    private static string RoomKey(string? roomId) => roomId ?? string.Empty;

    private void LeaveChatFor(string lobbyId)
    {
        BridgeChat? chat;
        lock (_state)
        {
            if (!_chats.TryGetValue(lobbyId, out chat)) return;
            _chats.Remove(lobbyId);
        }

        try
        {
            foreach (var session in chat.Sessions()) _gateway?.LeaveChat(session);
        }
        catch (XmageException)
        {
            // The chat goes with the seat. Failing to unsubscribe is not worth failing to leave over.
        }
    }

    // ------------------------------------------------------------------ sending

    private async Task SendAsync(ServerMessage message)
    {
        if (_socket.State != WebSocketState.Open) return;
        string json;
        try
        {
            json = WireProtocol.Serialize(message);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // A message the bridge cannot put on the wire is a bridge bug, and saying nothing is the worst
            // answer it could give: the player's screen would simply stop changing while every thread stayed
            // alive. So the failure is named, and an unwritable message never dies quietly.
            if (message is ErrorMessage) return;
            await SendAsync(new ErrorMessage
            {
                RequestId = string.Empty,
                Reason = $"the bridge could not send a {message.GetType().Name} to the client: "
                    + $"{error.GetType().Name}: {error.Message}",
            }).ConfigureAwait(false);
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(json);
        await _sendGate.WaitAsync(_closing.Token).ConfigureAwait(false);
        try
        {
            await _socket.SendAsync(bytes, WebSocketMessageType.Text, true, _closing.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The client is gone. The XMage session goes with it in RunAsync's finally.
        }
        finally
        {
            _sendGate.Release();
        }
    }

    private Task Reject(string? requestId, string reason)
        => SendAsync(new ErrorMessage { RequestId = requestId ?? string.Empty, Reason = reason });

    /// <summary>Tells the client the XMage side is gone, then ends the socket. Idempotent: the pump and a failed call can both find it out.</summary>
    private async Task LostAsync(string reason)
    {
        // While the line is being restored, a call that found it dead is no news; the restoring says how it ends.
        // A path that found the line dead before the gateway did still goes through it: it may restore the line, or
        // know the better reason (the version of a newer server).
        if (_gateway is { } judge)
        {
            if (judge.Judge(reason) is not { } told) return;
            reason = told;
        }

        if (Interlocked.CompareExchange(ref _lostMark, 1, 0) != 0) return;
        _lost = reason;
        await SendAsync(new ErrorMessage
        {
            Reason = $"The XMage server connection ended: {reason}. The lobby list and the tables behind it are gone.",
        }).ConfigureAwait(false);
        await SendAsync(new LobbyStateMessage
        {
            Lobby = LobbyView.Empty,
            ClosedLobbyId = _joined?.ToString("N"),
            CloseReason = LobbyStateMessage.ServerFaultCloseReason,
        }).ConfigureAwait(false);
        await CloseAsync("XMage connection lost.").ConfigureAwait(false);
    }

    private int _lostMark;

    private async Task CloseAsync(string reason)
    {
        if (_socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived)) return;
        try
        {
            await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, reason, CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (WebSocketException)
        {
            // Already gone.
        }
    }

    /// <summary>The welcomed client.</summary>
    private sealed record BridgeIdentity(string SessionId, string DisplayName);

    /// <summary>A bot seat's deck, and the bridge deck id it was uploaded or chosen under (null when it is the host's deck and has none).</summary>
    private sealed record BotDeck(XmageDeck Deck, string? DeckId);

    /// <summary>One XMage chat session, the room the client knows it as, and the lines seen so far.</summary>
    private sealed class BridgeChat
    {
        private readonly List<ChatEntry> _entries = new();
        private readonly HashSet<Guid> _ids = new();
        private long _sequence;

        internal BridgeChat(Guid chatId, string roomKey)
        {
            ChatId = chatId;
            _ids.Add(chatId);
            // The client asks for the lobby's chat with no room at all, and matches a reply by comparing
            // RoomId, so the main room's answer has to carry null and not an empty string.
            OuterRoomId = roomKey.Length == 0 ? null : roomKey;
        }

        internal Guid ChatId { get; }
        internal string? OuterRoomId { get; }

        /// <summary>XMage's chat sessions whose lines belong in this transcript (a table has a chat and, once it plays, a game chat).</summary>
        internal bool Holds(Guid chat)
        {
            lock (_entries) return _ids.Contains(chat);
        }

        /// <summary>Adds another XMage chat session to this transcript.</summary>
        internal void Adopt(Guid chat)
        {
            lock (_entries) _ids.Add(chat);
        }

        /// <summary>Adds the chat of the game that is played in this room now.</summary>
        internal void PlayIn(Guid chat)
        {
            Adopt(chat);
            _gameChat = chat;
        }

        /// <summary>The XMage chat session to speak in: the game's while one runs, the table's otherwise.</summary>
        internal Guid Voice(bool playing) => playing && _gameChat is { } game ? game : ChatId;

        /// <summary>Every XMage chat session behind this transcript.</summary>
        internal IReadOnlyList<Guid> Sessions()
        {
            lock (_entries) return _ids.ToArray();
        }

        private Guid? _gameChat;

        internal long NextSequence() => Interlocked.Increment(ref _sequence);

        /// <summary>Adds a line, or answers false for one that tells the reader (<paramref name="self"/>) that they came or went themselves.</summary>
        internal bool Append(XmageChatMessage message, int capacity, string? self)
        {
            // XMage marks its chat up (<br/>, <font>, [[card]] links). The protocol carries
            // words, so the markup is removed here rather than shown as tags.
            var text = XmageText.Plain(message.Message);
            var sender = message.Sender;
            if (message.Kind == "STATUS" && XmageText.ComingOrGoing(sender, text) is { } moved)
            {
                if (moved.Name == self) return false;
                (sender, text) = (string.Empty, moved.Sentence);
            }

            lock (_entries)
            {
                _entries.Add(new ChatEntry(
                    NextSequence(),
                    sender.Length > 0 ? sender : "System",
                    text,
                    message.SentAt ?? DateTimeOffset.UtcNow)
                {
                    Kind = KindOf(message.Kind),
                    Color = message.Color,
                    Turn = message.Turn,
                });
                if (_entries.Count > capacity) _entries.RemoveRange(0, _entries.Count - capacity);
            }

            return true;
        }

        /// <summary>
        /// XMage's <c>ChatMessage$MessageType</c> as this protocol's kind.
        /// </summary>
        /// <remarks>
        /// A whisper arrives twice over the wire: <c>WHISPER_FROM</c> at the recipient and
        /// <c>WHISPER_TO</c> at the sender, so the two directions stay distinguishable. XMage's
        /// <c>STATUS</c>, <c>GAME</c> and <c>USER_INFO</c> lines are all server prose to the reader;
        /// <c>USER_INFO</c> is private to one player and therefore gets its own mark instead of
        /// pretending to be public table talk. An unknown type is kept as talk rather than dropped.
        /// </remarks>
        private static string KindOf(string kind) => kind switch
        {
            "STATUS" or "GAME" => ChatKinds.Status,
            "WHISPER_FROM" => ChatKinds.WhisperFrom,
            "WHISPER_TO" => ChatKinds.WhisperTo,
            "USER_INFO" => ChatKinds.Info,
            _ => ChatKinds.Talk,
        };

        internal IReadOnlyList<ChatEntry> Snapshot()
        {
            lock (_entries) return _entries.ToArray();
        }
    }
}
