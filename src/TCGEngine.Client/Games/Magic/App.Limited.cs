// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Client.Presentation;
using TCGEngine.Core;
using TCGEngine.Server;

namespace TCGEngine.Client;

/// <summary>
/// Limited events in the client: the event screen, the server's Limited messages, and the hand-off between the event
/// and the match rooms of its pairings.
/// </summary>
/// <remarks>
/// <para>
/// <b>Hand-off.</b> When a pairing's room starts, the server seats the player in it and announces the room
/// (<see cref="LobbyStateMessage"/> of a room whose host is <c>limited:&lt;event&gt;</c>) before its first view. The
/// client takes the room as its own, asks for its view and opens the ordinary table; the room screen is skipped,
/// since nothing in it is the player's to set. When the match is over, the server moves the session back to the
/// event and pushes the event state; the result screen then offers the way back to the event instead of a rematch.
/// Leaving the room locally sends nothing: the server has already moved the session.
/// </para>
/// </remarks>
public partial class App
{
    private readonly LimitedEventSession _limited = new();
    private LimitedEventScreen? _limitedScreen;

    /// <summary>The Limited event screen when it is shown; for checks and tours.</summary>
    public LimitedEventScreen? VisibleLimited => _limitedScreen is not null && IsInstanceValid(_limitedScreen)
        && _limitedScreen.IsInsideTree() && !_limitedScreen.IsQueuedForDeletion() ? _limitedScreen : null;

    /// <summary>The session's Limited state; for checks.</summary>
    public LimitedEventSession LimitedSession => _limited;

    private void ShowLimitedEvents()
    {
        Clear();
        _limitedScreen = new LimitedEventScreen { CardLookup = LimitedCardDefinition, OffersPrivate = _model.TableOptions.Contains(TableOptionNames.Private) };
        _limitedScreen.CommandRequested += command => _ = SendLimitedCommandAsync(command);
        _limitedScreen.BackRequested += () => { if (!_limited.InEvent) ShowLobby(); };
        _limitedScreen.ReturnToMatchRequested += ReturnToLimitedMatch;
        _screen.AddChild(_limitedScreen);
        _limitedScreen.Apply(_limited);
        _limitedScreen.RequestOverview();
        if (_limited.InEvent)
            _ = SendAsync(new RequestLimitedStateMessage { RequestId = NewId(), EventId = _limited.EventId });
        _status.Text = UiLocalization.Text("limited.status", _model.DisplayName);
        _status.AddThemeColorOverride("font_color", MatchStyle.Mint);
    }

    /// <summary>The client's own definition of a dealt card, for its tile; null when the bundled catalogue has none.</summary>
    private static CardDefinition? LimitedCardDefinition(LimitedCardView card)
    {
        try
        {
            var pool = WorkshopMagicPool.Value;
            return (card.DefinitionId.Length > 0 ? pool.Find(card.DefinitionId) : null) ?? pool.Find(card.Name);
        }
        catch (TCGEngine.Games.Magic.MagicCardListMissingException) { return null; } // nobody has to load the list to play on a server with its own cards
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            GD.PushWarning("Limited card lookup failed: " + error.GetType().Name);
            return null;
        }
    }

    private async Task SendLimitedCommandAsync(ClientMessage command)
    {
        var screen = _limitedScreen;
        try
        {
            if (_connection is null || !_connection.IsConnected) throw new InvalidOperationException(UiLocalization.Text("common.not_connected"));
            if (IsVisualCheck) VisualCommandStarted?.Invoke(command);
            await _connection.SendAsync(command);
        }
        catch (Exception ex)
        {
            if (screen is not null && IsInstanceValid(screen) && screen.IsInsideTree()) screen.Reject(command.RequestId, ex.Message);
        }
    }

    /// <summary>
    /// Takes the Limited messages and the hand-off messages of an event room; false for everything else, which then
    /// goes the ordinary way.
    /// </summary>
    private bool HandleLimited(ServerMessage message)
    {
        if (HandleSideboard(message)) return true;
        switch (message)
        {
            case WelcomeMessage:
                // A new connection is a new session: the server has already let the old one's seat go.
                _limited.Reset();
                return false;

            case LimitedCatalogMessage or LimitedEventListMessage or LimitedEventStateMessage:
                _limited.Apply(message);
                if (VisibleLimited is { } screen) screen.Apply(_limited, message.RequestId);
                return true;

            case ErrorMessage error when VisibleLimited is { } waiting && waiting.Awaits(error.RequestId):
                waiting.Reject(error.RequestId, ServerTextLocalization.Localize(error.Reason));
                return true;

            case LobbyStateMessage state when LimitedEventSession.IsEventRoom(state.Lobby) && state.Lobby.Started
                && _model.AcceptsRoomState(state) && (state.Lobby.LobbyId != _model.Room.LobbyId || _model.Game is null):
                // The event seated this session in the room of its pairing. The room has nothing to set, so the
                // room screen is skipped: the room becomes the client's room and its view opens the table.
                _matchOver = null;
                _model.Apply(state);
                SyncCardBacks();
                _ = SendAsync(new RequestViewMessage { RequestId = NewId(), LobbyId = state.Lobby.LobbyId });
                return true;

            default:
                return false;
        }
    }

    /// <summary>The result of an event match offers the way back to the event.</summary>
    private void ConfigureLimitedResult(MatchResultScreen result)
    {
        if (!LimitedEventSession.IsEventRoom(_model.Room) || _matchOver?.Series is { Continues: true }) return; // the next game first
        if (!result.EventReturn) result.EventReturnRequested += ReturnToLimitedEvent;
        result.ShowEventReturn();
    }

    /// <summary>
    /// Back from a finished event match to the event: the room is left locally (the server already moved the session
    /// back) and the newest event state is asked for.
    /// </summary>
    private void ReturnToLimitedEvent()
    {
        var eventId = LimitedEventSession.EventIdOfRoom(_model.Room);
        _matchOver = null;
        _model.Apply(new LobbyStateMessage { Lobby = LobbyView.Empty });
        ShowLimitedEvents();
        if (eventId.Length > 0 && eventId != _limited.EventId)
            _ = SendAsync(new RequestLimitedStateMessage { RequestId = NewId(), EventId = eventId });
    }

    /// <summary>From the event screen back to the table of the running match.</summary>
    private void ReturnToLimitedMatch(string roomId)
    {
        if (_model.Room.LobbyId == roomId && _model.Game is not null) { ShowTable(); return; }
        _ = SendAsync(new RequestViewMessage { RequestId = NewId(), LobbyId = roomId });
    }
}
