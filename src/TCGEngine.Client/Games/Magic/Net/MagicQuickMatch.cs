// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using TCGEngine.Client.Presentation;
using TCGEngine.Server;

namespace TCGEngine.Client.Net;

/// <summary>Prepares a normal, strictly validated Magic match against bots through the existing server protocol.</summary>
public sealed class MagicQuickMatch(Func<ClientMessage, CancellationToken, Task> send)
{
    private readonly object _gate = new();
    private Pending? _pending;
    private bool _started;

    private sealed class Pending(string requestId, Type[] expected)
    {
        public string RequestId { get; } = requestId;
        public Type[] Expected { get; } = expected;
        public Dictionary<Type, ServerMessage> Replies { get; } = new();
        public TaskCompletionSource<IReadOnlyDictionary<Type, ServerMessage>> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Receives only messages from the connection that owns this setup.</summary>
    public void Observe(ServerMessage message)
    {
        lock (_gate)
        {
            var pending = _pending;
            if (pending is null || message.RequestId != pending.RequestId || pending.Completion.Task.IsCompleted) return;
            if (message is ActionRejectedMessage or ErrorMessage)
            {
                // Remote prose can contain private deck details; the UI uses a local, translated failure.
                pending.Completion.TrySetException(new InvalidOperationException("The server refused the Magic setup."));
                return;
            }
            var type = message.GetType();
            if (!pending.Expected.Contains(type)) return;
            pending.Replies.TryAdd(type, message);
            if (pending.Expected.All(pending.Replies.ContainsKey))
                pending.Completion.TrySetResult(new Dictionary<Type, ServerMessage>(pending.Replies));
        }
    }

    /// <summary>What is played: the format, the player's deck text and one deck text per bot.</summary>
    /// <param name="Commander">The Commander arrangement (40 life, 2 to 4 seats); otherwise a duel at 20 life.</param>
    public sealed record Table(bool Commander, string PlayerDeck, IReadOnlyList<string> BotDecks, bool OpeningHandAssist = false)
    {
        /// <summary>Most bots one table takes: Commander is played by up to four here, a duel by two.</summary>
        public const int MaxCommanderBots = 3;

        internal string GameFormat => Commander ? MagicFormat.Commander.Name : MagicFormat.Constructed.Name;
        internal string Seating => Commander ? LobbyFormat.Commander : LobbyFormat.Duel;
        internal int Life => Commander ? 40 : 20;
        internal int Seats => BotDecks.Count + 1;
    }

    /// <summary>The duel between two of the packaged Constructed decks.</summary>
    public Task<ViewMessage> StartAsync(string sessionId, string roomName, int playerDeck, int botDeck,
        bool openingHandAssist = false, CancellationToken cancellationToken = default)
    {
        if (playerDeck is < 0 or > 5 || botDeck is < 0 or > 5) throw new ArgumentOutOfRangeException(nameof(playerDeck));
        // Read both complete packaged lists before creating any server-side state.
        return StartAsync(sessionId, roomName, new Table(false, BundledMagicExampleDecks.Read(playerDeck),
            [BundledMagicExampleDecks.Read(botDeck)], openingHandAssist), cancellationToken);
    }

    public async Task<ViewMessage> StartAsync(string sessionId, string roomName, Table table, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentNullException.ThrowIfNull(table);
        cancellationToken.ThrowIfCancellationRequested();
        if (table.BotDecks.Count < 1 || table.BotDecks.Count > (table.Commander ? Table.MaxCommanderBots : 1))
            throw new ArgumentOutOfRangeException(nameof(table));
        lock (_gate)
        {
            if (_started) throw new InvalidOperationException("This Magic setup has already started.");
            _started = true;
        }
        var created = await ExchangeAsync(new CreateLobbyMessage
        {
            Name = roomName, Format = table.Seating, GameFormat = table.GameFormat, MaxPlayers = table.Seats,
            StartingLife = table.Life, MulliganRule = "london", TurnLimitSeconds = 0, Private = true,
            AllowSpectators = false, Commander = table.Commander, Teams = false, Rollback = false,
            OpeningHandAssist = table.OpeningHandAssist,
        }, cancellationToken, typeof(LobbyStateMessage));
        var room = ((LobbyStateMessage)created[typeof(LobbyStateMessage)]).Lobby;
        var lobbyId = room.LobbyId;
        ValidateRoom(room, lobbyId, sessionId, table);
        if (room.Seats[0].SessionId != sessionId || !room.Seats[0].Occupied || room.Seats[0].IsBot
            || room.Seats.Skip(1).Any(seat => seat.Occupied) || room.Seats.Any(seat => seat.DeckId.Length != 0))
            throw new InvalidDataException("The new Magic room did not confirm its empty deck assignments.");

        for (var seat = 1; seat < table.Seats; seat++)
        {
            var bot = await ExchangeAsync(new SetSeatBotMessage { LobbyId = lobbyId, Seat = seat, IsBot = true },
                cancellationToken, typeof(LobbyStateMessage));
            room = ((LobbyStateMessage)bot[typeof(LobbyStateMessage)]).Lobby;
            ValidateRoom(room, lobbyId, sessionId, table);
            if (!room.Seats[seat].Occupied || !room.Seats[seat].IsBot)
                throw new InvalidDataException("The Magic opponent seat was not confirmed.");
        }

        var deckIds = new List<string> { await ImportAsync(table.PlayerDeck, null) };
        for (var seat = 1; seat < table.Seats; seat++) deckIds.Add(await ImportAsync(table.BotDecks[seat - 1], seat));
        var ready = await ExchangeAsync(new SetReadyMessage { LobbyId = lobbyId, Ready = true },
            cancellationToken, typeof(LobbyStateMessage));
        room = ((LobbyStateMessage)ready[typeof(LobbyStateMessage)]).Lobby;
        ValidateRoom(room, lobbyId, sessionId, table);
        if (!room.ReadyToStart || room.Seats[0].SessionId != sessionId || room.Seats[0].IsBot
            || room.Seats.Skip(1).Any(seat => !seat.IsBot) || !room.Seats.Select(seat => seat.DeckId).SequenceEqual(deckIds))
            throw new InvalidDataException("The Magic room did not confirm every ready deck assignment.");

        var started = await ExchangeAsync(new StartMatchMessage { LobbyId = lobbyId }, cancellationToken, typeof(ViewMessage));
        var view = (ViewMessage)started[typeof(ViewMessage)];
        if (view.LobbyId != lobbyId || view.View is null || view.View.Players.Count != table.Seats
            || view.View.Viewer.Value != 0 || view.View.Outcome is not null)
            throw new InvalidDataException("The server did not confirm a playable Magic match.");
        return view;

        async Task<string> ImportAsync(string text, int? targetSeat)
        {
            var imported = await ExchangeAsync(new ImportDeckMessage { LobbyId = lobbyId, Text = text, TargetSeat = targetSeat },
                cancellationToken, typeof(DeckImportedMessage), typeof(LobbyStateMessage));
            var receipt = (DeckImportedMessage)imported[typeof(DeckImportedMessage)];
            var assigned = ((LobbyStateMessage)imported[typeof(LobbyStateMessage)]).Lobby;
            ValidateRoom(assigned, lobbyId, sessionId, table);
            if (receipt.DeckId.Length == 0 || receipt.Cards < (table.Commander ? 100 : 60) || receipt.Error.Length != 0
                || receipt.Unresolved.Count != 0 || assigned.Seats[targetSeat ?? 0].DeckId != receipt.DeckId)
                throw new InvalidDataException("The server did not confirm the complete Magic deck assignment.");
            return receipt.DeckId;
        }
    }

    private static void ValidateRoom(LobbyView room, string lobbyId, string sessionId, Table table)
    {
        if (string.IsNullOrWhiteSpace(lobbyId) || room.LobbyId != lobbyId || room.HostSessionId != sessionId
            || room.GameId != "magic" || room.GameFormat != table.GameFormat || room.Format != table.Seating
            || room.Commander != table.Commander || room.Started || !room.RequiresDeckAssignments
            || room.MaxPlayers != table.Seats || room.Seats.Count != table.Seats
            || room.Seats.Where((seat, index) => seat.Index != index).Any() || room.StartingLife != table.Life
            || room.MulliganRule != "london" || room.TurnLimitSeconds != 0 || !room.Private || room.AllowSpectators
            || room.OpeningHandAssist != table.OpeningHandAssist)
            throw new InvalidDataException("The server did not confirm the requested local Magic format.");
    }

    private async Task<IReadOnlyDictionary<Type, ServerMessage>> ExchangeAsync(ClientMessage command,
        CancellationToken cancellationToken, params Type[] expected)
    {
        command = command with { RequestId = "quick-magic-" + Guid.NewGuid().ToString("N") };
        var pending = new Pending(command.RequestId, expected);
        lock (_gate)
        {
            if (_pending is not null) throw new InvalidOperationException("A Magic setup request is already pending.");
            _pending = pending;
        }
        try
        {
            await send(command, cancellationToken);
            // Delivery may have happened. Never retry an import or a start automatically.
            return await QuickMatchAnswer.WaitAsync(pending.Completion.Task,
                "The Magic setup was not confirmed before its deadline.", cancellationToken);
        }
        finally
        {
            lock (_gate) { if (ReferenceEquals(_pending, pending)) _pending = null; }
        }
    }
}
