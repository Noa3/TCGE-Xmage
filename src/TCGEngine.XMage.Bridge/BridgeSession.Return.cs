// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Server;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// Coming back to a seat XMage still holds: after the line to XMage broke (the bridge restores it by itself), and
/// after the program ended (the client's return ticket, in the shape the own server uses).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the hello carries the ticket.</b> XMage needs the restore id inside <c>connectUser</c>, and the bridge signs
/// in at the hello. The protocol already has the place for it: <see cref="HelloMessage.RejoinToken"/>, with which the
/// own server lets go of a dead connection and gives the new one the seat's name. The client's
/// <c>MatchReturn</c> sends it there, so the bridge signs in under the ticket's guest name with its restore id, waits
/// for XMage's repeated <c>START_GAME</c>, and refuses the hello in the own server's words when nothing comes. The
/// <see cref="RejoinLobbyMessage"/> that follows sits the player down in that game.
/// </para>
/// <para>
/// <b>A plain hello first</b> (the lobby's return button after a restart) works too: XMage hands a guest of the same
/// name from the same host its held user by itself (<c>Session.ANON_IDENTIFY_BY_HOST</c>), and otherwise the rejoin
/// signs in again under the ticket's name with its restore id (<see cref="XmageGateway.Rebind"/>). From another
/// network a plain hello under the same name is refused by XMage while it holds that user; another name and the
/// return button work.
/// </para>
/// </remarks>
public sealed partial class BridgeSession
{
    /// <summary>The game XMage has to name again on the restored line, while the line is being restored.</summary>
    private Guid? _resuming;

    /// <summary>The table whose return ticket the client holds, so a restored line hands it the next one.</summary>
    private Guid? _ticketTable;

    /// <summary>The seat XMage gave back to a hello with a ticket, for the rejoin that follows.</summary>
    private HeldSeat? _held;

    /// <summary>
    /// The table a return is taking back. XMage's repeated <c>START_GAME</c> for it belongs to the return, which makes
    /// the room itself; the ordinary path would make a second room for the same game.
    /// </summary>
    private Guid? _rejoining;

    private sealed record HeldSeat(XmageReturnTicket Ticket, Guid GameId, Guid PlayerId);

    // ------------------------------------------------------------------ a broken line

    private void WatchLine(XmageGateway gateway)
    {
        gateway.HoldsSeat = () => _joined is not null || _hosted is not null || _game is { IsOver: false };
        gateway.LineRestoring += _ => OnLineRestoring();
        gateway.LineRestored += () => _ = Task.Run(ResumeAsync);
    }

    private void OnLineRestoring()
    {
        _resuming = _game is { IsOver: false } game ? game.GameId : null;
        _ = SendAsync(new GameServerLineMessage { Lost = true });
        _ = SendAsync(new ErrorMessage
        {
            Reason = "The line to the XMage server broke. The bridge is restoring it, and XMage holds your seat meanwhile.",
        });
    }

    /// <summary>
    /// The new line is signed in: the chats are joined again, the watch is asked for again, and the bridge waits for
    /// XMage to name the game again before it says the line is back.
    /// </summary>
    private async Task ResumeAsync()
    {
        if (_gateway is not { } gateway) return;
        try
        {
            // XMage took the user out of every chat when the line broke; its own client joins them again from its panels.
            List<Guid> chats;
            lock (_state) chats = _chats.Values.SelectMany(chat => chat.Sessions()).Distinct().ToList();
            foreach (var chat in chats)
            {
                try
                {
                    gateway.JoinChat(chat);
                }
                catch (XmageRejectException)
                {
                    // A chat XMage closed meanwhile (a game that ended) is not joined again.
                }
            }

            if (_game is { } room) room.SessionId = gateway.Session.SessionId;

            // A watch is not kept either. Asked for again, its WATCHGAME brings the board back into the same room.
            if (_game is { IsWatcher: true, IsOver: false } watched && !gateway.WatchTable(watched.TableId, out var refusal))
            {
                _resuming = null;
                await EndWatchAsync(watched, refusal!).ConfigureAwait(false);
                return;
            }

            if (_resuming is { } game)
            {
                var until = DateTime.UtcNow + _config.GameStartWindow;
                while (_resuming == game && DateTime.UtcNow < until)
                    await Task.Delay(50, _closing.Token).ConfigureAwait(false);
                if (_resuming == game)
                {
                    _resuming = null;
                    gateway.GiveUp("the line to the XMage server is back, but XMage did not give this seat back; the game may "
                        + "have ended while the line was down");
                    return;
                }
            }

            await RefreshAndPushAsync().ConfigureAwait(false);
            await SendAsync(new GameServerLineMessage()).ConfigureAwait(false);
            await SendAsync(new ErrorMessage { Reason = "The line to the XMage server is back." }).ConfigureAwait(false);

            // The restore id has changed with the line, so the ticket the client holds would only work from this host.
            if (_ticketTable is { } ticketed && _joined == ticketed && _game is { IsWatcher: false, IsOver: false } playing)
                await SendAsync(new RejoinTokenIssuedMessage
                {
                    LobbyId = playing.LobbyId,
                    RejoinToken = TicketFor(gateway, playing).Encode(),
                }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The client went away.
        }
        catch (XmageException)
        {
            // The new line failed as well; the gateway reports it on its own path.
        }
    }

    private async Task EndWatchAsync(XmageGameRoom watched, string refusal)
    {
        lock (_state)
            if (ReferenceEquals(_game, watched)) _game = null;
        Gateway().AttachGameSink(null);
        _joined = null;
        await Reject(string.Empty, $"The line to the XMage server is back, but XMage did not let this connection watch the "
            + $"table again: {refusal}").ConfigureAwait(false);
        await SendAsync(new LobbyStateMessage { Lobby = LobbyView.Empty, ClosedLobbyId = watched.LobbyId }).ConfigureAwait(false);
    }

    /// <summary>XMage named the game the restored line was waiting for: the seat is back, and so is its board.</summary>
    private bool ResumesGame(Guid gameId, Guid? playerId, Guid tableId)
    {
        if (_rejoining == tableId) return true;
        if (_resuming != gameId) return false;
        _resuming = null;
        var gateway = Gateway();
        // Off the pump, which has to read the GAME_INIT behind this push. gameJoin finds XMage's game session for this
        // seat still there ("rejoined"); the watch is a new one, because XMage did not keep it.
        _ = Task.Run(() =>
        {
            try
            {
                if (playerId is null) gateway.WatchGame(gameId);
                else gateway.JoinGame(gameId);
            }
            catch (XmageException)
            {
                // XMage pushes the board to the seat either way (User.onReconnect); the join only names it in the game's chat.
            }
        });
        return true;
    }

    private async Task<bool> RefusedWhileRestoringAsync(ClientMessage message)
    {
        if (_gateway is not { IsRestoring: true }) return false;
        // What the bridge answers from what it has needs no line.
        if (message is HeartbeatMessage or RequestViewMessage or ReadChatMessage) return false;
        await RefuseWhileRestoringAsync(message.RequestId).ConfigureAwait(false);
        return true;
    }

    private Task RefuseWhileRestoringAsync(string requestId)
        => Reject(requestId, "The line to the XMage server is being restored. Try again when it is back.");

    /// <summary>
    /// The client's socket closed. In a running game the seat stays XMage's to hold, so the return ticket can take it
    /// back; anywhere else the player leaves XMage as before.
    /// </summary>
    private void EndXmageSide()
    {
        var gateway = _gateway;
        _gateway = null;
        if (gateway is null) return;
        if (_game is { IsWatcher: false, IsOver: false }) gateway.LeaveKeepingSeat();
        else gateway.Dispose();
    }

    // ------------------------------------------------------------------ the return ticket

    private async Task IssueTokenAsync(RejoinTokenMessage request)
    {
        if (!Guid.TryParse(request.LobbyId, out var tableId) || _joined != tableId
            || _game is not { IsWatcher: false, IsOver: false } game || game.TableId != tableId)
        {
            await Reject(request.RequestId, "You are not seated in this game - ask for the token before you lose the connection.")
                .ConfigureAwait(false);
            return;
        }

        var gateway = Gateway();
        _ticketTable = tableId;
        await SendAsync(new RejoinTokenIssuedMessage
        {
            RequestId = request.RequestId,
            LobbyId = request.LobbyId,
            RejoinToken = TicketFor(gateway, game).Encode(),
        }).ConfigureAwait(false);
    }

    private XmageReturnTicket TicketFor(XmageGateway gateway, XmageGameRoom game)
    {
        List<string> bots;
        lock (_state) bots = _hostBots.Where(bot => bot.TableId == game.TableId).Select(bot => bot.Name).ToList();
        return new XmageReturnTicket(_config.XmageEndpoint, gateway.GuestName, gateway.RestoreSessionId, game.TableId, game.GameId, bots);
    }

    /// <summary>The ticket of a hello that comes back to a match, or null for an ordinary hello.</summary>
    private XmageReturnTicket? ReturnTicketOf(HelloMessage hello, out string? refusal)
    {
        refusal = null;
        if (string.IsNullOrEmpty(hello.RejoinToken)) return null;
        if (!XmageReturnTicket.TryDecode(hello.RejoinToken, out var ticket) || ticket is null
            || (hello.ReturnLobbyId is { Length: > 0 } lobby && lobby != ticket.LobbyId))
        {
            refusal = "The match you want to return to no longer exists.";
            return null;
        }

        refusal = OtherServer(ticket);
        if (refusal is not null) return null;
        _rejoining = ticket.TableId;
        return ticket;
    }

    private string? OtherServer(XmageReturnTicket ticket)
    {
        if (string.Equals(ticket.Endpoint, _config.XmageEndpoint, StringComparison.OrdinalIgnoreCase)) return null;
        var refusal = $"That seat is on the XMage server at {ticket.Endpoint}, and this bridge serves {_config.XmageEndpoint}.";
        return refusal;
    }

    /// <summary>
    /// A hello with a ticket signed in with its restore id: XMage names the game again when it gave the user back. The
    /// hello is refused when it does not, and the line goes without taking anything off XMage's tables.
    /// </summary>
    private async Task<bool> ClaimSeatAsync(string requestId, XmageGateway gateway, XmageReturnTicket ticket)
    {
        // The client gives one try about twelve seconds; XMage sends the game again right after the sign-in.
        var window = _config.GameStartWindow < TimeSpan.FromSeconds(6) ? _config.GameStartWindow : TimeSpan.FromSeconds(6);
        var held = await Task.Run(() => AwaitSeat(gateway, ticket, window)).ConfigureAwait(false);
        if (held is not null)
        {
            _held = held;
            return true;
        }

        _gateway = null;
        _rejoining = null;
        gateway.LeaveKeepingSeat();
        await Reject(requestId, "The match you want to return to no longer exists.").ConfigureAwait(false);
        return false;
    }

    private static HeldSeat? AwaitSeat(XmageGateway gateway, XmageReturnTicket ticket, TimeSpan window)
        => gateway.AwaitGameStart(ticket.TableId, window, out var game, out var player) && player is { } seat
            && (ticket.GameId is null || ticket.GameId == game)
            ? new HeldSeat(ticket, game, seat)
            : null;

    private async Task RejoinAsync(RejoinLobbyMessage rejoin)
    {
        try
        {
            await ReturnAsync(rejoin).ConfigureAwait(false);
        }
        finally
        {
            _rejoining = null;
        }
    }

    private async Task ReturnAsync(RejoinLobbyMessage rejoin)
    {
        if (string.IsNullOrEmpty(rejoin.RejoinToken))
        {
            await Reject(rejoin.RequestId, "Rejoining needs the token the server gave you when it held your seat.").ConfigureAwait(false);
            return;
        }

        if (!XmageReturnTicket.TryDecode(rejoin.RejoinToken, out var ticket) || ticket is null || ticket.LobbyId != rejoin.LobbyId)
        {
            await Reject(rejoin.RequestId, "That token does not match a seat being held in this game.").ConfigureAwait(false);
            return;
        }

        if (OtherServer(ticket) is { } elsewhere)
        {
            await Reject(rejoin.RequestId, elsewhere).ConfigureAwait(false);
            return;
        }

        if (_game is { IsOver: false } running && running.TableId == ticket.TableId)
        {
            await Reject(rejoin.RequestId, "You are already in this game.").ConfigureAwait(false);
            return;
        }

        if (_joined is not null || _hosted is not null)
        {
            await Reject(rejoin.RequestId, "Leave the table you are at first; then you can return to your match.").ConfigureAwait(false);
            return;
        }

        var gateway = Gateway();
        _rejoining = ticket.TableId;
        var held = _held is { } claimed && claimed.Ticket.TableId == ticket.TableId ? claimed : null;
        _held = null;

        // XMage may have handed the seat to the hello already: same name, same host.
        if (held is null && string.Equals(gateway.GuestName, ticket.Guest, StringComparison.OrdinalIgnoreCase))
            held = await Task.Run(() => AwaitSeat(gateway, ticket, TimeSpan.FromMilliseconds(300))).ConfigureAwait(false);

        if (held is null)
        {
            try
            {
                await Task.Run(() => gateway.Rebind(ticket.Guest, ticket.RestoreSessionId)).ConfigureAwait(false);
            }
            catch (XmageRejectException refused)
            {
                await Reject(rejoin.RequestId, refused.ServerMessage is { Length: > 0 } words
                    ? $"XMage did not give the seat back: {words}"
                    : "XMage did not give the seat back.").ConfigureAwait(false);
                return;
            }
            catch (XmageException error)
            {
                await Reject(rejoin.RequestId, $"The XMage server at {_config.XmageEndpoint} could not be reached: {error.Message}")
                    .ConfigureAwait(false);
                return;
            }

            if (_identity is { } identity) _identity = identity with { DisplayName = gateway.GuestName };
            held = await Task.Run(() => AwaitSeat(gateway, ticket, _config.GameStartWindow)).ConfigureAwait(false);
        }

        if (held is null)
        {
            await Reject(rejoin.RequestId, "The match you want to return to no longer exists.").ConfigureAwait(false);
            return;
        }

        await SitDownAgainAsync(rejoin.RequestId, held).ConfigureAwait(false);
    }

    /// <summary>
    /// Sits the player down in the game XMage gave back: the room first, then the board XMage pushed after the sign-in,
    /// then the chats. The answer goes out before the board, as the own server answers a rejoin with the room and then
    /// sends the view.
    /// </summary>
    private async Task SitDownAgainAsync(string requestId, HeldSeat held)
    {
        var gateway = Gateway();
        var ticket = held.Ticket;
        var tableId = ticket.TableId;
        var table = FindTable(tableId);
        _joined = tableId;
        _visited = null;
        _abandoned = null;
        _betweenGames = null;
        // The deck is XMage's now and was never this bridge's to keep; the next game of a longer match uses it by XMage's clock.
        _deck = null;
        _ready = false;
        if (table is not null && string.Equals(HostOf(table), gateway.GuestName, StringComparison.OrdinalIgnoreCase)) _hosted = tableId;

        var room = new XmageGameRoom(ticket.LobbyId, tableId, held.GameId, held.PlayerId,
            call => gateway.Game(call), message => _ = SendAsync(message))
        {
            SessionId = gateway.Session.SessionId,
            GatewayStop = () => gateway.StopWatching(held.GameId),
        };
        lock (_state) _game = room;
        gateway.JoinGame(held.GameId);

        _lobby = SeatedView(tableId, table);
        await SendAsync(new LobbyStateMessage { RequestId = requestId, Lobby = _lobby }).ConfigureAwait(false);
        room.Replay(gateway.AttachGameSink(room.Handle));
        if (_hosted != tableId) _ = Task.Run(() => FollowHostAsync(tableId, room));
        JoinGameChat(ticket.LobbyId, held.GameId);

        if (ticket.Bots.Count > 0)
        {
            var notice = $"Your bots at this table ({string.Join(", ", ticket.Bots)}) ended with the program and do not come "
                + "back: XMage counts their seats as given up.";
            await SendAsync(new ErrorMessage { Reason = notice }).ConfigureAwait(false);
        }
    }
}
