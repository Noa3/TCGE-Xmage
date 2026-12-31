// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>How the bridge gets a lost line to XMage back.</summary>
public sealed partial record BridgeConfig
{
    /// <summary>
    /// How long the bridge tries by itself to restore a lost line to XMage while the player sits at a table. Zero
    /// turns it off, and a lost line ends the session as it always did.
    /// </summary>
    /// <remarks>
    /// XMage drops a user that has been silent for three minutes (<c>UserManagerImpl</c>,
    /// <c>USER_CONNECTION_TIMEOUT_SESSION_EXPIRE_AFTER_SECS</c>, checked every 30 seconds). The silence starts at the
    /// last keep-alive before the line broke, up to <see cref="KeepAliveInterval"/> earlier, so the bridge stops in
    /// good time before that: a later sign-in would get a new user without the seat.
    /// </remarks>
    public TimeSpan ReturnWindow { get; init; } = TimeSpan.FromSeconds(150);

    /// <summary>
    /// Every XMage session the bridge opens, the player's and each host bot's, the moment it is signed in. For a test
    /// that has to cut one; not a command-line option.
    /// </summary>
    public Action<XmageSession>? XmageSessionOpened { get; init; }
}

/// <summary>Opening an XMage line for the bridge, new or restored.</summary>
public static class XmageLines
{
    /// <summary>Signs a guest in; with <paramref name="restoreSessionId"/> XMage gives back the user it holds under it.</summary>
    public static XmageSession Open(BridgeConfig config, string guest, string? restoreSessionId = null)
    {
        var session = XmageSession.ConnectGuest(config.XmageHost, config.XmagePort, guest, restoreSessionId: restoreSessionId);
        config.XmageSessionOpened?.Invoke(session);
        return session;
    }

    /// <summary>
    /// The pause before the n-th try to restore a line: at once, then 1, 2, 4, 8 and 15 seconds, then every 30.
    /// </summary>
    /// <remarks>
    /// A line usually breaks for a moment (a phone between two networks, a router), so the first tries come fast;
    /// a server that is down is not asked every second for the remaining two minutes.
    /// </remarks>
    public static TimeSpan PauseBefore(int attempt) => TimeSpan.FromSeconds(attempt switch
    {
        <= 0 => 0,
        1 => 1,
        2 => 2,
        3 => 4,
        4 => 8,
        5 => 15,
        _ => 30,
    });
}
