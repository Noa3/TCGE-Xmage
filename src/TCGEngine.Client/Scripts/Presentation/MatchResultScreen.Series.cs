// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>The result of one game of a longer match: where the match stands, and the way to its next game.</summary>
public partial class MatchResultScreen
{
    private MatchSeries? Series => _conclusion?.Series is { WinsNeeded: > 1 } series ? series : null;

    /// <summary>This seat's deck for the next game is in; there is nothing left to press but the way out.</summary>
    private bool _nextGameAgreed;

    /// <summary>Another game of this match follows. Every player asks for it, not only the host.</summary>
    private bool NextGameFollows => _participant && Series is { Continues: true };

    private string HeadingKey(ResultPresentation presentation) => NextGameFollows ? presentation.Kind switch
    {
        ResultKind.Victory => "result.series.heading_won",
        ResultKind.Defeat => "result.series.heading_lost",
        _ => presentation.Heading,
    } : presentation.Heading;

    /// <summary>"Best of 3 · 1 : 0", the viewer's games first; more than two people are named.</summary>
    private string SeriesLine()
    {
        if (Series is not { } series || _presentation is not { } shown) return "";
        var seats = shown.Standings.Where(row => row.Id.Value >= 0 && row.Id.Value < series.Wins.Count).ToArray();
        var score = seats.Length == 2
            ? string.Join(" : ", seats.OrderByDescending(row => row.IsViewer).Select(row => series.Wins[row.Id.Value]))
            : string.Join(" · ", seats.Select(row => $"{row.Name} {series.Wins[row.Id.Value]}"));
        return MatchTerms.Length(series.WinsNeeded) + " · " + UiLocalization.Text("result.series.score", score);
    }
}
