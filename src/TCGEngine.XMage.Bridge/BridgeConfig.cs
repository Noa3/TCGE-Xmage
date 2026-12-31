// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Net;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// What the bridge was told to do: which XMage server it serves, where it listens, and which guest it
/// signs in as.
/// </summary>
/// <remarks>
/// Parsed by hand, like <c>src/TCGEngine.Server/Program.cs</c> parses its own options, so the bridge
/// brings in no configuration package for four values. The defaults are the two facts the plan records
/// as verified: <c>beta.xmage.today:17171</c> is the public server that answers from this machine
/// (<c>execplan/xmage-bridge.md</c>, "Probe the protocol from this machine"), and port 5371 is free of
/// the own server's 8787 so both can run at once and a player can pick between them.
/// </remarks>
public sealed partial record BridgeConfig
{
    /// <summary>The XMage server's host, as <c>host</c> in <c>--xmage host:port</c>.</summary>
    public string XmageHost { get; init; } = "beta.xmage.today";

    /// <summary>The XMage invoker port. The control-channel port is never derived from it - the server names it in its reply (<c>BisocketConnection.SecondaryPort</c>).</summary>
    public int XmagePort { get; init; } = 17171;

    /// <summary>Where the bridge listens for client WebSockets. Loopback, like the own server: this is not a public service.</summary>
    public IPAddress Host { get; init; } = IPAddress.Loopback;

    /// <summary>The HTTP/WebSocket port of the bridge.</summary>
    public int Port { get; init; } = DefaultPort;

    /// <summary>The own server's port, so the bridge can sit beside it instead of on top of it.</summary>
    public const int DefaultPort = 5371;

    /// <summary>
    /// A fixed XMage guest name for every client, or null to sign each client in under its own display
    /// name. See <see cref="Guest"/>.
    /// </summary>
    public string? Guest { get; init; }

    /// <summary>
    /// How long a seated player waits for XMage's <c>JOINED_TABLE</c> push before the bridge calls the
    /// seat unconfirmed. The reference client waits the same way after <c>roomJoinTable</c> answers true
    /// (<c>scratch/xmage-bridge/xmage-rust/src/client.rs:1129-1181</c>); eight seconds is that window
    /// plus room for a transatlantic round trip.
    /// </summary>
    public TimeSpan JoinConfirmationWindow { get; init; } = TimeSpan.FromSeconds(8);

    /// <summary>
    /// How long a refused XMage call waits for the notice the server usually sends alongside the refusal.
    /// <c>XmageSession</c> uses 700 ms for the same purpose (<c>xmage-rust/src/client.rs:20,1367-1383</c>).
    /// </summary>
    public TimeSpan RefusalNoticeWindow { get; init; } = TimeSpan.FromMilliseconds(700);

    /// <summary>
    /// How long the bridge waits after <c>matchStart</c> for the <c>START_GAME</c> push that names the game.
    /// Longer than the refusal window on purpose: the server is starting a game - shuffling two decks, dealing
    /// a hand - before that push, and a match that did start while the bridge gave up would leave a player at
    /// a table the bridge claims nothing happened at.
    /// </summary>
    public TimeSpan GameStartWindow { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How often the bridge asks XMage whether the game-side session is still alive. The reference pings every four seconds (<c>xmage-rust/src/client.rs:1225-1229</c>); the bridge is a lobby bridge in this stage, so it checks less often and only while a client is connected.</summary>
    public TimeSpan KeepAliveInterval { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Turn the console logging off. Set by the tests, which report their own failures and would otherwise
    /// read Kestrel's frame log instead of the assertion; never set from the command line, where an
    /// operator wants to see what the bridge did.
    /// </summary>
    public bool QuietLogs { get; init; }

    /// <summary>
    /// The skill a computer player is seated with, 1-10: the <c>skill</c> argument of XMage's
    /// <c>roomJoinTable</c> for a bot seat. Two is XMage's own default - the spinner of its
    /// new-player panel starts there - and the bridge does not pick a different opponent for the player.
    /// </summary>
    public int AiSkill { get; init; } = DefaultAiSkill;

    /// <summary>XMage's own default computer skill (<c>NewPlayerPanel</c>'s spinner).</summary>
    public const int DefaultAiSkill = 2;

    /// <summary>
    /// How long the start waits for XMage to show a seated computer in the table row. A computer join gets
    /// no <c>JOINED_TABLE</c> push (only a human is told), so reading the table back is the confirmation.
    /// </summary>
    public TimeSpan BotSeatConfirmationWindow { get; init; } = TimeSpan.FromSeconds(8);

    /// <summary>
    /// How long a player may look at the result between two games of a match before their deck goes back in
    /// unchanged. XMage waits three minutes for every seat (<c>Match.SIDEBOARD_TIME</c>); there is no sideboard
    /// editor here to fill them with.
    /// </summary>
    public TimeSpan NextGamePause { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>How often a guest's bridge looks for the host's next table while the result is on the screen.</summary>
    public TimeSpan NextTablePoll { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>How long it goes on looking.</summary>
    public TimeSpan NextTableWindow { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// TEST ONLY: read the server as one without a game AI even when it offers one, so the host-bot path
    /// (<c>BotSeats = "any"</c>) can be exercised against a local XMage server, which ships XMage's AI. Never set
    /// in normal operation: a server with a game AI seats XMage's own computers (<c>"reserved"</c>).
    /// </summary>
    public bool IgnoreGameAi { get; init; }

    /// <summary>
    /// Every line the host bots trace (their answers and why), for a test or a live run that keeps evidence. Not a
    /// command-line option; null keeps only each bot's last lines in memory.
    /// </summary>
    public Action<string>? HostBotTrace { get; init; }

    /// <summary>The command-line switch for <see cref="IgnoreGameAi"/>.</summary>
    public const string IgnoreGameAiSwitch = "--test-ignore-game-ai";

    /// <summary>
    /// The name to sign into XMage as for a client that said hello as <paramref name="displayName"/>.
    /// </summary>
    /// <remarks>
    /// <b>A fixed <c>--guest</c> wins.</b> A bridge operator who says <c>--guest TCGEngineBot</c> means
    /// that name, and every seat this process opens appears under it. That is also the only shape that
    /// lets two clients share one bridge process without one of them being refused for a duplicate name.
    /// <para>
    /// <b>Otherwise the player's own name, folded into what XMage allows.</b> XMage accepts 1-40 ASCII
    /// letters, digits and underscores (<c>XmageSession.ValidateGuest</c>). The client's display name has
    /// no such rule, so a name like <c>Jöran</c> would be refused by the server with a message that does
    /// not say why. Folding replaces what XMage cannot store with an underscore rather than silently
    /// sending something else: the name the bridge reports back in <c>WelcomeMessage.DisplayName</c> is
    /// the name the table will show, which is the same reason the own server answers with the account's
    /// own spelling and not the typed one.
    /// </para>
    /// </remarks>
    public string GuestFor(string displayName)
        => Guest ?? XmageTableMap.FoldToXmageName(displayName);

    /// <summary>The XMage endpoint in the words an operator gave it, for the console line and for errors.</summary>
    public string XmageEndpoint => $"{XmageHost}:{XmagePort}";

    /// <summary>
    /// Reads <c>--xmage host:port --port N --listen ADDR --guest NAME</c>.
    /// </summary>
    /// <remarks>
    /// Strict on purpose: a bridge that quietly ignores a misspelled option serves the server the
    /// operator did not ask for, and the only symptom is a lobby full of tables nobody meant to open.
    /// </remarks>
    public static bool TryParse(string[] args, out BridgeConfig? config, out string? error)
    {
        config = null;
        error = null;
        string? host = null;
        string? listen = null;
        string? port = null;
        string? guest = null;
        string? aiSkill = null;
        var ignoreGameAi = false;

        for (var index = 0; index < args.Length; index++)
        {
            var option = args[index];
            if (option == IgnoreGameAiSwitch)
            {
                ignoreGameAi = true;
                continue;
            }

            var value = index + 1 < args.Length ? args[index + 1] : null;
            if (value is null or { Length: 0 })
            {
                // A trailing option is a typo, not a request for the default: a bridge that started on the
                // default server because "--xmage" lost its argument serves tables nobody asked for.
                error = $"{option} needs a value. Run with --help.";
                return false;
            }

            switch (option)
            {
                case "--xmage":
                    host = value;
                    index++;
                    break;
                case "--port":
                    port = value;
                    index++;
                    break;
                case "--listen":
                    listen = value;
                    index++;
                    break;
                case "--guest":
                    guest = value;
                    index++;
                    break;
                case "--ai-skill":
                    aiSkill = value;
                    index++;
                    break;
                default:
                    error = $"Unknown option '{option}'. Run with --help.";
                    return false;
            }
        }

        int xmagePort;
        if (host is null)
        {
            (host, xmagePort) = (Default.XmageHost, Default.XmagePort);
        }
        else if (!TryEndpoint(host, out var namedHost, out xmagePort))
        {
            error = $"--xmage reads host:port, got '{host}'.";
            return false;
        }
        else
        {
            // The host without its port, which is what gets dialed and what gets printed. Handing on the
            // raw "beta.xmage.today:17171" here is how an operator reads "beta.xmage.today:17171:17171" in
            // the banner and in every refusal.
            host = namedHost;
        }

        var skill = DefaultAiSkill;
        if (aiSkill is not null
            && (!int.TryParse(aiSkill, NumberStyles.Integer, CultureInfo.InvariantCulture, out skill)
                || skill is < 1 or > 10))
        {
            error = $"--ai-skill reads a number from 1 to 10 (XMage's own range), got '{aiSkill}'.";
            return false;
        }

        if (port is null)
        {
            config = Build(host, xmagePort, listen, guest) with { AiSkill = skill, IgnoreGameAi = ignoreGameAi };
            return true;
        }

        if (!int.TryParse(port, NumberStyles.Integer, CultureInfo.InvariantCulture, out var listed)
            || listed is < 0 or > ushort.MaxValue)
        {
            error = $"--port reads a TCP port number, got '{port}'.";
            return false;
        }

        config = Build(host, xmagePort, listen, guest) with { Port = listed, AiSkill = skill, IgnoreGameAi = ignoreGameAi };
        return true;
    }

    private static readonly BridgeConfig Default = new();

    private static BridgeConfig Build(string host, int xmagePort, string? listen, string? guest) => new()
    {
        XmageHost = host,
        XmagePort = xmagePort,
        Guest = guest,
        Host = listen is null ? IPAddress.Loopback : IPAddress.Parse(listen),
    };

    /// <summary>Splits <c>host:port</c>, refusing a bare host so the bridge never silently dials a default port the operator did not name.</summary>
    public static bool TryEndpoint(string value, out string host, out int port)
    {
        host = value;
        port = 0;
        var colon = value.LastIndexOf(':');
        if (colon <= 0 || colon == value.Length - 1
            || !int.TryParse(value[(colon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out port)
            || port is <= 0 or > ushort.MaxValue)
        {
            host = string.Empty;
            return false;
        }

        host = value[..colon];
        return true;
    }

    /// <summary>What the process does, in the words an operator reads when they get it wrong.</summary>
    public static string HelpText => $"""
        TCGEngine XMage bridge (stages M2-M3d)

        A bridge process: a TCGEngine server toward the client, an XMage client toward a mage server.
        Point the TCGEngine client at ws://HOST:PORT/ws, sign in as a guest, read the XMage server's
        tables as lobbies, create or join a table, hand over a deck, and play the match XMage runs.

        Usage:
          dotnet run --project src/TCGEngine.XMage.Bridge -- [options]

        Options:
          --xmage HOST:PORT   The XMage server to bridge. Default {Default.XmageEndpoint}.
          --port N            WebSocket/HTTP port to serve /ws on. Default {DefaultPort}.
          --listen ADDR       Address to bind. Default 127.0.0.1 (loopback only).
          --guest NAME        Sign every client in under this XMage guest name. Default: each client's
                              own display name, folded into what XMage allows (1-40 ASCII letters,
                              digits, underscores).
          --ai-skill N        The skill XMage's computer players get in bot seats, 1-10.
                              Default {DefaultAiSkill}, XMage's own default.
          {IgnoreGameAiSwitch}
                              TEST ONLY: treat the XMage server as one without a game AI, so the
                              host's bots are played by this bridge (for a local test server).
          --help              This text.

        What works: sign in as a guest, the table list, creating and joining a table with a deck,
        uploading and choosing a deck, the lobby and table chat including private /w lines, watching a
        running table, starting a table this bridge created, the game view and prompts, actions and
        decisions, rollback with XMage's own permission dialog, Commander free-for-all with three or
        more players, conceding, and leaving again. On a server that offers XMage's game AI
        ("Computer - mad"), the host can reserve the last seats of a new table for bots, give each bot
        a deck, and the computers are seated when the host starts the match. On a server without one
        (beta.xmage.today), the host can set a bot into any free seat before the start: each bot is a
        guest session of its own on a person's seat, played by this bridge, and taken back by leaving.
        A constructed table defaults to XMage's
        Constructed - Freeform Unlimited; any exact XMage deck type can be chosen from the lobby's
        format list. Imported decks are published at GET /decks/details so the client can download
        their card pictures.

        What does not work yet: rejoin, drafts, sealed, a sideboard editor, tournaments, a bot outside
        a reserved seat on a server with a game AI, removing a computer XMage already seated, and a
        same-table rematch after the match ended. Each is refused with a message that says so, and the
        bridge never invents a game state to answer it from.
        """;
}
