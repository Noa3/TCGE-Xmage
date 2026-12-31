// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Diagnostics;
using TCGEngine.Server;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// The live gate of coming back to an XMage match, opt-in by <c>XMAGE_LIVE_SERVER</c> like its neighbours, for a local
/// XMage server (it refuses an <c>xmage.today</c> endpoint: it cuts lines and holds seats, which is nothing to do to a
/// public server).
/// </summary>
/// <remarks>
/// Two guests on a table of their own, the match started. The host plays on from its own bridge the whole time
/// (<see cref="XmageHostBotPolicy"/> picks its moves). The other guest: its line is cut hard (its sockets closed without
/// a goodbye) and its bridge restores it; then its program is closed and a new bridge takes the seat back with the
/// hello's return ticket; then that bridge's line is cut hard with nobody restoring it, and a third bridge takes the
/// seat back from a plain hello and the return button. After each return the board is there and a move is made.
/// </remarks>
public sealed class XmageBridgeLiveReturnTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeLiveReturnTests(ITestOutputHelper output) => _output = output;

    private const string DeckText = """
        #name Bridge Live Return
        4 Lightning Bolt (LEA) 161
        56 Mountain (AKH) 264
        """;

    private readonly ConcurrentDictionary<string, XmageSession> _lines = new(StringComparer.OrdinalIgnoreCase);

    private BridgeConfig Config(string host, int port, TimeSpan? returnWindow = null) => new()
    {
        XmageHost = host,
        XmagePort = port,
        Port = 0,
        QuietLogs = true,
        JoinConfirmationWindow = TimeSpan.FromSeconds(12),
        RefusalNoticeWindow = TimeSpan.FromSeconds(2),
        GameStartWindow = TimeSpan.FromSeconds(20),
        KeepAliveInterval = TimeSpan.FromSeconds(15),
        ReturnWindow = returnWindow ?? TimeSpan.FromSeconds(150),
        XmageSessionOpened = session => _lines[session.GuestName] = session,
    };

    [XmageLiveFact]
    public async Task AGuestComesBackToALiveMatchAfterACutLineAClosedProgramAndAKilledOne()
    {
        var endpoint = Environment.GetEnvironmentVariable(XmageLiveFactAttribute.ServerVariable)!;
        if (!BridgeConfig.TryEndpoint(endpoint, out var host, out var port))
            throw new ArgumentException($"{XmageLiveFactAttribute.ServerVariable} reads host:port, got '{endpoint}'", nameof(endpoint));
        Assert.DoesNotContain("xmage.today", host, StringComparison.OrdinalIgnoreCase);

        var nameA = GuestName("tcgreta");
        var nameB = GuestName("tcgretb");
        await using var bridgeA = await BridgeHost.StartAsync(Config(host, port));
        var bridgeB = await BridgeHost.StartAsync(Config(host, port));
        await using var clientA = await SignInAsync(bridgeA, nameA);
        var clientB = await SignInAsync(bridgeB, nameB);
        using var stop = new CancellationTokenSource();
        Task? hostPlays = null;
        var timer = Stopwatch.StartNew();
        string? lobbyId = null;
        try
        {
            _output.WriteLine($"live return gate: {host}:{port}, guests '{nameA}' (host) and '{nameB}'");
            await clientA.SendAsync(new CreateLobbyMessage
            {
                Name = $"TCGBridge return {DateTime.UtcNow:HHmmss}", Format = LobbyFormat.Duel,
                GameFormat = "Constructed - Freeform Unlimited", MaxPlayers = 2,
            }, "create-1");
            lobbyId = (await clientA.ReceiveAsync<LobbyStateMessage>(state => state.RequestId == "create-1", TimeSpan.FromSeconds(30))).Lobby.LobbyId;
            await SitAsync(clientA, lobbyId, join: false);
            await SitAsync(clientB, lobbyId, join: true);
            await clientA.SendAsync(new StartMatchMessage { LobbyId = lobbyId }, "start-1");
            hostPlays = Task.Run(() => PlayOnAsync(clientA, stop.Token));
            await UntilAsync(clientB, "the guest's board", TimeSpan.FromSeconds(40), message => message is ViewMessage { View: not null });
            _output.WriteLine($"  started at {timer.ElapsedMilliseconds} ms");
            await MoveAsync(clientB, lobbyId, "before any cut");

            // 1. The line is cut hard: the sockets go, no goodbye. The bridge restores it with the old session id.
            var firstLine = _lines[nameB];
            var cutAt = timer.ElapsedMilliseconds;
            firstLine.Abandon();
            await UntilAsync(clientB, "the line restored", TimeSpan.FromSeconds(60),
                message => message is ErrorMessage error && error.Reason.StartsWith("The line to the XMage server broke", StringComparison.Ordinal),
                message => message is ErrorMessage { Reason: "The line to the XMage server is back." });
            Assert.NotSame(firstLine, _lines[nameB]);
            _output.WriteLine($"  cut 1: back after {timer.ElapsedMilliseconds - cutAt} ms, new line {_lines[nameB].SessionId != firstLine.SessionId}");
            await MoveAsync(clientB, lobbyId, "after the restored line");

            // 2. The program is closed: its bridge goes, the seat stays. A new bridge takes it back with the ticket.
            var token = await TokenAsync(clientB, lobbyId);
            await clientB.DisposeAsync();
            await bridgeB.DisposeAsync();
            var closedAt = timer.ElapsedMilliseconds;
            bridgeB = await BridgeHost.StartAsync(Config(host, port, TimeSpan.Zero));
            clientB = await BridgeClient.ConnectAsync(bridgeB.Port);
            await clientB.SendAsync(new HelloMessage { DisplayName = nameB, RequestId = "hello-back", ReturnLobbyId = lobbyId, RejoinToken = token });
            var welcome = await clientB.ReceiveAsync<WelcomeMessage>(TimeSpan.FromSeconds(30));
            Assert.Equal(nameB, welcome.DisplayName);
            await RejoinAsync(clientB, lobbyId, token);
            _output.WriteLine($"  program closed: seat back after {timer.ElapsedMilliseconds - closedAt} ms");
            await MoveAsync(clientB, lobbyId, "after the program was closed");

            // 3. Killed: the line goes hard and nobody restores it. A third bridge takes the seat back from a plain hello.
            token = await TokenAsync(clientB, lobbyId);
            _lines[nameB].Abandon();
            await UntilAsync(clientB, "the end of the killed bridge", TimeSpan.FromSeconds(30),
                message => message is LobbyStateMessage { CloseReason: LobbyStateMessage.ServerFaultCloseReason });
            await clientB.DisposeAsync();
            await bridgeB.DisposeAsync();
            var killedAt = timer.ElapsedMilliseconds;
            bridgeB = await BridgeHost.StartAsync(Config(host, port));
            clientB = await SignInAsync(bridgeB, nameB);
            await RejoinAsync(clientB, lobbyId, token);
            _output.WriteLine($"  program killed: seat back after {timer.ElapsedMilliseconds - killedAt} ms");
            await MoveAsync(clientB, lobbyId, "after the program was killed");
        }
        finally
        {
            stop.Cancel();
            if (lobbyId is not null)
            {
                try
                {
                    await clientA.SendAsync(new ConcedeMessage { SessionId = clientA.SessionId, RequestId = "concede", Reason = "done" });
                    await Task.Delay(1500);
                }
                catch (Exception error)
                {
                    _output.WriteLine($"  concede failed: {error.Message}");
                }
            }

            await clientB.DisposeAsync();
            await bridgeB.DisposeAsync();
            await clientA.DisposeAsync();
            if (hostPlays is not null) await Task.WhenAny(hostPlays, Task.Delay(TimeSpan.FromSeconds(10)));
            _output.WriteLine($"  total {timer.ElapsedMilliseconds} ms");
        }
    }

    private static string GuestName(string prefix)
        => prefix + new string(Guid.NewGuid().ToString("N").Select(c => (char)('a' + (c <= '9' ? c - '0' : c - 'a' + 10))).Take(5).ToArray());

    private static async Task<BridgeClient> SignInAsync(BridgeHost bridge, string name)
    {
        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await client.SendAsync(new HelloMessage { DisplayName = name, RequestId = "hello-1" });
        await client.ReceiveAsync<WelcomeMessage>(TimeSpan.FromSeconds(30));
        return client;
    }

    private static async Task SitAsync(BridgeClient client, string lobbyId, bool join)
    {
        await client.SendAsync(new ImportDeckMessage { Name = "Bridge Live Return", Text = DeckText }, "import");
        var deck = (await client.ReceiveAsync<DeckImportedMessage>(message => message.RequestId == "import", TimeSpan.FromSeconds(20))).DeckId;
        if (join) await client.SendAsync(new JoinLobbyMessage { LobbyId = lobbyId, DeckId = deck }, "sit");
        else await client.SendAsync(new ChooseDeckMessage { LobbyId = lobbyId, DeckId = deck }, "sit");
        await client.ReceiveAsync<LobbyStateMessage>(state => state.Lobby.LobbyId == lobbyId
            && state.Lobby.Seats.Any(seat => seat.SessionId == client.SessionId && seat.Occupied), TimeSpan.FromSeconds(30));
    }

    private static async Task<string> TokenAsync(BridgeClient client, string lobbyId)
    {
        await client.SendAsync(new RejoinTokenMessage { SessionId = client.SessionId, RequestId = "token", LobbyId = lobbyId });
        return (await client.ReceiveAsync<RejoinTokenIssuedMessage>(message => message.RequestId == "token", TimeSpan.FromSeconds(20))).RejoinToken;
    }

    private static async Task RejoinAsync(BridgeClient client, string lobbyId, string token)
    {
        await client.SendAsync(new RejoinLobbyMessage { SessionId = client.SessionId, RequestId = "rejoin", LobbyId = lobbyId, RejoinToken = token });
        await UntilAsync(client, "the seat and the board", TimeSpan.FromSeconds(40),
            // A refusal of the rejoin comes before its answer; any first message that is not one settles this check.
            message => message is ErrorMessage { RequestId: "rejoin" } error ? throw new Xunit.Sdk.XunitException($"rejoin refused: {error.Reason}") : true,
            message => message is LobbyStateMessage { RequestId: "rejoin", Lobby.Started: true } state
                && state.Lobby.Seats.Any(seat => seat.SessionId == client.SessionId),
            message => message is ViewMessage { View: not null });
    }

    /// <summary>Waits for something to do, does what the host-bot policy would, and waits for XMage to move on.</summary>
    private async Task MoveAsync(BridgeClient client, string lobbyId, string when)
    {
        var memory = new XmageHostBotMemory();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(90);
        var views = new List<string>();
        // What a client does after it came back: it asks for the view, which carries the open question.
        await client.SendAsync(new RequestViewMessage { SessionId = client.SessionId, LobbyId = lobbyId }, "view-" + when.Length);
        while (DateTime.UtcNow < deadline)
        {
            if (await ReceiveAsync(client, deadline) is not { } message) break;
            if (message is not ViewMessage { View: { } view } || view.Outcome is not null) continue;
            var move = XmageHostBotPolicy.Decide(view, memory);
            views.Add($"turn {view.TurnNumber}, {view.PendingDecisions.Count} decisions, {move.GetType().Name} ({move.Why})");
            var request = "move-" + Guid.NewGuid().ToString("N")[..6];
            switch (move)
            {
                case XmageBotMove.Answer answer:
                    await client.SendAsync(new SubmitDecisionMessage
                    {
                        SessionId = client.SessionId, RequestId = request, DecisionId = answer.Decision, SelectedOptionIds = answer.Options,
                    });
                    break;
                case XmageBotMove.Act act:
                    await client.SendAsync(new SubmitActionMessage { SessionId = client.SessionId, RequestId = request, Action = act.Action });
                    break;
                default:
                    continue;
            }

            // Taken: no refusal of this request, and XMage's next view.
            var until = DateTime.UtcNow + TimeSpan.FromSeconds(20);
            while (DateTime.UtcNow < until)
            {
                if (await ReceiveAsync(client, until) is not { } next) break;
                if (next is ErrorMessage refused && refused.RequestId == request)
                    throw new Xunit.Sdk.XunitException($"the move {when} was refused: {refused.Reason}");
                if (next is ViewMessage { View: not null })
                {
                    _output.WriteLine($"  move {when}: {move.GetType().Name} ({move.Why}) on turn {view.TurnNumber}, taken");
                    return;
                }
            }

            throw new Xunit.Sdk.XunitException($"the move {when} got no answer from XMage");
        }

        throw new Xunit.Sdk.XunitException($"XMage asked nothing to move on {when}; views: {string.Join(" | ", views.TakeLast(12))}");
    }

    /// <summary>The host plays on: every view that asks something gets the policy's answer.</summary>
    private static async Task PlayOnAsync(BridgeClient client, CancellationToken stop)
    {
        var memory = new XmageHostBotMemory();
        var n = 0;
        while (!stop.IsCancellationRequested)
        {
            ServerMessage message;
            try
            {
                // A timed-out read aborts the WebSocket, so this reads without a short timeout and ends with the socket.
                message = await client.ReceiveAnyAsync(TimeSpan.FromMinutes(20));
            }
            catch (Exception)
            {
                return;
            }

            if (stop.IsCancellationRequested) return;
            if (message is not ViewMessage { View: { } view } || view.Outcome is not null) continue;
            var request = $"host-{n++}";
            switch (XmageHostBotPolicy.Decide(view, memory))
            {
                case XmageBotMove.Answer answer:
                    await client.SendAsync(new SubmitDecisionMessage
                    {
                        SessionId = client.SessionId, RequestId = request, DecisionId = answer.Decision, SelectedOptionIds = answer.Options,
                    });
                    break;
                case XmageBotMove.Act act:
                    await client.SendAsync(new SubmitActionMessage { SessionId = client.SessionId, RequestId = request, Action = act.Action });
                    break;
            }
        }
    }

    /// <summary>One message before <paramref name="deadline"/>, or null. A timed-out read aborts the socket, so it is the last.</summary>
    private static async Task<ServerMessage?> ReceiveAsync(BridgeClient client, DateTime deadline)
    {
        try
        {
            return await client.ReceiveAnyAsync(deadline - DateTime.UtcNow);
        }
        catch (Xunit.Sdk.XunitException)
        {
            return null;
        }
    }

    private static async Task UntilAsync(BridgeClient client, string what, TimeSpan window, params Func<ServerMessage, bool>[] wanted)
    {
        var open = wanted.ToList();
        var seen = new List<string>();
        var deadline = DateTime.UtcNow + window;
        while (open.Count > 0 && DateTime.UtcNow < deadline)
        {
            if (await ReceiveAsync(client, deadline) is not { } message) break;
            seen.Add(message switch
            {
                ErrorMessage error => $"Error({error.Reason})",
                LobbyStateMessage state => $"Lobby[{state.RequestId}](started={state.Lobby.Started}, seats="
                    + string.Join("/", state.Lobby.Seats.Select(seat => $"{seat.DisplayName}:{seat.SessionId}")) + $", me={client.SessionId})",
                _ => message.GetType().Name,
            });
            open.RemoveAll(condition => condition(message));
        }

        if (open.Count > 0)
            throw new Xunit.Sdk.XunitException($"waiting for {what}: {open.Count} never came; seen: {string.Join(" | ", seen.TakeLast(30))}");
    }
}
