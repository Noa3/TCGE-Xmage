// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Diagnostics;
using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>How a host bot plays: how long it thinks and when it asks again.</summary>
public sealed record XmageBotOptions
{
    /// <summary>A short pause before each answer, so a burst of pushes is read as one state.</summary>
    public TimeSpan ThinkDelay { get; init; } = TimeSpan.FromMilliseconds(150);

    /// <summary>How long an answered question may stay open with no new push before the bot answers it again.</summary>
    public TimeSpan RetryAfter { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>How long a dialog the bridge cannot show may stay open before the bot concedes.</summary>
    public TimeSpan RefusedGrace { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Every line of the bot's trace, for a live run that keeps evidence; null keeps only the last lines.</summary>
    public Action<string>? Trace { get; init; }
}

/// <summary>What one bot did in one game, for the host's notice and a live run's evidence.</summary>
public sealed class XmageBotStats
{
    public int Views;
    public int Answers;
    public int Actions;
    public int Fallbacks;
    public int Retries;
    public int Refusals;
    public int MaxTurn;
    public int Games;
    public string? Result;
    public bool? Won;
    public string? ConcededBecause;
    public int MaxRepeat;
    public DateTime? StartedAt;
    public DateTime? EndedAt;
}

/// <summary>
/// Plays one seat of an XMage game in-process: the bridge's own <see cref="XmageGameRoom"/> on a session of the
/// bot's own, read through the same <see cref="PlayerView"/> a human client of the bridge gets, and answered
/// through the same <see cref="XmageGameRoom.Submit"/>/<see cref="XmageGameRoom.Answer"/> a client's requests use.
/// </summary>
/// <remarks>
/// <para>
/// <b>Never silent, never stuck.</b> A worker thread reads the newest view and answers the open question within
/// about a second (<see cref="XmageHostBotPolicy"/>). An answer XMage refuses is replaced by the safest default; a
/// question that stays open with no new push is answered again; a dialog the bridge cannot show, or a loop the
/// policy cannot leave, ends in a concession whose reason goes to the host.
/// </para>
/// </remarks>
public sealed partial class XmageBotPlayer : IDisposable
{
    private readonly string _name;
    private readonly XmageGateway _gateway;
    private readonly Guid _tableId;
    private readonly XmageBotOptions _options;
    private readonly Action<string> _notify;
    private readonly AutoResetEvent _signal = new(false);
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly ConcurrentQueue<string> _recent = new();
    private readonly Thread _worker;

    private XmageGameRoom? _room;
    private XmageHostBotMemory _memory = new();
    private Seen? _latest;
    private long _revision;
    private bool _errorSinceAnswer;
    private DecisionId? _handled;
    private long _handledRevision;
    private DateTime _handledAt;
    private int _handledTries;
    private DateTime? _refusedSince;
    private bool _over;
    private DateTime? _overSeen;

    /// <summary>
    /// A view with the question it was built for. The priority window has no decision in the view, so the id that
    /// tells one window from the next is read in the same breath as the view.
    /// </summary>
    private sealed record Seen(ViewMessage Message, DecisionId? Question);

    public XmageBotPlayer(string name, XmageGateway gateway, Guid tableId, XmageBotOptions? options, Action<string> notify)
    {
        _name = name;
        _gateway = gateway;
        _tableId = tableId;
        _options = options ?? new XmageBotOptions();
        _notify = notify;
        _gateway.GameStarted += OnGameStarted;
        _gateway.UserRequestReceived += request =>
        {
            if (_room is { } room && (request.GameId is null || request.GameId == room.GameId)) room.OfferPermission(request);
        };
        _worker = new Thread(Run) { IsBackground = true, Name = $"xmage-host-bot-{name}" };
        _worker.Start();
    }

    /// <summary>The game this bot plays, once XMage started one.</summary>
    public XmageGameRoom? Room => _room;

    /// <summary>Whether a game is running that this bot plays.</summary>
    public bool IsPlaying => _room is { IsOver: false };

    /// <summary>What the bot did so far.</summary>
    public XmageBotStats Stats { get; } = new();

    /// <summary>The last lines of the bot's trace.</summary>
    public IReadOnlyList<string> RecentTrace => _recent.ToArray();

    /// <summary>The newest view the bot read.</summary>
    public PlayerView? LatestView => Volatile.Read(ref _latest)?.Message.View;

    /// <summary>Raised once when a game this bot plays ends.</summary>
    public event Action<XmageBotStats>? GameOver;

    /// <summary>Gives the running game up and says why. Nothing happens when no game runs.</summary>
    public void Concede(string why)
    {
        if (_room is not { IsOver: false } room) return;
        Stats.ConcededBecause ??= why;
        Trace($"concede: {why}");
        room.Submit(new ConcedeAction { Player = LatestView?.Viewer ?? PlayerId.None });
    }

    private void OnGameStarted(Guid gameId, Guid? playerId, Guid tableId)
    {
        if (tableId != _tableId || playerId is null) return;
        _ = Task.Run(() =>
        {
            try
            {
                lock (_gate)
                {
                    if (_room is { IsOver: false } running && running.GameId == gameId) return;
                    _gateway.JoinGame(gameId);
                    var room = new XmageGameRoom(_tableId.ToString("N"), _tableId, gameId, playerId,
                        call => _gateway.Game(call), OnRoomMessage)
                    {
                        SessionId = _gateway.Session.SessionId,
                    };
                    _room = room;
                    _memory = new XmageHostBotMemory();
                    _over = false;
                    _overSeen = null;
                    _handled = null;
                    Stats.Games++;
                    Stats.StartedAt = DateTime.UtcNow;
                    Trace($"joined game {gameId:N} as {playerId:N}");
                    room.Replay(_gateway.AttachGameSink(room.Handle));
                }
            }
            catch (Exception error)
            {
                _notify($"{_name} could not join the game XMage started: {error.Message}");
            }
        });
    }

    private void OnRoomMessage(ServerMessage message)
    {
        switch (message)
        {
            case ViewMessage view:
                // The room sends its views while it holds its own lock, so this reads the state the view shows.
                Volatile.Write(ref _latest, new Seen(view, _room?.OpenQuestion));
                Interlocked.Increment(ref _revision);
                Stats.Views++;
                if (view.View is { } seen) Stats.MaxTurn = Math.Max(Stats.MaxTurn, seen.TurnNumber);
                break;
            case MatchOverMessage over:
                Stats.Result = over.Detail;
                // XMage's own sentence decides: the winner list is only filled when the end summary names the seat.
                Stats.Won = over.Winners.Contains(_name)
                    || over.Detail.StartsWith("You won the game", StringComparison.Ordinal);
                Stats.EndedAt = DateTime.UtcNow;
                break;
            case ErrorMessage error:
                Trace($"bridge said: {error.Reason}");
                _errorSinceAnswer = true;
                break;
        }

        _signal.Set();
    }

    private void Run()
    {
        while (!_stop.IsCancellationRequested)
        {
            _signal.WaitOne(TimeSpan.FromMilliseconds(500));
            try
            {
                Step();
            }
            catch (Exception error)
            {
                // A policy or bridge bug must not end the worker: the next view tries again.
                Trace($"step failed: {error.GetType().Name}: {error.Message}");
            }
        }
    }

    private void Step()
    {
        if (_room is not { } room) return;
        if (room.IsOver)
        {
            if (_over) return;
            // The end view and the end summary arrive in one push, one after the other: wait a moment for the
            // summary so the result is in the record.
            _overSeen ??= DateTime.UtcNow;
            if (Stats.Result is null && DateTime.UtcNow - _overSeen < TimeSpan.FromSeconds(2)) return;
            _over = true;
            Stats.MaxRepeat = Math.Max(Stats.MaxRepeat, _memory.MaxRepeat);
            Stats.EndedAt ??= DateTime.UtcNow;
            Trace($"game over: {Stats.Result} | won {Stats.Won} | turns {Stats.MaxTurn} | views {Stats.Views} | "
                + $"answers {Stats.Answers} | actions {Stats.Actions} | fallbacks {Stats.Fallbacks} | retries {Stats.Retries} | "
                + $"refusals {Stats.Refusals} | max repeat {Stats.MaxRepeat} | conceded {Stats.ConcededBecause ?? "no"}");
            GameOver?.Invoke(Stats);
            return;
        }

        if (room.RefusedPrompt is { } unshown)
        {
            _refusedSince ??= DateTime.UtcNow;
            if (DateTime.UtcNow - _refusedSince > _options.RefusedGrace)
            {
                var why = $"XMage asked something the bridge cannot show, so the bot cannot answer it ({unshown})";
                _notify($"{_name} concedes: {why}");
                Concede(why);
                _refusedSince = DateTime.MaxValue - TimeSpan.FromDays(1);
            }

            return;
        }

        _refusedSince = null;
        var seen = Volatile.Read(ref _latest);
        if (seen?.Message.View is not { } view) return;
        // A question shows as a decision, the priority window as offers with a pass among them. A view with neither
        // asks nothing of this seat - also while the queue of the last answer is still answering a re-ask.
        var decision = view.PendingDecisions.FirstOrDefault();
        if ((decision?.Id ?? (XmageHostBotPolicy.MayPass(view) ? seen.Question : null)) is not { } question) return;
        var revision = Interlocked.Read(ref _revision);

        if (_handled == question)
        {
            var stale = revision == _handledRevision && DateTime.UtcNow - _handledAt > _options.RetryAfter;
            var refused = _errorSinceAnswer;
            if ((!stale && !refused) || _handledTries >= 3) return;
            _errorSinceAnswer = false;
            _handledTries++;
            Stats.Retries++;
            Trace($"asking again ({(refused ? "XMage refused the answer" : "no push since the answer")}): {decision?.Prompt ?? "priority"}");
            Execute(room, view, question, XmageHostBotPolicy.Default(view, decision, "the safest default after a retry"), revision);
            return;
        }

        if (_options.ThinkDelay > TimeSpan.Zero)
        {
            Thread.Sleep(_options.ThinkDelay);
            if (Interlocked.Read(ref _revision) != revision)
            {
                _signal.Set();
                return;
            }
        }

        XmageBotMove move;
        try
        {
            move = XmageHostBotPolicy.Decide(view, _memory);
        }
        catch (Exception error)
        {
            Stats.Fallbacks++;
            move = XmageHostBotPolicy.Default(view, decision, $"the policy failed ({error.GetType().Name}): the default");
        }

        _handledTries = 0;
        Execute(room, view, question, move, revision);
    }

    private void Execute(XmageGameRoom room, PlayerView view, DecisionId question, XmageBotMove move, long revision)
    {
        _handled = question;
        _handledRevision = revision;
        _handledAt = DateTime.UtcNow;
        _errorSinceAnswer = false;
        var refusal = Apply(room, view, move);
        if (refusal is null) return;

        // The bridge refused the answer: the safest default instead, once.
        Stats.Refusals++;
        Trace($"refused ({refusal}); the default instead");
        var fallback = XmageHostBotPolicy.Default(view, view.PendingDecisions.FirstOrDefault(), "the bridge refused the first answer");
        if (fallback == move) return;
        Stats.Fallbacks++;
        if (Apply(room, view, fallback) is { } again) Trace($"the default was refused too: {again}");
    }

    private string? Apply(XmageGameRoom room, PlayerView view, XmageBotMove move)
    {
        Trace($"t{view.TurnNumber} {view.PhaseStep ?? view.Phase} '{view.PendingDecisions.FirstOrDefault()?.Prompt ?? "priority"}': {Describe(move)}");
        switch (move)
        {
            case XmageBotMove.Act act:
                Stats.Actions++;
                return room.Submit(act.Action);
            case XmageBotMove.Answer answer:
                Stats.Answers++;
                return room.Answer(answer.Decision, answer.Options);
            case XmageBotMove.Concede concede:
                _notify($"{_name} concedes: {concede.Why}");
                Concede(concede.Why);
                return null;
            default:
                return null;
        }
    }

    private static string Describe(XmageBotMove move) => move switch
    {
        XmageBotMove.Act act => $"{act.Action.GetType().Name} - {act.Why}",
        XmageBotMove.Answer answer => $"[{string.Join(",", answer.Options.Select(id => id.Length > 8 ? id[..8] : id))}] - {answer.Why}",
        XmageBotMove.Concede concede => $"concede - {concede.Why}",
        _ => move.Why,
    };

    private void Trace(string line)
    {
        var stamped = $"{DateTime.UtcNow:HH:mm:ss.fff} {_name}: {line}";
        _options.Trace?.Invoke(stamped);
        _recent.Enqueue(stamped);
        while (_recent.Count > 200) _recent.TryDequeue(out _);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _signal.Set();
        _gateway.GameStarted -= OnGameStarted;
    }
}

/// <summary>
/// A bot the host of a table set into a person's seat on a server without a game AI: a guest XMage session of its
/// own, seated like any person, playing in-process through <see cref="XmageBotPlayer"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>A non-owner join, on purpose.</b> XMage removes a whole table when its OWNER seats somebody with a deck the
/// format refuses; the same refusal for any other session only answers false with a notice. The bot is such an
/// other session, so a deck XMage refuses refuses only the bot, and the table and everybody at it stay.
/// </para>
/// <para>
/// <b>Taking it back</b> is the bot leaving the table (<c>roomLeaveTableOrTournament</c>, which releases the
/// caller's own seat only) and signing out. Nobody else is touched.
/// </para>
/// </remarks>
public sealed partial class XmageHostBot : IDisposable
{
    private readonly XmageGateway _gateway;
    private int _disposed;

    private XmageHostBot(XmageGateway gateway, XmageBotOptions? options, Action<string> notify)
    {
        _gateway = gateway;
        _notify = notify;
        _options = options;
        _gateway.ConnectionLost += reason =>
        {
            if (Volatile.Read(ref _disposed) == 0) _notify($"{Name} lost its XMage connection: {reason}");
        };
        WatchLine();
        _gateway.Start();
    }

    private readonly Action<string> _notify;
    private readonly XmageBotOptions? _options;

    /// <summary>The name XMage knows the bot by, and the name its seat shows.</summary>
    public string Name => _gateway.GuestName;

    /// <summary>The table the bot sits at, or null.</summary>
    public Guid? TableId { get; private set; }

    /// <summary>The deck it sits with.</summary>
    public XmageDeck? Deck { get; private set; }

    /// <summary>The bridge deck id of that deck, when the host's connection knows one.</summary>
    public string? DeckId { get; private set; }

    /// <summary>The player of the bot's seat, once it sits.</summary>
    public XmageBotPlayer? Player { get; private set; }

    /// <summary>The bot's own XMage session.</summary>
    public XmageGateway Gateway => _gateway;

    /// <summary>
    /// The guest name of the n-th host bot: the host's XMage name folded to what the local XMage default allows
    /// (3-14 characters of <c>[a-z0-9_]</c>) plus <c>_h</c>n.
    /// </summary>
    public static string NameFor(string hostName, int number)
    {
        var suffix = $"_h{number}";
        var stem = new string(hostName.ToLowerInvariant()
            .Where(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')
            .ToArray());
        stem = stem[..Math.Min(stem.Length, 14 - suffix.Length)];
        return stem.Length == 0 ? "bot" + suffix : stem + suffix;
    }

    /// <summary>
    /// Signs a host bot in under the first free name <c>host_h1</c>, <c>host_h2</c>... that is neither one of
    /// <paramref name="taken"/> nor declined by XMage. Returns the bot, or the sentence why there is none.
    /// </summary>
    public static async Task<(XmageHostBot? Bot, string? Refusal)> ConnectAsync(BridgeConfig config, string hostName,
        IReadOnlyCollection<string> taken, Action<string> notify, XmageBotOptions? options = null)
    {
        string? declined = null;
        var tried = 0;
        for (var number = 1; number <= 30 && tried < 9; number++)
        {
            var name = NameFor(hostName, number);
            if (taken.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
            tried++;
            try
            {
                var session = await Task.Run(() => XmageLines.Open(config, name)).ConfigureAwait(false);
                return (new XmageHostBot(new XmageGateway(session, config), options, notify), null);
            }
            catch (XmageRejectException error)
            {
                // Nearly always the name is taken; the next number is tried.
                declined = error.ServerMessage is { Length: > 0 } words ? words : error.Message;
            }
            catch (XmageException error)
            {
                return (null, $"the bridge could not open the bot's own XMage session ({error.Message})");
            }
        }

        return (null, $"XMage declined every name the bridge tried for the bot ({declined ?? "no name was free"})");
    }

    /// <summary>
    /// Sits down at a table as a person (<c>roomJoinTable</c>, <c>HUMAN</c>) with the deck. Returns null, or the
    /// refusal in XMage's words.
    /// </summary>
    public string? Join(Guid tableId, XmageDeck deck, string? deckId, string password)
    {
        string? refusal;
        bool joined;
        try
        {
            joined = _gateway.JoinTable(tableId, deck, password, waitForConfirmation: true, out refusal);
        }
        catch (XmageRejectException error)
        {
            joined = false;
            refusal = XmageGateway.SeatRefusal(error, Name);
        }
        catch (XmageException error)
        {
            joined = false;
            refusal = error.Message;
        }

        if (!joined) return refusal ?? "XMage declined the seat.";
        TableId = tableId;
        Deck = deck;
        DeckId = deckId;
        Player?.Dispose();
        Player = new XmageBotPlayer(Name, _gateway, tableId, _options, _notify);
        return null;
    }

    /// <summary>Stands up: the bot's own seat only. True when XMage released it.</summary>
    public bool Leave()
    {
        if (TableId is not { } table) return true;
        bool left;
        try
        {
            left = _gateway.TryLeaveTable(table);
        }
        catch (XmageException)
        {
            left = false;
        }

        if (left) TableId = null;
        return left;
    }

    /// <summary>
    /// Ends the bot: concedes a running game (saying why), leaves the table, signs out. Idempotent, and it never
    /// throws - a bot going away must not take its host's connection with it.
    /// </summary>
    public void Shutdown(string why)
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try
        {
            if (Player is { IsPlaying: true } player)
            {
                player.Concede(why);
                // The concession is a call on the wire; give XMage a moment to take it before the session goes.
                var deadline = Stopwatch.StartNew();
                while (player.IsPlaying && deadline.Elapsed < TimeSpan.FromSeconds(3)) Thread.Sleep(100);
                try
                {
                    player.Room?.Leave();
                }
                catch (Exception)
                {
                    // Best effort.
                }
            }

            Leave();
        }
        catch (Exception)
        {
            // Best effort: the session goes either way.
        }
        finally
        {
            Player?.Dispose();
            try
            {
                _gateway.Dispose();
            }
            catch (Exception)
            {
                // Already gone.
            }
        }
    }

    public void Dispose() => Shutdown("the bot was removed");
}
