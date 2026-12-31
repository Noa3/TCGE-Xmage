// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>The event a player sits at: header, seats, and the phase's own area.</summary>
public partial class LimitedEventScreen
{
    private VBoxContainer _seatColumn = null!;
    private Control _phaseArea = null!;
    private PanelContainer _seatPanel = null!;
    private HBoxContainer _eventRow = null!;
    private float _eventWidth = 1500;

    private void RebuildEvent()
    {
        // The notice outlives the rebuild: it is moved back below the new content by Refresh.
        if (_notice.GetParent() == _eventBody) _eventBody.RemoveChild(_notice);
        Clear(_eventBody);
        if (_session.State is not { You: { } you, Event: { } view }) return;
        _picks.Sync(you);
        _deck.Sync(you, view.MinimumDeckSize);

        // Header: what the event is and where it stands; the way out on the right.
        var header = FrontendStyle.Row(14); _eventBody.AddChild(header);
        var titles = FrontendStyle.Column(2); titles.SizeFlagsHorizontal = SizeFlags.ExpandFill; header.AddChild(titles);
        var name = Plain(view.Name, 28, MatchStyle.Text); name.Name = "LimitedEventName"; titles.AddChild(name);
        var phase = view.Phase switch
        {
            LimitedEventPhases.Playing => UiLocalization.Text("limited.round", view.MatchRound, view.MatchRounds),
            _ => UiLocalization.Text(LimitedEventLabels.PhaseKey(view.Phase)),
        };
        var line = Plain(UiLocalization.Text("limited.event.header", FormatName(view.Format), view.SetName, phase), 16, FrontendStyle.Sage);
        line.Name = "LimitedEventPhase"; titles.AddChild(line);
        if (view.CollationNotice.Length > 0) line.TooltipText = ServerTextLocalization.Localize(view.CollationNotice);
        var leave = FrontendStyle.Action("limited.leave"); leave.Name = "LimitedLeave";
        leave.TooltipText = UiLocalization.Text(view.Phase == LimitedEventPhases.Lobby ? "limited.leave_help_lobby" : ShowsFaces ? "limited.leave_help_quit" : "limited.leave_help_running");
        FrontendStyle.StyleQuiet(leave);
        leave.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        leave.Pressed += LeaveEvent;
        header.AddChild(leave);

        _eventRow = FrontendStyle.Row(18); _eventRow.SizeFlagsVertical = SizeFlags.ExpandFill; _eventBody.AddChild(_eventRow);
        _seatPanel = FrontendStyle.Surface(14); _seatPanel.Name = "LimitedSeats";
        _seatPanel.CustomMinimumSize = new Vector2(320, 0);
        _eventRow.AddChild(_seatPanel);
        var seatScroll = FrontendStyle.Scroll("LimitedSeatsScroll"); _seatPanel.AddChild(seatScroll);
        _seatColumn = FrontendStyle.Column(8); _seatColumn.SizeFlagsHorizontal = SizeFlags.ExpandFill; seatScroll.AddChild(_seatColumn);
        BuildSeats(view, you);

        var main = FrontendStyle.Column(10); main.Name = "LimitedPhaseArea";
        main.SizeFlagsHorizontal = SizeFlags.ExpandFill; main.SizeFlagsVertical = SizeFlags.ExpandFill;
        _phaseArea = main; _eventRow.AddChild(main);
        switch (view.Phase)
        {
            case LimitedEventPhases.Lobby: BuildLobbyArea(main, view, you); break;
            case LimitedEventPhases.Drafting: BuildDraftArea(main, view, you); break;
            case LimitedEventPhases.Building: BuildDeckArea(main, view, you); break;
            default: BuildStandingsArea(main, view, you); break;
        }
    }

    private void ReflowEvent(float width)
    {
        _eventWidth = width;
        if (_seatPanel is not null && IsInstanceValid(_seatPanel))
            _seatPanel.CustomMinimumSize = new Vector2(Mathf.Clamp(width * .2f, 270, 340), 0);
        ReflowGrids();
    }

    private void LeaveEvent()
    {
        if (_pending is not null) return;
        var id = NewId();
        if (Request(new LeaveLimitedEventMessage { RequestId = id, EventId = _session.EventId }))
            _session.PendingLeave = id;
    }

    // ------------------------------------------------------------------ seats

    private void BuildSeats(LimitedEventView view, LimitedSeatPrivateView you)
    {
        _seatColumn.AddChild(FrontendStyle.Section(UiLocalization.Text("limited.seats.title")));
        var host = you.Seat == 0;
        var lobby = view.Phase == LimitedEventPhases.Lobby;
        foreach (var seat in view.Seats)
        {
            var panel = new PanelContainer { Name = "LimitedSeat_" + seat.Index };
            FrontendStyle.SkinPill(panel, seat.Index == you.Seat ? FrontendStyle.Brass : seat.Occupied ? MatchStyle.Mint : new Color(UiLook.Now.Seam));
            var column = FrontendStyle.Column(2); panel.AddChild(column);
            var top = FrontendStyle.Row(8); column.AddChild(top);
            var badge = Plain((seat.Index + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture), 14, FrontendStyle.Brass);
            top.AddChild(badge);
            var who = !seat.Occupied ? UiLocalization.Text("limited.seat.empty")
                : seat.Index == you.Seat ? UiLocalization.Text("limited.seat.you", seat.DisplayName)
                : seat.DisplayName;
            var nameLabel = Plain(who, 16, seat.Occupied ? MatchStyle.Text : MatchStyle.Muted);
            nameLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill; nameLabel.ClipText = true; nameLabel.TooltipText = who;
            nameLabel.MouseFilter = MouseFilterEnum.Pass;
            top.AddChild(nameLabel);
            if (host && lobby && seat.Index != 0 && (!seat.Occupied || seat.IsBot))
            {
                var bot = new Button
                {
                    Name = "LimitedSeatBot", Text = UiLocalization.Text(seat.IsBot ? "limited.seat.remove_bot" : "limited.seat.add_bot"),
                    AutoTranslateMode = AutoTranslateModeEnum.Disabled, CustomMinimumSize = new Vector2(0, 30),
                };
                FrontendStyle.StyleQuiet(bot);
                bot.AddThemeFontSizeOverride("font_size", 13);
                bot.Disabled = _pending is not null;
                var index = seat.Index; var isBot = seat.IsBot;
                bot.Pressed += () => Request(new SetLimitedSeatBotMessage { RequestId = NewId(), EventId = view.EventId, Seat = index, IsBot = !isBot });
                top.AddChild(bot);
            }
            var facts = new List<string>();
            if (seat.Team is { } team) facts.Add(UiLocalization.Text("limited.seat.team", team + 1));
            if (seat.IsBot) facts.Add(UiLocalization.Text("limited.seat.bot"));
            if (seat.Replaced) facts.Add(UiLocalization.Text("limited.seat.replaced"));
            if (seat.Out) facts.Add(UiLocalization.Text("limited.seat.out"));
            else if (seat.Occupied && !seat.IsBot && !seat.Connected) facts.Add(UiLocalization.Text("limited.seat.offline"));
            if (view.Phase == LimitedEventPhases.Drafting) facts.Add(UiLocalization.Text("limited.seat.packs", seat.PacksWaiting));
            if (view.Phase == LimitedEventPhases.Building)
                facts.Add(UiLocalization.Text(seat.DeckSubmitted ? "limited.seat.deck_ready" : "limited.seat.deck_building"));
            if (facts.Count > 0) column.AddChild(Plain(string.Join("  ·  ", facts), 13, MatchStyle.Muted, true));
            _seatColumn.AddChild(panel);
        }
    }

    // ------------------------------------------------------------------ lobby

    private void BuildLobbyArea(VBoxContainer area, LimitedEventView view, LimitedSeatPrivateView you)
    {
        var card = FrontendStyle.Surface(22, featured: true); area.AddChild(card);
        var column = FrontendStyle.Column(12); card.AddChild(column);
        var empty = view.Seats.Count(seat => !seat.Occupied);
        column.AddChild(FrontendStyle.Heading(UiLocalization.Text("limited.lobby.title"), 24));
        column.AddChild(Plain(UiLocalization.Text(FormatInfoKey(view), view.MinimumDeckSize), 15, FrontendStyle.Sage, true));
        if (view.PickSeconds > 0) column.AddChild(Plain(UiLocalization.Text("limited.event.pick_timer", view.PickSeconds), 15, MatchStyle.Muted));
        column.AddChild(Plain(UiLocalization.Text(you.Seat == 0 ? "limited.lobby.host_hint" : "limited.lobby.wait_host"), 16, MatchStyle.Text, true));
        if (you.Seat != 0) return;
        var actions = FrontendStyle.Row(10); column.AddChild(actions);
        var fill = FrontendStyle.Action("limited.fill_bots"); fill.Name = "LimitedFillBots";
        fill.Disabled = empty == 0 || _pending is not null;
        fill.Pressed += () => FillWithBots(view);
        actions.AddChild(fill);
        var start = FrontendStyle.Action("limited.start", true); start.Name = "LimitedStart";
        UiActionGlyphs.Apply(start, UiActionGlyph.Start);
        start.Disabled = empty > 0 || _pending is not null;
        start.TooltipText = empty > 0 ? UiLocalization.Text("limited.start_blocked", empty) : "";
        start.Pressed += () => Request(new StartLimitedEventMessage { RequestId = NewId(), EventId = view.EventId });
        actions.AddChild(start);
    }

    private static string FormatInfoKey(LimitedEventView view) =>
        view.PicksPerPass > 0 || view.Format.Contains("draft", StringComparison.Ordinal) ? "limited.lobby.info_draft" : "limited.lobby.info_sealed";

    /// <summary>
    /// The host's shortcut: a bot into every empty seat, one command after the other (each waits for its answer,
    /// so the server sees the same commands as from the seat buttons).
    /// </summary>
    private void FillWithBots(LimitedEventView view)
    {
        var next = view.Seats.FirstOrDefault(seat => !seat.Occupied);
        if (next is null || _pending is not null) return;
        _fillBots = true;
        Request(new SetLimitedSeatBotMessage { RequestId = NewId(), EventId = view.EventId, Seat = next.Index, IsBot = true });
    }

    private bool _fillBots;

    /// <summary>Continues the bot fill after each confirmed seat; stops at the first refusal.</summary>
    private void ContinueFillWithBots()
    {
        if (!_fillBots) return;
        if (_session.State is not { You: { Seat: 0 }, Event: { Phase: LimitedEventPhases.Lobby } view } || view.Seats.All(seat => seat.Occupied))
        {
            _fillBots = false;
            return;
        }
        FillWithBots(view);
    }
}
