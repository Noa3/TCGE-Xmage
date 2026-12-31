// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Server;

/// <summary>
/// From a server that speaks for another game server (a bridge): its own line there broke, and it is getting the seat back, or
/// the seat is there again. This client's connection is fine meanwhile; the table stands still and takes no move.
/// </summary>
/// <remarks>When the line cannot be brought back the bridge ends this connection, which says the rest.</remarks>
public sealed record GameServerLineMessage : ServerMessage
{
    /// <summary>True while the line is gone, false once the seat is back.</summary>
    public bool Lost { get; init; }
}
