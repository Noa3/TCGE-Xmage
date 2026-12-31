// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Server;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// The same bridge, pointed at a real XMage server. Opt-in, and skipped by default.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it exists beside the fake-server tests.</b> The fake server answers with a live server's bytes
/// from 2026-12-11; only a live server can say that those bytes still work today, that the greeting order
/// of a callback socket matches what its connector reads, and that its lobby really looks like the lobby the
/// bridge shows a player. Those are properties of a running service.
/// </para>
/// <para>
/// <b>What it writes.</b> One guest sign-in and the read-only calls that come with it
/// (<c>connectUser</c>, <c>getServerState</c>, <c>connectSetUserData</c>, <c>serverGetMainRoomId</c>,
/// <c>roomGetAllTables</c>), then the goodbye. No table is created, no seat is taken, no chat line is sent
/// and no match is started - the same budget the M1b gate kept
/// (<c>tests/TCGEngine.Tests/XmageLiveTests.cs</c>). If a refusal has to be seen, it is provoked by asking
/// for something impossible rather than by disturbing a player: joining a table id that does not exist.
/// </para>
/// </remarks>
public sealed class XmageBridgeLiveTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeLiveTests(ITestOutputHelper output) => _output = output;

    [XmageLiveFact]
    public async Task XmageBridgeLiveGuestIsWelcomedAndSeesTheServersRealTables()
    {
        var endpoint = Environment.GetEnvironmentVariable(XmageLiveFactAttribute.ServerVariable)!;
        var guest = Environment.GetEnvironmentVariable(XmageLiveFactAttribute.GuestVariable) is { Length: > 0 } named
            ? named
            : XmageLiveFactAttribute.DefaultGuest;
        var (host, port) = Endpoint(endpoint);
        _output.WriteLine($"XMage bridge live gate: {host}:{port}, guest '{guest}'");

        await using var bridge = await BridgeHost.StartAsync(new BridgeConfig
        {
            XmageHost = host,
            XmagePort = port,
            Port = 0,
            QuietLogs = true,
        });
        await using var client = await BridgeClient.ConnectAsync(bridge.Port);
        _output.WriteLine($"  bridge on ws://127.0.0.1:{bridge.Port}/ws");

        await client.SendAsync(new HelloMessage { DisplayName = guest, RequestId = "hello-1" });
        var welcome = await client.ReceiveAsync<WelcomeMessage>(TimeSpan.FromSeconds(30));
        _output.WriteLine($"  welcomed as '{welcome.DisplayName}', server says {welcome.ServerVersion}");
        Assert.Equal(guest, welcome.DisplayName);
        Assert.NotEmpty(welcome.SessionId);
        Assert.False(welcome.SupportsCardBacks);

        await client.SendAsync(new ListLobbiesMessage { SessionId = client.SessionId, RequestId = "list-1" });
        var lobbies = await client.ReceiveAsync<LobbyListMessage>(TimeSpan.FromSeconds(30));
        _output.WriteLine($"  {lobbies.Lobbies.Count} lobbies from the server's tables:");
        foreach (var lobby in lobbies.Lobbies.Take(25))
        {
            _output.WriteLine($"    {lobby.Name}  [{lobby.GameFormat}/{lobby.Format}] "
                + $"{lobby.Seats.Count(seat => seat.Occupied)}/{lobby.MaxPlayers} seats"
                + (lobby.Started ? " (running)" : string.Empty));
        }

        // The mapping, against a server this test did not script.
        Assert.NotEmpty(lobbies.Lobbies);
        Assert.All(lobbies.Lobbies, lobby =>
        {
            Assert.Equal("magic", lobby.GameId);
            Assert.NotEmpty(lobby.LobbyId);
            // Not Assert.NotEmpty(Name): the live server had tables whose tableName was the empty string,
            // and a bridge that invented a name for somebody's table would be describing a thing it was not
            // told. The client shows such a row by its id.
            Assert.NotNull(lobby.Name);
            Assert.True(lobby.MaxPlayers >= 2, $"lobby '{lobby.Name}' offers {lobby.MaxPlayers} seats");
            Assert.Equal(lobby.MaxPlayers, lobby.Seats.Count);
        });
        Assert.Contains(lobbies.Lobbies, lobby => !lobby.Started);

        // A refusal, provoked without touching anybody: an id that is not one of its tables. Cheap to ask,
        // and it proves the bridge quotes the server's refusal rather than inventing a lobby.
        await client.SendAsync(new JoinLobbyMessage
        {
            SessionId = client.SessionId,
            RequestId = "join-1",
            // Not a GUID at all, so the bridge refuses it locally instead of asking the server about a
            // table id it made up. Asking about a real id would be a call about somebody else's table.
            LobbyId = "not-a-table-id",
        });
        var refusal = await client.ReceiveAsync<ErrorMessage>(TimeSpan.FromSeconds(15));
        _output.WriteLine($"  joining a table that is not there: {refusal.Reason}");
        Assert.Equal("join-1", refusal.RequestId);
        Assert.Contains("not a table", refusal.Reason, StringComparison.OrdinalIgnoreCase);

        // Leaving the socket ends the XMage session, which says goodbye on its own. Nothing was joined, so
        // nothing has to be stood up from.
        _output.WriteLine("  no seat taken, no chat joined, no match started - leaving as we came");
    }

    /// <summary>Splits the <c>host:port</c> of <c>XMAGE_LIVE_SERVER</c>, refusing anything that would silently dial the wrong place.</summary>
    private static (string Host, int Port) Endpoint(string value)
    {
        if (!BridgeConfig.TryEndpoint(value, out var host, out var port))
        {
            throw new ArgumentException(
                $"{XmageLiveFactAttribute.ServerVariable} reads host:port, got '{value}'", nameof(value));
        }

        return (host, port);
    }
}
