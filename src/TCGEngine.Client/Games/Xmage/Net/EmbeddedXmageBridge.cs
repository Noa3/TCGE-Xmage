// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Net;
using System.Net.Sockets;
using TCGEngine.XMage.Bridge;

namespace TCGEngine.Client.Net;

// Pure C# on purpose, like ConnectTargets and ServerConnection: no Godot type appears here, so the
// lifecycle is testable without an engine.

/// <summary>
/// The XMage bridge, run inside the client process instead of as a separate executable.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why.</b> On a desktop a player starts <c>src/TCGEngine.XMage.Bridge</c> next to the client
/// (<see cref="ConnectTargets.BridgeCommand"/>). A phone cannot: an Android app is one process and has no
/// shell to start a second one. So the Android build hosts the very same <see cref="BridgeHost"/> in its
/// own process, listening on the same loopback address the XMage connect targets already dial
/// (<see cref="ConnectTargets.BridgeAddress"/>). Nothing else changes: the client still speaks only its
/// own JSON WebSocket protocol, the bridge still holds the XMage session, and the rules still run on the
/// XMage server. The architecture of <c>execplan/xmage-bridge.md</c> is kept; only the process boundary
/// between client and bridge is gone.
/// </para>
/// <para>
/// <b>Opt-in.</b> <see cref="Enabled"/> is set by the app (Android, or <c>--embedded-xmage-bridge</c> on
/// a desktop to exercise the same path). With it off, the client behaves exactly as before and expects
/// an external bridge.
/// </para>
/// <para>
/// <b>One bridge, one XMage server.</b> Both XMage targets share one bridge address and differ only in
/// the XMage endpoint, so choosing the other target restarts the bridge toward the other endpoint.
/// If the port is already taken - a desktop with a bridge already running - the running one is used.
/// </para>
/// </remarks>
public sealed class EmbeddedXmageBridge : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private BridgeHost? _host;
    private bool _disposed;

    /// <summary>
    /// The note under a bridged target while the bridge runs inside: the keys are written out, so that an edition's
    /// catalogue keeps them (a key put together at run time is not seen by the export).
    /// </summary>
    public static string NoteKey(string note) => note switch
    {
        "login.preset_note_xmage_beta" => "login.preset_note_xmage_beta_embedded",
        "login.preset_note_xmage_local" => "login.preset_note_xmage_local_embedded",
        _ => note,
    };

    /// <summary>True when XMage targets are served by a bridge inside this process.</summary>
    public static bool Enabled { get; set; }

    /// <summary>The XMage endpoint the running embedded bridge serves, or null when none runs.</summary>
    public string? Endpoint => _host?.Config.XmageEndpoint;

    /// <summary>
    /// Makes sure a bridge toward <paramref name="xmageEndpoint"/> answers at
    /// <see cref="ConnectTargets.BridgeAddress"/>. Returns false when an external bridge already holds the
    /// port, which the caller then simply dials.
    /// </summary>
    /// <exception cref="ArgumentException">The endpoint is not <c>host:port</c>.</exception>
    public async Task<bool> EnsureAsync(string xmageEndpoint, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!BridgeConfig.TryParse(
                new[] { "--xmage", xmageEndpoint, "--port", ConnectTargets.BridgePort.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                out var parsed, out var error) || parsed is null)
            throw new ArgumentException(error ?? "Not an XMage endpoint: " + xmageEndpoint, nameof(xmageEndpoint));

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_host is { } running)
            {
                if (string.Equals(running.Config.XmageEndpoint, parsed.XmageEndpoint, StringComparison.OrdinalIgnoreCase))
                    return true;
                // The other XMage target: same address, other server. Its sessions end with the old host.
                _host = null;
                await running.DisposeAsync().ConfigureAwait(false);
            }

            if (!PortIsFree(ConnectTargets.BridgePort)) return false;

            // Loopback only, like the external bridge's default: this is not a public service.
            _host = await BridgeHost.StartAsync(parsed with { Host = IPAddress.Loopback, QuietLogs = true }, cancellationToken)
                .ConfigureAwait(false);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Stops the embedded bridge; every XMage session it holds leaves with it.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_host is { } host)
            {
                _host = null;
                await host.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>True when nothing listens on the loopback port, so the embedded bridge can bind it.</summary>
    internal static bool PortIsFree(int port)
    {
        try
        {
            var probe = new TcpListener(IPAddress.Loopback, port);
            probe.Start();
            probe.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
