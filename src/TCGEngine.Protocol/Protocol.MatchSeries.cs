// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Server;

/// <summary>Where a match of several games stands after one of them.</summary>
/// <param name="WinsNeeded">How many games a player has to win.</param>
/// <param name="Wins">The games each seat has won, by seat index.</param>
/// <param name="Continues">Whether another game follows; false once somebody won the match or left it.</param>
public sealed record MatchSeries(int WinsNeeded, IReadOnlyList<int> Wins, bool Continues);

public sealed partial record MatchOverMessage
{
    /// <summary>The match this game belongs to, for a table that plays several games; null for a single one and from older senders.</summary>
    /// <remarks>While it continues, every player asks for the next game with <see cref="RematchMessage"/>, not only the host.</remarks>
    public MatchSeries? Series { get; init; }
}
