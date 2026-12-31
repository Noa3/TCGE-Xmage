// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Net.WebSockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TCGEngine.Server;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// The bridge's own process: a WebSocket endpoint at <c>/ws</c> and a health line beside it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Shaped like the own server on purpose.</b> <c>src/TCGEngine.Server/Program.cs</c> registers
/// <c>UseWebSockets()</c> on the pipeline - not per listener, because <c>IApplicationBuilder</c> is where
/// that method lives - and maps <c>/ws</c> to a session that reads until the client stops. A client is
/// pointed at <c>ws://host:port/ws</c> by an address string and does the rest, so a second server
/// implementation needs no client change to be reachable
/// (<c>execplan/xmage-bridge.md</c>, "Context and Orientation").
/// </para>
/// <para>
/// <b>Why this is a type and not only a <c>Main</c>.</b> The acceptance for this stage drives the bridge
/// over a real <c>ClientWebSocket</c> against a fake XMage server, which needs a host that starts on a
/// loopback port chosen by the operating system and reports the port it got. The same code path serves
/// the command line, so the thing tested is the thing run.
/// </para>
/// </remarks>
public sealed class BridgeHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private BridgeHost(WebApplication app, BridgeConfig config)
    {
        _app = app;
        Config = config;
    }

    /// <summary>What this bridge is serving.</summary>
    public BridgeConfig Config { get; }

    /// <summary>The TCP port actually bound, which is the number an operator or a test dials.</summary>
    public int Port { get; private set; }

    /// <summary>Completes when the host begins to stop.</summary>
    public Task Stopped => _stopped.Task;

    /// <summary>Starts the bridge and waits until it is listening.</summary>
    public static async Task<BridgeHost> StartAsync(BridgeConfig config, CancellationToken cancellationToken = default)
    {
        // The same host runs as its own executable and inside the Godot client (the Android build has
        // no second process to start). Inside Godot there is no managed entry assembly and the working
        // directory is wherever the launcher put it - "/" on Android, where a config file watcher on the
        // content root fails. So the application name is given explicitly, as the own server does in
        // src/TCGEngine.Server/Program.cs, the content root is this assembly's directory, and the bridge,
        // which has no configuration file, does not watch one.
        WebApplicationBuilder builder;
        using (System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(typeof(BridgeHost).Assembly)!
                   .EnterContextualReflection())
        {
            builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                Args = new[] { "--hostBuilder:reloadConfigOnChange=false" },
                ApplicationName = typeof(BridgeHost).Assembly.GetName().Name,
                ContentRootPath = ContentRoot(),
            });
        }

        // The bind address and port come from the config rather than from the environment, so a test that
        // asks for port 0 gets a free port and does not collide with a bridge somebody else left running.
        builder.WebHost.UseUrls($"http://{config.Host}:{config.Port}");
        if (config.QuietLogs)
        {
            // A test host that logs every frame makes the test output unreadable, and the failure a test
            // reports is the assertion, not the transcript.
            builder.Logging.ClearProviders();
        }

        var app = builder.Build();
        if (config.QuietLogs) app.Logger.LogInformation("XMage bridge for {Endpoint}", config.XmageEndpoint);

        // WebSocket support has to be in the pipeline before the endpoint that uses it; without it the
        // upgrade request arrives as an ordinary request and is refused.
        app.UseWebSockets();

        var decks = new BridgeDeckCatalog();

        app.MapGet("/decks/details", () => Results.Json(decks.DeckInfos(), WireProtocol.Options));

        app.MapGet("/health", () => Results.Json(new
        {
            status = "ok",
            server = "tcgengine-xmage-bridge",
            xmage = config.XmageEndpoint,
            protocol = $"{XmageWireVersion.Oldest} to {XmageWireVersion.Newest}, newer ones untested",
            // An operator reads this to know what a running bridge will and will not do.
            implemented = "lobby, chat, whispers, game, watch, deck details, rollback permission, multiplayer commander, "
                + "reserved bot seats (servers with a game AI), host bots in any free seat (servers without one), "
                + "best-of-three matches with the sideboard step, booster draft and sealed events of one set (elimination, Swiss), "
                + "a lost line to XMage restored while XMage holds the seat, return tickets after a program restart",
            refused = "cube, random-set and Jumpstart events, constructed tournaments, private events, replay, vote, "
                + "bots outside reserved seats on a server with a game AI, unseating a seated computer, "
                + "host bots after a program restart",
            returnWindowSeconds = (int)config.ReturnWindow.TotalSeconds,
            aiSkill = config.AiSkill,
            // Only ever true on a test bridge: the server's game AI is ignored so the host bots can be tested.
            ignoreGameAi = config.IgnoreGameAi,
        }));

        app.Map("/ws", async context =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync(
                    "This endpoint expects a WebSocket connection: ws://" + context.Request.Host + "/ws");
                return;
            }

            using var socket = await context.WebSockets.AcceptWebSocketAsync();

            // A client that stalls mid-message is dropped rather than holding a slot forever - the same
            // grace period the own server gives.
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(120));
            await new BridgeSession(socket, config, decks).RunAsync(timeout.Token);
        });

        var host = new BridgeHost(app, config);
        await app.StartAsync(cancellationToken);
        host.Port = BoundPort(app, config);
        app.Lifetime.ApplicationStopping.Register(() => host._stopped.TrySetResult());
        return host;
    }

    /// <summary>
    /// The port the server bound. Asked of the address feature rather than read back from the config,
    /// because the two differ exactly when it matters: a host started on port 0 got some other port, and a
    /// caller that guessed would dial nothing.
    /// </summary>
    private static int BoundPort(WebApplication app, BridgeConfig config)
    {
        var addresses = app.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()?.Addresses;
        if (addresses is not null)
        {
            foreach (var address in addresses)
            {
                if (Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Port > 0) return uri.Port;
            }
        }

        return config.Port;
    }

    /// <summary>A directory that exists on every platform the bridge runs on, for the host's content root.</summary>
    /// <remarks>
    /// Inside the Android client an assembly has no file location and <see cref="AppContext.BaseDirectory"/>
    /// may be empty unless the host set it, and there is no <c>/tmp</c>; so every candidate is checked.
    /// </remarks>
    private static string ContentRoot()
    {
        var candidates = new[]
        {
            Path.GetDirectoryName(typeof(BridgeHost).Assembly.Location),
            AppContext.BaseDirectory,
            Path.GetTempPath(),
            Environment.CurrentDirectory,
        };
        foreach (var candidate in candidates)
            if (!string.IsNullOrEmpty(candidate) && Directory.Exists(candidate)) return candidate;
        throw new InvalidOperationException("The XMage bridge found no existing directory to use as its content root.");
    }

    /// <summary>Stops the bridge. Clients are dropped; each one's XMage session leaves with its socket.</summary>
    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
