// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Net;

namespace TCGEngine.Client;

public partial class App
{
    /// <summary>The XMage bridge inside this process; idle unless <see cref="EmbeddedXmageBridge.Enabled"/>.</summary>
    private readonly EmbeddedXmageBridge _embeddedXmageBridge = new();

    /// <summary>
    /// Turns the embedded bridge on where no separate bridge can run (Android), or on a desktop that asks
    /// for it with <c>--embedded-xmage-bridge</c> so the same path can be checked there.
    /// </summary>
    private static void ConfigureEmbeddedXmageBridge()
    {
        EmbeddedXmageBridge.Enabled = OS.HasFeature("android")
            || ClientEdition.HostsXmageBridge && !OS.GetCmdlineUserArgs().Contains("--external-xmage-bridge")
            || OS.GetCmdlineUserArgs().Contains("--embedded-xmage-bridge")
            || OS.GetCmdlineArgs().Contains("--embedded-xmage-bridge");

        // On Android, Mono leaves AppContext.BaseDirectory empty, and ASP.NET Core resolves its content
        // root against it (Path.GetFullPath("") throws). The app's private data directory is the honest
        // base there: it exists, it is writable, and nothing else in this process claims the value.
        if (EmbeddedXmageBridge.Enabled && string.IsNullOrEmpty(AppContext.BaseDirectory))
        {
            var userDir = ProjectSettings.GlobalizePath("user://");
            if (!string.IsNullOrEmpty(userDir))
                AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", userDir.EndsWith('/') ? userDir : userDir + "/");
        }
    }

    /// <summary>
    /// Before an XMage target is dialed: starts the embedded bridge toward the XMage server the picker
    /// names. Does nothing for any other address, or when the embedded bridge is off.
    /// </summary>
    private async Task EnsureEmbeddedXmageBridgeAsync(string address, CancellationToken cancellationToken)
    {
        if (!EmbeddedXmageBridge.Enabled || !ConnectTargets.IsLocalBridge(address)) return;
        // Both XMage targets share the address; only the picker knows which server was meant. A saved
        // address restored without a picker choice means the public server, as ForAddress says.
        var selected = _loginScreen is { } login && IsInstanceValid(login) ? ConnectTargets.Find(login.SelectedServerId) : null;
        var endpoint = (ConnectTargets.IsXmageAddress(address) ? ConnectTargets.XmageEndpoint(address) : null)
            ?? (selected is { IsBridged: true } ? selected.BridgeEndpoint : null)
            ?? ConnectTargets.ForAddress(address).BridgeEndpoint
            ?? ConnectTargets.XmageBetaEndpoint;
        // The bridge is a net8 ASP.NET Core host like the friend server: an editor/debug client on .NET 10 finds
        // Microsoft.AspNetCore 8 only through the same resolver the hosting path attaches (Android swaps the references).
        PrepareHostRuntime();
        try
        {
            var own = await _embeddedXmageBridge.EnsureAsync(endpoint, cancellationToken);
            if (!own) GD.Print("XMage bridge port is taken; using the bridge that is already running.");
        }
        catch (Exception ex)
        {
            // The player sees connect.failed_bridge_embedded; the log keeps the reason.
            GD.PushError($"Embedded XMage bridge toward {endpoint} did not start: {ex}");
            throw;
        }
    }
}
