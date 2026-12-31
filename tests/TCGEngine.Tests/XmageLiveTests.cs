// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// Runs only when an operator asks for it.
/// </summary>
/// <remarks>
/// A normal run skips it — reported as skipped, not as passed, so that a green suite cannot quietly
/// contain "the live gate never ran". xunit v2 has no built-in conditional skip and
/// <c>Xunit.SkippableFact</c> is a package this project does not carry, so the skip is done the way the
/// framework allows: an attribute that sets <c>Skip</c> while reading the environment. The repo's other
/// live test returns early instead (<c>CardImageLiveTests</c>), which reports a pass; for a protocol gate
/// the difference matters, because the whole value of the run is the evidence that it happened.
/// </remarks>
public sealed class XmageLiveFactAttribute : FactAttribute
{
    public const string ServerVariable = "XMAGE_LIVE_SERVER";
    public const string GuestVariable = "XMAGE_LIVE_GUEST";
    public const string DefaultGuest = "TCGBridgeTest";

    public XmageLiveFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(ServerVariable) is not { Length: > 0 })
        {
            Skip = $"set {ServerVariable}=host:port to run the live XMage gate "
                + $"(optional {GuestVariable}=<name>, default {DefaultGuest}); it logs in as a guest on a public server";
        }
    }
}

/// <summary>
/// One guest visit against a real XMage server, from this machine.
///
/// WHAT THIS PROVES AND WHAT FIXTURES CANNOT. The replay tests pin the encoding against bytes a live
/// server produced a week ago; they cannot say that the server still accepts them, that the handshake
/// still has this order, or that a callback connection is still what carries a push. Those are properties
/// of a running service, and the only way to hold them is to ask it.
///
/// WHAT IT WRITES. One guest login and five read-only calls — <c>connectUser</c>,
/// <c>getServerState</c>, <c>connectSetUserData</c>, <c>serverGetMainRoomId</c>, <c>roomGetAllTables</c>,
/// <c>roomGetUsers</c>, <c>ping</c> — then <c>removeListener</c> and <c>$DISCONNECT$</c>. Nothing that
/// touches another player: no table is joined, no match is started, no account is created, no chat is
/// sent. That is the shape the recorded visit had too (<c>tests/fixtures/xmage/README.md</c>), and it is
/// why this gate is safe to run against a public server at all.
/// </summary>
public sealed class XmageLiveTests
{
    private readonly ITestOutputHelper _output;

    public XmageLiveTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// A guest connects to a public XMage server, reads the lobby, and leaves cleanly.
    /// </summary>
    [XmageLiveFact]
    public void AGuestReadsThePublicLobbyAndLeavesCleanly()
    {
        var endpoint = Environment.GetEnvironmentVariable(XmageLiveFactAttribute.ServerVariable)!;
        var guest = Environment.GetEnvironmentVariable(XmageLiveFactAttribute.GuestVariable) is { Length: > 0 } named
            ? named
            : XmageLiveFactAttribute.DefaultGuest;
        var (host, port) = Endpoint(endpoint);

        _output.WriteLine($"XMage live gate: {host}:{port} as guest '{guest}'");
        var started = DateTime.UtcNow;

        using var session = XmageSession.ConnectGuest(host, port, guest);
        var connection = session.Connection;
        _output.WriteLine($"  connected in {(DateTime.UtcNow - started).TotalMilliseconds:F0} ms");
        _output.WriteLine($"  server session {session.SessionId}, invoker {connection.InvokerId}, rpc {connection.RpcId}");
        _output.WriteLine($"  secondary port {connection.SecondaryEndpoint.Port} (dialed port {connection.InvokerEndpoint.Port})");
        _output.WriteLine($"  lease {connection.LeasePeriodMillis} ms");

        // The callback address the server was told about, printed on purpose: it is the local end of the
        // control socket and is almost never a public address. The gate works anyway, which is the
        // evidence behind BisocketConnection's remark that XMage never dials back.
        _output.WriteLine($"  advertised callback address {session.CallbackAddress} (this client's control socket, never dialed)");

        Assert.Equal(session.Version.ToString(), session.ServerState.ProtocolVersion);
        _output.WriteLine($"  protocol {session.ServerState.ProtocolVersion}, build {session.ServerState.BuildTime}");
        _output.WriteLine($"  content v{session.ServerState.CardsContentVersion}, "
            + $"{session.ServerState.DeckTypes.Count} deck types, {session.ServerState.GameModes.Count} game modes, "
            + $"{session.ServerState.TournamentModes.Count} tournament modes");

        Assert.NotEmpty(session.ServerState.DeckTypes);
        Assert.NotEmpty(session.ServerState.GameModes);

        var tables = session.ListTables();
        Assert.NotEmpty(tables);
        _output.WriteLine($"  main room {session.MainRoomId}");
        _output.WriteLine($"  tables: {tables.Count}");
        foreach (var table in tables.Take(5))
        {
            _output.WriteLine($"    {table.SeatsInfo} {table.State,-8} {table.Name} | {table.GameType} | {table.DeckType}");
        }

        Assert.All(tables, table => Assert.NotEqual(Guid.Empty, table.Id));
        Assert.Contains(tables, table => table.Seats.Any());

        var users = session.ListUsers();
        _output.WriteLine($"  players in the room: {users.Count}");
        foreach (var user in users.Take(3)) _output.WriteLine($"    {user.Name} ({user.Activity})");

        // The application-level keep-alive: the server still knows this session.
        Assert.True(session.Ping(), "the server answered ping with false, so it had already forgotten the session");

        // The callback channel. What is asserted is the registration, not the traffic: the server asking
        // for a callback socket (a 04 on the control channel, answered by dialing the secondary port) is
        // the mechanism every game push depends on, and it is what the advertised private address must not
        // break. Whether anything arrives during a few seconds of an idle lobby visit depends on what
        // other players are doing, so the run reports that rather than requiring it.
        var pushed = session.TryDequeueChatMessage(TimeSpan.FromSeconds(5), out var chat);
        _output.WriteLine($"  callback sockets the server asked for and we opened: {connection.CallbackSocketsOpened}");
        if (pushed)
        {
            _output.WriteLine($"  callback push received: [{chat.Kind}] \"{chat.Message}\"");
            Assert.False(string.IsNullOrWhiteSpace(chat.Message));
        }
        else
        {
            _output.WriteLine("  callback push received: none within 5 s of waiting (nothing happened in the room to push)");
        }

        session.Disconnect();
        Assert.True(session.IsClosed, "the session still claimed to be live after Disconnect");

        // Nothing in the background threads may have gone wrong on the way out: the control reader, the
        // callback reader and the lease pinger all run while the calls above are made.
        Assert.Null(connection.Fault);
        _output.WriteLine($"  disconnected cleanly after {(DateTime.UtcNow - started).TotalSeconds:F1} s");
    }

    /// <summary>
    /// Splits the <c>host:port</c> of <c>XMAGE_LIVE_SERVER</c>, refusing anything that would silently dial
    /// the wrong place.
    /// </summary>
    private static (string Host, int Port) Endpoint(string value)
    {
        var colon = value.LastIndexOf(':');
        if (colon <= 0 || colon == value.Length - 1 || !int.TryParse(value[(colon + 1)..], out var port))
        {
            throw new ArgumentException(
                $"{XmageLiveFactAttribute.ServerVariable} reads host:port, got '{value}'", nameof(value));
        }

        return (value[..colon], port);
    }
}
