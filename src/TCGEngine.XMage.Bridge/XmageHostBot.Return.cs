// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.XMage.Bridge;

/// <summary>A host bot's line: restored like the player's, because XMage holds the bot's seat the same way.</summary>
public sealed partial class XmageHostBot
{
    /// <summary>
    /// A bot is a guest of its own, so its line breaks and comes back on its own: XMage keeps its seat, and the gateway
    /// signs it in again with its restore id. Only the game calls need the new session id.
    /// </summary>
    private void WatchLine()
    {
        _gateway.HoldsSeat = () => TableId is not null && Volatile.Read(ref _disposed) == 0;
        _gateway.LineRestored += () =>
        {
            if (Player is not { } player) return;
            if (player.Room is { } room) room.SessionId = _gateway.Session.SessionId;
            player.AskedAgain();
        };
    }
}

public sealed partial class XmageBotPlayer
{
    /// <summary>
    /// XMage asks its open question again after a restored line. The bot takes it as new: the answer it gave before may
    /// have gone into the dead line.
    /// </summary>
    internal void AskedAgain()
    {
        _handled = null;
        _signal.Set();
    }
}
