// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Client.Net;

/// <summary>The XMage servers of the connect screen's server choice.</summary>
/// <remarks>
/// <para>
/// <b>WHY AN XMAGE TARGET POINTS AT A BRIDGE AND NOT AT AN XMAGE HOST.</b> An XMage target's
/// <see cref="ConnectTarget.Address"/> is <see cref="BridgeAddress"/> — a loopback WebSocket served
/// by <c>src/TCGEngine.XMage.Bridge</c> — while the XMage host lives in
/// <see cref="ConnectTarget.BridgeEndpoint"/> and is only ever mentioned in the note, as part of the
/// command that starts the bridge. Three reasons, in order of how much they hurt to get wrong:
/// </para>
/// <list type="number">
/// <item><description>
/// The client speaks exactly one protocol: the JSON WebSocket protocol of
/// <c>src/TCGEngine.Protocol</c> (<c>Hello</c>/<c>Welcome</c>, <c>ViewMessage</c>, …). XMage speaks
/// JBoss Remoting with Java serialization over plain TCP. Teaching the client the second one would
/// put an authoritative state machine, a card catalogue and rule knowledge into the presentation
/// layer — the one thing this client is built not to have, and the reason every screen can trust the
/// server. The bridge holds that state instead, as a server toward the client and a client toward
/// XMage, which is precisely what the protocol expects of the thing on the other end of a socket.
/// </description></item>
/// <item><description>
/// The client could not carry the XMage stack even if the protocol were the only problem: the bridge
/// is an ASP.NET Core host, and a Godot client cannot load ASP.NET assemblies (the measured failure is
/// in the header comment of <c>src/TCGEngine.Protocol/TCGEngine.Protocol.csproj</c>). The Android
/// build cannot start a second process; it hosts the same bridge in-process and still reaches it only
/// through this address — see <see cref="EmbeddedXmageBridge"/>.
/// </description></item>
/// <item><description>
/// A separate executable is removable. Deleting the bridge leaves the client exactly as it was,
/// because nothing in the client changed except a choice in a form.
/// </description></item>
/// </list>
/// <para>
/// <b>The two XMage entries share one address.</b> Both bridges answer on loopback port
/// <see cref="BridgePort"/>; they differ only in the <c>--xmage</c> host the bridge was started with,
/// which is why each has its own note naming its own command, and why <see cref="ForAddress"/>
/// cannot tell them apart and returns the public one. XMage is something a player selects, never
/// something the client falls into — the invariant in <c>execplan/xmage-bridge.md</c>.
/// </para>
/// </remarks>
public static partial class ConnectTargets
{
    /// <summary>The public XMage server XMage's own client calls XMage Beta.</summary>
    public const string XmageBetaId = "xmage-beta";

    /// <summary>An XMage server running on this computer, as XMage's own client offers it.</summary>
    public const string XmageLocalId = "xmage-local";

    /// <summary>The bridge on this computer, as it listens by default (<c>--port 5371</c>).</summary>
    public const string BridgeAddress = "ws://127.0.0.1:5371/ws";

    /// <summary>The live public XMage server. <c>xmage.de</c> and <c>mtgdecks.net</c> no longer answer on 17171.</summary>
    public const string XmageBetaEndpoint = "beta.xmage.today:17171";

    /// <summary>An XMage server on this computer, the second entry XMage's own client offers.</summary>
    public const string XmageLocalEndpoint = "localhost:17171";

    /// <summary>The port the bridge serves <c>/ws</c> on by default.</summary>
    public const int BridgePort = 5371;

    /// <summary>The form an XMage server's address has in this client: <c>xmage://host:port</c>. The bridge inside the client is what is dialed.</summary>
    public const string XmageScheme = "xmage";

    /// <summary>The port an XMage server listens on unless its operator chose another one.</summary>
    public const int XmagePort = 17171;

    /// <summary>
    /// The <c>host:port</c> of an XMage server written as <c>host</c>, <c>host:port</c> or <c>xmage://host:port</c>; null when it is none of them.
    /// </summary>
    public static string? XmageEndpoint(string? typed)
    {
        var text = (typed ?? "").Trim();
        if (!text.Contains("://", StringComparison.Ordinal)) text = XmageScheme + "://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != XmageScheme || uri.Host.Length == 0
            || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.AbsolutePath is not ("" or "/")) return null;
        return uri.Port == 0 ? null : uri.Host + ":" + (uri.Port < 0 ? XmagePort : uri.Port).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The address under which this client remembers an XMage server.</summary>
    public static string XmageAddress(string endpoint) => XmageScheme + "://" + endpoint;

    /// <summary>Whether an address names an XMage server itself, not the bridge toward an unnamed one.</summary>
    public static bool IsXmageAddress(string? address) => (address ?? "").TrimStart().StartsWith(XmageScheme + "://", StringComparison.OrdinalIgnoreCase);

    static partial void ResolveGameAddress(string address, ref string socket) { if (IsXmageAddress(address)) socket = BridgeAddress; }

    /// <summary>
    /// The choices of the edition that plays on XMage servers only. Each has an address of its own, so that the saved one
    /// leads back to the server that was meant.
    /// </summary>
    public static ConnectTarget[] EditionTargets() =>
    [
        new(XmageBetaId, "xmage.server.public", XmageAddress(XmageBetaEndpoint), "xmage.server.public_note", XmageBetaEndpoint, RequiresGuestName: true),
        new(XmageLocalId, "xmage.server.local", XmageAddress(XmageLocalEndpoint), "xmage.server.local_note", XmageLocalEndpoint, RequiresGuestName: true),
        new(CustomId, "xmage.server.other", null, "xmage.server.other_note", BridgeEndpoint: null, RequiresGuestName: true),
    ];

    // XMage's guest rule is the one IsUsableGuestName checks, and XMage enforces it.
    static partial void AddGameTargets(List<ConnectTarget> targets)
    {
        targets.Add(new(XmageBetaId, "login.preset_xmage_beta", BridgeAddress,
            "login.preset_note_xmage_beta", XmageBetaEndpoint, RequiresGuestName: true));
        targets.Add(new(XmageLocalId, "login.preset_xmage_local", BridgeAddress,
            "login.preset_note_xmage_local", XmageLocalEndpoint, RequiresGuestName: true));
    }

    static partial void MatchLocalBridge(string address, ref bool bridge)
    {
        if (IsXmageAddress(address)) { bridge = true; return; }
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return;
        if (uri.Scheme is not ("ws" or "wss") || uri.Port != BridgePort) return;
        // Uri keeps the brackets of an IPv6 literal, so both spellings count as this computer.
        bridge = uri.Host is "127.0.0.1" or "localhost" or "::1" or "[::1]";
    }

    /// <summary>
    /// The command that starts a bridge toward <paramref name="xmageEndpoint"/>. One place, because
    /// the note under the address field and the hint after a refused connection have to say the same
    /// thing, and a player who copies one of them must get a working command.
    /// </summary>
    public static string BridgeCommand(string xmageEndpoint = XmageBetaEndpoint) =>
        $"dotnet run --project src/TCGEngine.XMage.Bridge -- --xmage {xmageEndpoint} --port {BridgePort}";
}
