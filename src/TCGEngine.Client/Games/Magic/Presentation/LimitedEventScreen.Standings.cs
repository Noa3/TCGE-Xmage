// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>Rounds, pairings and standings while the matches run and after the last one.</summary>
public partial class LimitedEventScreen
{
    private void BuildStandingsArea(VBoxContainer area, LimitedEventView view, LimitedSeatPrivateView you)
    {
        var top = FrontendStyle.Surface(18, featured: true); area.AddChild(top);
        var topColumn = FrontendStyle.Column(8); top.AddChild(topColumn);
        var finished = view.Phase == LimitedEventPhases.Finished;
        var mine = LimitedEventLabels.CurrentMatchOf(view, you.Seat);
        string headline;
        if (finished) headline = UiLocalization.Text("limited.finished");
        else if (you.CurrentRoomId.Length > 0) headline = UiLocalization.Text("limited.match.in_progress",
            OpponentName(view, mine, you.Seat));
        else if (mine is { Status: "bye" }) headline = UiLocalization.Text("limited.match.your_bye");
        else headline = UiLocalization.Text(view.Seats.Any(seat => seat.Index == you.Seat && seat.Out) ? "limited.match.out" : "limited.match.wait_round");
        var head = Plain(headline, 20, MatchStyle.Text, true); head.Name = "LimitedRoundHeadline"; topColumn.AddChild(head);
        if (you.CurrentRoomId.Length > 0)
        {
            var back = FrontendStyle.Action("limited.match.return", true); back.Name = "LimitedReturnToMatch";
            UiActionGlyphs.Apply(back, UiActionGlyph.Play);
            var room = you.CurrentRoomId;
            back.Pressed += () => ReturnToMatchRequested?.Invoke(room);
            back.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            topColumn.AddChild(back);
        }

        var row = FrontendStyle.Row(18); row.SizeFlagsVertical = SizeFlags.ExpandFill; area.AddChild(row);
        // Standings.
        var standings = FrontendStyle.Surface(14); standings.Name = "LimitedStandings";
        standings.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(standings);
        var table = FrontendStyle.Column(6); standings.AddChild(table);
        table.AddChild(FrontendStyle.Section(UiLocalization.Text(finished ? "limited.standings.final" : "limited.standings.title")));
        var grid = new GridContainer { Columns = 4, Name = "LimitedStandingsGrid" };
        grid.AddThemeConstantOverride("h_separation", 26); grid.AddThemeConstantOverride("v_separation", 6);
        table.AddChild(grid);
        foreach (var key in new[] { "limited.standings.place", "limited.standings.player", "limited.standings.record", "limited.standings.points" })
            grid.AddChild(Plain(UiLocalization.Text(key), 13, FrontendStyle.Brass));
        var place = 0;
        foreach (var line in LimitedEventLabels.OrderedStandings(view))
        {
            place++;
            var colour = line.Seat == you.Seat ? FrontendStyle.Brass : MatchStyle.Text;
            grid.AddChild(Plain(place.ToString(System.Globalization.CultureInfo.InvariantCulture), 16, colour));
            var who = Plain(LimitedEventLabels.SeatName(view, line.Seat), 16, colour); who.ClipText = true;
            who.CustomMinimumSize = new Vector2(220, 0);
            grid.AddChild(who);
            grid.AddChild(Plain(UiLocalization.Text("limited.standings.wld", line.Wins, line.Losses, line.Draws), 16, colour));
            grid.AddChild(Plain(line.Points.ToString(System.Globalization.CultureInfo.InvariantCulture), 16, colour));
        }
        foreach (var team in view.Teams)
            table.AddChild(Plain(UiLocalization.Text(LimitedEventLabels.TeamResultKey(team.Result), team.Team + 1, team.MatchWins), 15, MatchStyle.Mint));

        // Pairings of the current (or last) round.
        var pairings = FrontendStyle.Surface(14); pairings.Name = "LimitedPairings";
        pairings.CustomMinimumSize = new Vector2(Mathf.Clamp(_eventWidth * .32f, 320, 520), 0);
        row.AddChild(pairings);
        var list = FrontendStyle.Column(6); pairings.AddChild(list);
        list.AddChild(FrontendStyle.Section(UiLocalization.Text("limited.round", Math.Max(1, view.MatchRound), view.MatchRounds)));
        foreach (var match in view.Matches.Where(match => match.Round == view.MatchRound))
        {
            var line = new PanelContainer { Name = "LimitedPairing" };
            var involved = match.SeatA == you.Seat || match.SeatB == you.Seat;
            FrontendStyle.SkinPill(line, involved ? FrontendStyle.Brass : new Color(UiLook.Now.Seam));
            var column = FrontendStyle.Column(2); line.AddChild(column);
            var players = match.SeatB < 0
                ? UiLocalization.Text("limited.match.bye_line", LimitedEventLabels.SeatName(view, match.SeatA))
                : UiLocalization.Text("limited.match.vs", LimitedEventLabels.SeatName(view, match.SeatA), LimitedEventLabels.SeatName(view, match.SeatB));
            column.AddChild(Plain(players, 15, MatchStyle.Text, true));
            var state = UiLocalization.Text(LimitedEventLabels.MatchStatusKey(match.Status));
            if (match.Status == "finished")
                state = match.WinnerSeat is { } winner
                    ? UiLocalization.Text("limited.match.winner", LimitedEventLabels.SeatName(view, winner))
                    : UiLocalization.Text("limited.match.no_winner");
            column.AddChild(Plain(state, 13, MatchStyle.Muted));
            list.AddChild(line);
        }
    }

    private static string OpponentName(LimitedEventView view, LimitedMatchView? match, int seat) =>
        match is null ? "" : LimitedEventLabels.SeatName(view, match.SeatA == seat ? match.SeatB : match.SeatA);
}
