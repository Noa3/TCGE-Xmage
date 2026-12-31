// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Diagnostics;
using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// Skips unless <c>XMAGE_LIVE_HOSTBOT_SERVER=host:port</c> names a LOCAL XMage server. The bridge then runs with the
/// test switch that ignores the server's game AI, so the host bots (the "any" path of a server without one) play.
/// </summary>
public sealed class XmageLiveHostBotFactAttribute : FactAttribute
{
    public const string ServerVariable = "XMAGE_LIVE_HOSTBOT_SERVER";

    public XmageLiveHostBotFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(ServerVariable) is not { Length: > 0 })
            Skip = $"set {ServerVariable}=host:port (a local XMage server) to run the live host-bot gates";
    }
}

/// <summary>
/// Skips unless both <c>XMAGE_LIVE_SERVER</c> (the public beta) and <c>XMAGE_LIVE_HOSTBOT_BETA=1</c> are set: the one
/// short live check of host bots on beta.xmage.today, at a table of its own.
/// </summary>
public sealed class XmageLiveHostBotBetaFactAttribute : FactAttribute
{
    public const string OptIn = "XMAGE_LIVE_HOSTBOT_BETA";

    public XmageLiveHostBotBetaFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("XMAGE_LIVE_SERVER") is not { Length: > 0 }
            || Environment.GetEnvironmentVariable(OptIn) != "1")
            Skip = $"set XMAGE_LIVE_SERVER=host:port and {OptIn}=1 for the one short host-bot check on the public server";
    }
}

/// <summary>
/// The live host-bot gates: a host bot against a person, two host bots against each other to the end, a host bot
/// against XMage's own AI over several games, and one short check on the public beta. Every game's evidence -
/// the bot's trace, results, turns, stalls and loops - is written under <c>HOSTBOT_TRACE_DIR</c> when set.
/// </summary>
public sealed class XmageBridgeLiveHostBotTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeLiveHostBotTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// Red-green creatures and burn, every line with a printing: XMage 1.4.63 refuses a bare name (stage A).
    /// </summary>
    internal const string RedGreen = """
        #name Live Red Green
        4 Llanowar Elves (M19) 314
        4 Grizzly Bears (8ED) 256
        4 Goblin Piker (M10) 140
        4 Centaur Courser (M10) 172
        4 Hill Giant (8ED) 194
        2 Craw Wurm (8ED) 239
        2 Colossal Dreadmaw (M19) 172
        4 Lightning Bolt (LEA) 161
        4 Volcanic Hammer (8ED) 231
        4 Shock (6ED) 206
        12 Forest (AKH) 267
        12 Mountain (AKH) 264
        """;

    private static (string Host, int Port) Endpoint(string variable)
    {
        var endpoint = Environment.GetEnvironmentVariable(variable)!;
        if (!BridgeConfig.TryEndpoint(endpoint, out var host, out var port))
            throw new ArgumentException($"{variable} reads host:port, got '{endpoint}'");
        return (host, port);
    }

    private static (string Host, int Port) LocalEndpoint()
    {
        var (host, port) = Endpoint(XmageLiveHostBotFactAttribute.ServerVariable);
        if (host.Contains("xmage.today", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("the long host-bot gates never run against the public beta server");
        return (host, port);
    }

    private sealed class TraceFile : IDisposable
    {
        private readonly StreamWriter? _writer;
        private readonly object _gate = new();

        internal TraceFile(string name)
        {
            if (Environment.GetEnvironmentVariable("HOSTBOT_TRACE_DIR") is not { Length: > 0 } dir) return;
            Directory.CreateDirectory(dir);
            Path = System.IO.Path.Combine(dir, name);
            _writer = new StreamWriter(Path, append: false) { AutoFlush = true };
        }

        internal string? Path { get; }

        internal void Line(string line)
        {
            lock (_gate) _writer?.WriteLine(line);
        }

        public void Dispose() => _writer?.Dispose();
    }

    private static Task<BridgeHost> StartBridgeAsync(string host, int port, bool ignoreGameAi, TraceFile trace)
        => BridgeHost.StartAsync(new BridgeConfig
        {
            XmageHost = host,
            XmagePort = port,
            Port = 0,
            QuietLogs = true,
            JoinConfirmationWindow = TimeSpan.FromSeconds(12),
            RefusalNoticeWindow = TimeSpan.FromSeconds(2),
            GameStartWindow = TimeSpan.FromSeconds(30),
            KeepAliveInterval = TimeSpan.FromSeconds(30),
            IgnoreGameAi = ignoreGameAi,
            HostBotTrace = trace.Line,
        });

    private static string Name(string prefix)
    {
        var letters = new string(Guid.NewGuid().ToString("N").Select(c => (char)('a' + (c <= '9' ? c - '0' : c - 'a' + 10))).ToArray());
        return prefix + letters[..4];
    }

    // ---------------------------------------------------------------- host bot vs a person

    [XmageLiveHostBotFact]
    public async Task AHostBotPlaysAPersonToTheEndAndNobodyIsRemoved()
    {
        var (server, port) = LocalEndpoint();
        using var trace = new TraceFile("live-bot-vs-person.trace");
        await using var bridge = await StartBridgeAsync(server, port, ignoreGameAi: true, trace);
        var host = await Person.SignInAsync(bridge, Name("hosta"), "host", _output, trace);
        var guest = await Person.SignInAsync(bridge, Name("guesta"), "guest", _output, trace);
        await using var hostScope = host;
        await using var guestScope = guest;
        Assert.Equal(BotSeatModes.Any, host.Welcome.BotSeats);

        var lobby = await host.AnswerAsync(new CreateLobbyMessage
        {
            Name = $"TCG host bot {DateTime.UtcNow:HHmmss}", Format = LobbyFormat.FreeForAll,
            GameFormat = "Constructed - Freeform Unlimited", MaxPlayers = 3, AllowSpectators = true,
        }, "create");
        var id = lobby.LobbyId;
        var deck = await host.ImportAsync(RedGreen, "import-host", id);
        await host.AnswerAsync(new ChooseDeckMessage { LobbyId = id, DeckId = deck }, "host-sit");
        var withBot = await host.AnswerAsync(new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-1");
        _output.WriteLine($"host's view: {Describe(withBot)}");
        Assert.True(withBot.Seats[1].IsBot && withBot.Seats[1].Occupied);
        var botName = withBot.Seats[1].DisplayName;
        var guestDeck = await guest.ImportAsync(RedGreen, "import-guest");
        var guestView = await guest.AnswerAsync(new JoinLobbyMessage { LobbyId = id, DeckId = guestDeck }, "guest-join");
        _output.WriteLine($"guest's view: {Describe(guestView)}");

        var clock = Stopwatch.StartNew();
        await host.Client.SendAsync(new StartMatchMessage { LobbyId = id }, "start");
        var pilots = new[] { host.PlayAsync(), guest.PlayAsync() };
        await Task.WhenAny(Task.WhenAll(host.OverAsync(), guest.OverAsync()), WaitForBotsOverAsync(trace, 1),
            Task.Delay(TimeSpan.FromMinutes(24)));
        await Task.Delay(3000);
        host.Stop();
        guest.Stop();
        await Task.WhenAll(pilots);
        _output.WriteLine($"ended after {clock.Elapsed:mm\\:ss}: host '{host.Over}', guest '{guest.Over}', bot {botName}");
        host.Summary();
        guest.Summary();
        _output.WriteLine($"trace: {trace.Path}");

        Assert.True(_overLines >= 1 || host.Over is not null, "the game did not end within 24 minutes");
        Assert.Empty(host.Closed);
        Assert.Empty(guest.Closed);
        Assert.Contains(host.Names, name => name == botName);
    }

    // ---------------------------------------------------------------- two host bots

    [XmageLiveHostBotFact]
    public async Task TwoHostBotsPlayEachOtherToTheEnd()
    {
        var (server, port) = LocalEndpoint();
        using var trace = new TraceFile("live-bot-vs-bot.trace");
        await using var bridge = await StartBridgeAsync(server, port, ignoreGameAi: true, trace);
        var host = await Person.SignInAsync(bridge, Name("hostb"), "host", _output, trace) ;
        await using var hostScope = host;

        var lobby = await host.AnswerAsync(new CreateLobbyMessage
        {
            Name = $"TCG two bots {DateTime.UtcNow:HHmmss}", Format = LobbyFormat.FreeForAll,
            GameFormat = "Constructed - Freeform Unlimited", MaxPlayers = 3, AllowSpectators = true,
        }, "create");
        var id = lobby.LobbyId;
        var deck = await host.ImportAsync(RedGreen, "import-host", id);
        await host.AnswerAsync(new ChooseDeckMessage { LobbyId = id, DeckId = deck }, "host-sit");
        await host.AnswerAsync(new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-1");
        var two = await host.AnswerAsync(new SetSeatBotMessage { LobbyId = id, Seat = 2, IsBot = true }, "bot-2");
        _output.WriteLine($"host's view: {Describe(two)}");
        Assert.True(two.Seats[1].IsBot && two.Seats[2].IsBot);

        var clock = Stopwatch.StartNew();
        await host.Client.SendAsync(new StartMatchMessage { LobbyId = id }, "start");
        // The host leaves the game at once (it concedes on its first view); the two bots play on to the end.
        host.ConcedeAtOnce = true;
        var pilot = host.PlayAsync();
        await Task.WhenAny(WaitForBotsOverAsync(trace, 2), Task.Delay(TimeSpan.FromMinutes(26)));
        host.Stop();
        await pilot;
        _output.WriteLine($"ended after {clock.Elapsed:mm\\:ss}; trace: {trace.Path}");
        host.Summary();
        Assert.True(_overLines >= 2, "the two bots' game did not end within 26 minutes");
        Assert.Empty(host.Closed);
    }

    private int _overLines;

    private async Task WaitForBotsOverAsync(TraceFile trace, int bots)
    {
        while (true)
        {
            await Task.Delay(1000);
            if (trace.Path is null) continue;
            string text;
            try
            {
                using var stream = new FileStream(trace.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                text = await new StreamReader(stream).ReadToEndAsync();
            }
            catch (IOException)
            {
                continue;
            }

            _overLines = text.Split('\n').Count(line => line.Contains(": game over:", StringComparison.Ordinal));
            if (_overLines >= bots) return;
        }
    }

    // ---------------------------------------------------------------- host bot vs XMage's AI

    [XmageLiveHostBotFact]
    public async Task AHostBotPlaysXmagesAiOverSeveralGames()
    {
        var (server, port) = LocalEndpoint();
        var games = int.TryParse(Environment.GetEnvironmentVariable("HOSTBOT_AI_GAMES"), out var wanted) ? wanted : 5;
        using var trace = new TraceFile("live-bot-vs-ai.trace");
        using var summary = new TraceFile("live-bot-vs-ai.summary");
        var config = new BridgeConfig
        {
            XmageHost = server, XmagePort = port, QuietLogs = true, JoinConfirmationWindow = TimeSpan.FromSeconds(12),
            RefusalNoticeWindow = TimeSpan.FromSeconds(2), KeepAliveInterval = TimeSpan.FromSeconds(30),
        };
        Assert.True(XmageDeck.TryRead("deck", RedGreen, out var deck, out var error), error);
        var results = new List<string>();
        for (var game = 1; game <= games; game++)
        {
            var name = Name($"hbai{game}");
            var notices = new List<string>();
            using var gateway = new XmageGateway(XmageSession.ConnectGuest(server, port, name), config);
            gateway.Start();
            var state = gateway.ServerState;
            var ai = XmageTableMap.GameAiPlayerType(state.PlayerTypes);
            Assert.NotNull(ai);
            var table = gateway.CreateTable(XmageTableMap.MatchOptions($"TCG bot vs AI {game}", "Two Player Duel",
                "Constructed - Freeform Unlimited", 2, true, false, string.Empty, 1, ai));
            Assert.True(gateway.JoinTable(table.Id, deck!, string.Empty, waitForConfirmation: true, out var refusal), refusal);
            Assert.True(gateway.JoinComputer(table.Id, "XMage AI", ai!, 2, deck!, out refusal), refusal);
            using var player = new XmageBotPlayer(name, gateway, table.Id, new XmageBotOptions { Trace = trace.Line },
                line => { lock (notices) notices.Add(line); });
            var over = new TaskCompletionSource<XmageBotStats>(TaskCreationOptions.RunContinuationsAsynchronously);
            player.GameOver += stats => over.TrySetResult(stats);
            var clock = Stopwatch.StartNew();
            Assert.True(gateway.StartMatch(table.Id, out refusal), refusal);
            await Task.WhenAny(over.Task, Task.Delay(TimeSpan.FromMinutes(27)));
            var stats = player.Stats;
            var line = $"game {game}: {(over.Task.IsCompleted ? stats.Won == true ? "bot WON" : "bot lost" : "NO END in 27 min")}, "
                + $"turns {stats.MaxTurn}, {clock.Elapsed:mm\\:ss}, views {stats.Views}, answers {stats.Answers}, actions {stats.Actions}, "
                + $"fallbacks {stats.Fallbacks}, retries {stats.Retries}, refusals {stats.Refusals}, max repeat {stats.MaxRepeat}, "
                + $"conceded {stats.ConcededBecause ?? "no"}, result '{stats.Result}', notices {notices.Count}";
            results.Add(line);
            summary.Line(line);
            foreach (var notice in notices) summary.Line($"  notice: {notice}");
            _output.WriteLine(line);
            if (!over.Task.IsCompleted)
            {
                foreach (var recent in player.RecentTrace.TakeLast(30)) summary.Line($"  {recent}");
                player.Concede("the live gate's time ran out");
                await Task.Delay(2000);
            }

            gateway.TryLeaveTable(table.Id);
        }

        _output.WriteLine(string.Join(Environment.NewLine, results));
        Assert.All(results, line => Assert.DoesNotContain("NO END", line));
    }

    // ---------------------------------------------------------------- the one check on the public beta

    [XmageLiveHostBotBetaFact]
    public async Task OneShortHostBotCheckOnThePublicServer()
    {
        var (server, port) = Endpoint("XMAGE_LIVE_SERVER");
        using var trace = new TraceFile("live-beta.trace");
        await using var bridge = await StartBridgeAsync(server, port, ignoreGameAi: false, trace);
        var host = await Person.SignInAsync(bridge, Name("tcghb"), "host", _output, trace);
        var guest = await Person.SignInAsync(bridge, Name("tcgpe"), "guest", _output, trace);
        await using var hostScope = host;
        await using var guestScope = guest;
        _output.WriteLine($"welcome: BotSeats={host.Welcome.BotSeats}, server {host.Welcome.ServerVersion}");
        Assert.Equal(BotSeatModes.Any, host.Welcome.BotSeats);

        // A table of its own, with a password so nobody else sits down at it.
        var password = Name("pw");
        var lobby = await host.AnswerAsync(new CreateLobbyMessage
        {
            Name = $"TCGEngine host bot test {DateTime.UtcNow:HHmmss}", Format = LobbyFormat.FreeForAll,
            GameFormat = "Constructed - Freeform Unlimited", MaxPlayers = 3, AllowSpectators = false, Password = password,
        }, "create");
        var id = lobby.LobbyId;
        string? botName = null;
        try
        {
            var deck = await host.ImportAsync(RedGreen, "import-host", id);
            await host.AnswerAsync(new ChooseDeckMessage { LobbyId = id, DeckId = deck }, "host-sit");
            var withBot = await host.AnswerAsync(new SetSeatBotMessage { LobbyId = id, Seat = 1, IsBot = true }, "bot-1");
            botName = withBot.Seats[1].DisplayName;
            _output.WriteLine($"host's view with the bot: {Describe(withBot)}");
            var guestDeck = await guest.ImportAsync(RedGreen, "import-guest");
            var seated = await guest.AnswerAsync(new JoinLobbyMessage { LobbyId = id, DeckId = guestDeck, Password = password }, "guest-join");
            _output.WriteLine($"guest's view: {Describe(seated)}");

            await host.Client.SendAsync(new StartMatchMessage { LobbyId = id }, "start");
            var pilots = new[] { host.PlayAsync(), guest.PlayAsync() };
            // Short: until the bot has answered for a while (turn 3 or two minutes), then everybody concedes.
            var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(2);
            while (DateTime.UtcNow < deadline && host.MaxTurn < 3 && host.Over is null) await Task.Delay(500);
            host.Stop();
            guest.Stop();
            await Task.WhenAll(pilots);
            host.Summary();
            guest.Summary();
            Assert.Contains(host.Names, name => name == botName);
        }
        finally
        {
            // Concede everybody: the guest, then the host - whose socket closing makes its bot concede and leave.
            await guest.ConcedeAsync();
            await host.ConcedeAsync();
            await host.DrainAsync(TimeSpan.FromSeconds(6));
            _output.WriteLine($"after the concessions: host over '{host.Over}', guest over '{guest.Over}'");
            _output.WriteLine($"trace: {trace.Path}");
        }
    }

    // ---------------------------------------------------------------- a person at the table

    private static string Describe(LobbyView lobby) => string.Join(" | ", lobby.Seats.Select(seat =>
        $"{seat.Index}:{(seat.Occupied ? seat.DisplayName : "-")}{(seat.IsBot ? " bot" : "")}"
        + (seat.DeckName.Length > 0 ? $" ({seat.DeckName})" : "")));

    /// <summary>
    /// A person driven like stage A's autopilot: keep, first options for a forced choice, pass priority, never
    /// attack or block. It records the names, turns and closes it saw, and the match's end.
    /// </summary>
    private sealed class Person : IAsyncDisposable
    {
        private readonly ITestOutputHelper _output;
        private readonly string _label;
        private readonly TraceFile _trace;
        private readonly CancellationTokenSource _stop = new();
        private readonly TaskCompletionSource<string> _over = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private string _lastKey = string.Empty;
        private string _lastSeen = string.Empty;
        private int _sent;
        private bool _conceded;

        private Person(BridgeClient client, WelcomeMessage welcome, string label, ITestOutputHelper output, TraceFile trace)
        {
            Client = client;
            Welcome = welcome;
            _label = label;
            _output = output;
            _trace = trace;
        }

        internal BridgeClient Client { get; }
        internal WelcomeMessage Welcome { get; }
        internal HashSet<string> Names { get; } = new();
        internal List<string> Closed { get; } = new();
        internal int MaxTurn { get; private set; }
        internal int Views { get; private set; }
        internal string? Over { get; private set; }
        internal bool ConcedeAtOnce { get; set; }
        internal List<string> Errors { get; } = new();

        internal static async Task<Person> SignInAsync(BridgeHost bridge, string name, string label, ITestOutputHelper output,
            TraceFile trace)
        {
            var client = await BridgeClient.ConnectAsync(bridge.Port);
            await client.SendAsync(new HelloMessage { DisplayName = name, RequestId = "hello" });
            var welcome = await client.ReceiveAsync<WelcomeMessage>(TimeSpan.FromSeconds(30));
            return new Person(client, welcome, label, output, trace);
        }

        internal Task<string> OverAsync() => _over.Task;

        internal void Stop() => _stop.Cancel();

        internal void Summary() => _output.WriteLine($"  [{_label}] views {Views}, max turn {MaxTurn}, names {string.Join(",", Names)}, "
            + $"errors {Errors.Count}{(Errors.Count > 0 ? ": " + string.Join(" / ", Errors.Take(4)) : "")}, closes {Closed.Count}, over '{Over}'");

        private void Track(ServerMessage message)
        {
            switch (message)
            {
                case LobbyStateMessage { ClosedLobbyId: { Length: > 0 } closed } state when Over is null && !_conceded:
                    Closed.Add($"{closed} {state.CloseReason}");
                    break;
                case MatchOverMessage over:
                    Over ??= over.Detail;
                    _trace.Line($"{DateTime.UtcNow:HH:mm:ss.fff} [{_label}] match over: {over.Detail}");
                    _over.TrySetResult(over.Detail);
                    break;
                case ErrorMessage error:
                    Errors.Add($"{error.RequestId}: {error.Reason}");
                    _trace.Line($"{DateTime.UtcNow:HH:mm:ss.fff} [{_label}] error {error.RequestId}: {error.Reason}");
                    break;
            }
        }

        internal async Task<LobbyView> AnswerAsync(ClientMessage message, string requestId)
        {
            await Client.SendAsync(message, requestId);
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
            while (DateTime.UtcNow < deadline)
            {
                var next = await Client.ReceiveAnyAsync(TimeSpan.FromSeconds(60));
                Track(next);
                if (next is ErrorMessage error && error.RequestId == requestId)
                    throw new Xunit.Sdk.XunitException($"{_label} {requestId} was refused: {error.Reason}");
                if (next is LobbyStateMessage state && state.RequestId == requestId) return state.Lobby;
            }

            throw new Xunit.Sdk.XunitException($"{_label} {requestId} got no answer");
        }

        internal async Task<string> ImportAsync(string text, string requestId, string lobbyId = "", int? targetSeat = null)
        {
            await Client.SendAsync(new ImportDeckMessage { Name = "deck", Text = text, LobbyId = lobbyId, TargetSeat = targetSeat }, requestId);
            string? deckId = null;
            while (true)
            {
                var next = await Client.ReceiveAnyAsync(TimeSpan.FromSeconds(30));
                Track(next);
                if (next is ErrorMessage error && error.RequestId == requestId)
                    throw new Xunit.Sdk.XunitException($"{requestId} was refused: {error.Reason}");
                if (next is DeckImportedMessage imported && imported.RequestId == requestId) deckId = imported.DeckId;
                if (next is LobbyStateMessage state && state.RequestId == requestId && deckId is not null) return deckId;
            }
        }

        internal Task PlayAsync() => Task.Run(async () =>
        {
            while (!_stop.IsCancellationRequested)
            {
                ServerMessage next;
                try
                {
                    next = await Client.ReceiveAnyAsync(TimeSpan.FromSeconds(2));
                }
                catch (Exception)
                {
                    continue;
                }

                Track(next);
                if (next is ViewMessage { View: { } view }) await PlayAsync(view);
            }
        });

        private async Task PlayAsync(PlayerView view)
        {
            Views++;
            MaxTurn = Math.Max(MaxTurn, view.TurnNumber);
            foreach (var player in view.Players) Names.Add(player.DisplayName);
            var seen = $"t{view.TurnNumber} {view.PhaseStep} active {view.ActivePlayer.Value} prio {view.PriorityPlayer.Value} me {view.Viewer.Value} "
                + $"life [{string.Join(",", view.Players.Select(player => $"{player.DisplayName}={player.Life}{(player.HasLost ? " LOST" : "")}"))}] "
                + $"'{view.PendingDecisions.FirstOrDefault()?.Prompt}' offers {view.LegalActions.Count}";
            if (seen != _lastSeen)
            {
                _lastSeen = seen;
                _trace.Line($"{DateTime.UtcNow:HH:mm:ss.fff} [{_label}] {seen}");
            }

            if (_stop.IsCancellationRequested || Over is not null) return;
            if (ConcedeAtOnce && !_conceded && view.Players.Count > 0)
            {
                _conceded = true;
                await Client.SendAsync(new ConcedeMessage { SessionId = Client.SessionId, RequestId = "concede-now" });
                return;
            }

            // The priority window is offers with a pass among them and no decision; the bridge shows them only while
            // XMage waits, so every view that has them is an open window. A decision is answered once per id.
            if (view.PendingDecisions.FirstOrDefault() is not { } open)
            {
                if (view.LegalActions.FirstOrDefault(offer => offer.Action is PassPriorityAction) is { } pass)
                    await Client.SendAsync(new SubmitActionMessage { SessionId = Client.SessionId, RequestId = $"p{++_sent}", Action = pass.Action });
                return;
            }

            var key = open.Id.ToString();
            if (_lastKey == key) return;
            _lastKey = key;
            {
                var enabled = open.Options.Where(option => option.Enabled).ToList();
                var keep = enabled.FirstOrDefault(option => option.Label.Contains("Keep", StringComparison.OrdinalIgnoreCase));
                var chosen = keep is not null ? new[] { keep.Id }
                    : enabled.Take(open.MinSelections).Select(option => option.Id).ToArray();
                await Client.SendAsync(new SubmitDecisionMessage { SessionId = Client.SessionId, RequestId = $"d{++_sent}", DecisionId = open.Id, SelectedOptionIds = chosen });
            }
        }

        internal async Task ConcedeAsync()
        {
            _conceded = true;
            try
            {
                await Client.SendAsync(new ConcedeMessage { SessionId = Client.SessionId, RequestId = "concede" });
            }
            catch (Exception)
            {
                // The socket may be gone already.
            }
        }

        internal async Task DrainAsync(TimeSpan window)
        {
            var deadline = DateTime.UtcNow + window;
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    Track(await Client.ReceiveAnyAsync(TimeSpan.FromSeconds(1)));
                }
                catch (Exception)
                {
                    // Nothing this second.
                }
            }
        }

        public ValueTask DisposeAsync() => Client.DisposeAsync();
    }
}
