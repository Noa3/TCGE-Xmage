// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Limited events (Magic Sealed and Draft): the list and the create form, and the event a player sits at - seats,
/// the draft table, the sealed or drafted pool with deck building, and pairings and standings while the rounds run.
/// </summary>
/// <remarks>
/// <para>
/// <b>Shows and sends.</b> The screen draws <see cref="LimitedEventSession"/> - what the server last sent - and raises
/// <see cref="CommandRequested"/> with the commands of <c>Protocol.Limited.cs</c>. A command is answered by the next
/// event state or by a refusal sentence, which the notice line shows in the player's language; nothing is decided
/// here, the deck's legality included (the module validates it on submission).
/// </para>
/// <para>
/// <b>Hidden information.</b> The only cards drawn are the reader's own pack, pool and deck; other seats appear as
/// names, the piles waiting in front of them and whether their deck is in - exactly what the server sends everybody.
/// </para>
/// <para>
/// <b>One rebuild per state.</b> Every new state (and a language change) rebuilds the visible part; the pick marks
/// and the deck being built live in <see cref="LimitedPickSelection"/> and <see cref="LimitedDeckDraft"/> and survive
/// it, so a bot's pick elsewhere at the table does not cost the player a half-built deck.
/// </para>
/// </remarks>
public partial class LimitedEventScreen : Control
{
    public event Action<ClientMessage>? CommandRequested;
    public event Action? BackRequested;
    /// <summary>Raised when the player wants to go back to the table of the match the event seated them at.</summary>
    public event Action<string>? ReturnToMatchRequested;

    /// <summary>Resolves a dealt card to the client's card definition for its tile; null when the client has none.</summary>
    public Func<LimitedCardView, CardDefinition?>? CardLookup { get; set; }

    private LimitedEventSession _session = new();
    private readonly LimitedPickSelection _picks = new();
    private readonly LimitedDeckDraft _deck = new();
    private PanelContainer _browser = null!, _form = null!, _event = null!;
    private VBoxContainer _eventList = null!, _eventBody = null!;
    private Label _eventCount = null!, _notice = null!, _formatInfo = null!;
    private LineEdit _name = null!;
    private OptionButton _format = null!, _set = null!, _seats = null!, _timer = null!;
    private FrontendToggle _private = null!;
    private Button _create = null!, _refresh = null!;
    private string? _pending;
    private ClientMessage? _pendingCommand;
    private ulong _deadline;
    private int _shownRevision = -1;
    private string? _noticeKey;
    private object[] _noticeArgs = Array.Empty<object>();
    private string? _noticeText;
    private bool _noticeError;

    /// <summary>Whether this server keeps an event out of the public list.</summary>
    public bool OffersPrivate { get; init; } = true;

    /// <summary>The session the screen shows; for checks that never connect.</summary>
    public LimitedEventSession Session => _session;

    public override void _Ready()
    {
        Name = "LimitedEventScreen";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        FrontendStyle.AddBackdrop(this);
        BuildBrowser();
        BuildForm();
        _event = FrontendStyle.Surface(20);
        _event.Name = "LimitedEventPanel";
        AddChild(_event);
        _eventBody = FrontendStyle.Column(12);
        _event.AddChild(_eventBody);
        _notice = FrontendStyle.Text("", 15, MatchStyle.Muted, true);
        _notice.Name = "LimitedNotice";
        _notice.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _reader = new LimitedCardReader(); AddChild(_reader);
        Resized += Reflow;
        _event.MinimumSizeChanged += () => CallDeferred(nameof(Reflow));
        SetProcess(true);
        Refresh();
    }

    /// <summary>Shows the session's newest state.</summary>
    public void Apply(LimitedEventSession session, string responseId = "")
    {
        _session = session;
        var answered = _pending is not null && responseId == _pending;
        if (answered)
        {
            if (_pendingCommand is SubmitLimitedDeckMessage) _deck.Accepted();
            Complete();
        }
        if (_shownRevision == session.Revision && !answered) return;
        Refresh();
        if (answered) ContinueFillWithBots();
    }

    public void Refresh()
    {
        if (!IsInsideTree()) return;
        _shownRevision = _session.Revision;
        var inEvent = _session.InEvent;
        _browser.Visible = !inEvent;
        _form.Visible = !inEvent;
        _event.Visible = inEvent;
        if (inEvent) RebuildEvent();
        else { RebuildList(); RefreshForm(); }
        // The notice belongs to whichever column is visible.
        var noticeHost = inEvent ? (Node)_eventBody : _formNoticeHost;
        if (_notice.GetParent() != noticeHost)
        {
            _notice.GetParent()?.RemoveChild(_notice);
            noticeHost.AddChild(_notice);
        }
        RefreshNotice();
        Reflow();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && IsInsideTree() && _timer is not null)
        {
            RefreshFormLanguage();
            Refresh();
        }
    }

    public override void _Process(double delta)
    {
        if (_pending is not null && Time.GetTicksMsec() >= _deadline)
        {
            Complete();
            Notice("limited.request.timeout", true);
        }
        TickPickTimer(delta);
    }

    // ------------------------------------------------------------------ commands

    private static string NewId() => Guid.NewGuid().ToString("n")[..12];

    /// <summary>Sends one command and waits for its answer; a second command waits until the first is answered.</summary>
    private bool Request(ClientMessage command)
    {
        if (_pending is not null || !IsInsideTree() || IsQueuedForDeletion()) return false;
        _pending = command.RequestId;
        _pendingCommand = command;
        _deadline = Time.GetTicksMsec() + 10000;
        Notice("limited.request.sent", false);
        RefreshPendingControls();
        CommandRequested?.Invoke(command);
        return true;
    }

    /// <summary>Sends a command that needs no answer on this screen (asking for the list or the catalogue).</summary>
    private void Ask(ClientMessage command) => CommandRequested?.Invoke(command);

    /// <summary>A refusal of the pending command: the server's sentence, already in the reader's language.</summary>
    public bool Reject(string requestId, string reason)
    {
        if (_pending is null || requestId != _pending) return false;
        _fillBots = false;
        if (_pendingCommand is LeaveLimitedEventMessage) _session.PendingLeave = null;
        Complete();
        _noticeKey = null; _noticeText = reason; _noticeError = true;
        RefreshNotice();
        return true;
    }

    /// <summary>Whether a command of this screen waits for this answer.</summary>
    public bool Awaits(string requestId) => _pending is not null && requestId == _pending;

    private void Complete()
    {
        _pending = null;
        _pendingCommand = null;
        _noticeKey = null; _noticeText = null;
        RefreshNotice();
        RefreshPendingControls();
    }

    private void Notice(string key, bool error, params object[] args)
    {
        _noticeKey = key; _noticeArgs = args; _noticeText = null; _noticeError = error;
        RefreshNotice();
    }

    private void RefreshNotice()
    {
        if (_notice is null || !IsInstanceValid(_notice)) return;
        _notice.Text = _noticeText ?? (_noticeKey is null ? "" : UiLocalization.Text(_noticeKey, _noticeArgs));
        _notice.AddThemeColorOverride("font_color", _noticeError ? MatchStyle.Danger : MatchStyle.Muted);
        _notice.Visible = _notice.Text.Length > 0;
    }

    /// <summary>The send buttons wait while a command is out, and come back with its answer.</summary>
    private void RefreshPendingControls()
    {
        if (_take is not null && IsInstanceValid(_take)) SyncPackMarks();
        if (_submit is not null && IsInstanceValid(_submit)) _submit.Disabled = _pending is not null || _deck.Count == 0;
        if (_create is not null && IsInstanceValid(_create))
            _create.Disabled = _pending is not null || _format.ItemCount == 0 || _set.ItemCount == 0;
    }

    /// <summary>Asks for the catalogue and the list; the screen does this when it opens.</summary>
    public void RequestOverview()
    {
        if (_session.Catalog is null) Ask(new RequestLimitedCatalogMessage { RequestId = NewId() });
        Ask(new ListLimitedEventsMessage { RequestId = NewId() });
    }

    // ------------------------------------------------------------------ layout

    private void Reflow()
    {
        if (Size.X <= 0 || Size.Y <= 0) return;
        var margin = Size.X < 1450 ? 24f : 36f;
        var width = Mathf.Min(Size.X - margin * 2, 1800);
        var left = (Size.X - width) / 2;
        var height = Size.Y - margin * 2;
        if (_session.InEvent)
        {
            _event.Position = new Vector2(left, margin);
            _event.Size = new Vector2(width, height);
            ReflowEvent(width);
            return;
        }
        var right = Mathf.Clamp(width * .31f, 370, 500);
        _browser.Position = new Vector2(left, margin); _browser.Size = new Vector2(width - right - 22, height);
        _form.Position = new Vector2(left + width - right, margin); _form.Size = new Vector2(right, height);
    }

    private static Label Plain(string text, int size, Color colour, bool wrap = false)
    {
        var label = FrontendStyle.Text(text, size, colour, wrap);
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        // A wrapping label measured before its container has a width asks for one line per word; a floor on its width
        // keeps the event panel from growing past the window on the first layout.
        if (wrap) label.CustomMinimumSize = new Vector2(160, 0);
        return label;
    }

    private static void Clear(Node node)
    {
        foreach (var child in node.GetChildren()) { node.RemoveChild(child); child.QueueFree(); }
    }

    // ------------------------------------------------------------------ the list

    private void BuildBrowser()
    {
        _browser = FrontendStyle.Surface(24); _browser.Name = "LimitedBrowser"; AddChild(_browser);
        var column = FrontendStyle.Column(10); _browser.AddChild(column);
        var (masthead, heading, _) = FrontendStyle.Banner("tile-decks");
        masthead.CustomMinimumSize = new Vector2(0, 118);
        column.AddChild(masthead);
        heading.AddChild(FrontendStyle.Heading("limited.title", 34, true));
        heading.AddChild(FrontendStyle.Text("limited.subtitle", 16, FrontendStyle.Sage, true));
        var navigation = FrontendStyle.Row(8); column.AddChild(navigation);
        var back = FrontendStyle.Action("limited.back"); back.Name = "LimitedBack";
        UiActionGlyphs.Apply(back, UiActionGlyph.Back);
        back.Pressed += () => BackRequested?.Invoke();
        navigation.AddChild(back);
        var state = FrontendStyle.Row(); column.AddChild(state);
        _eventCount = Plain("", 15, MatchStyle.Muted); _eventCount.SizeFlagsHorizontal = SizeFlags.ExpandFill; state.AddChild(_eventCount);
        _refresh = FrontendStyle.Action("lobby.refresh"); _refresh.Name = "LimitedRefresh";
        UiActionGlyphs.Apply(_refresh, UiActionGlyph.Refresh);
        _refresh.Pressed += () => Ask(new ListLimitedEventsMessage { RequestId = NewId() });
        state.AddChild(_refresh);
        var scroll = FrontendStyle.Scroll("LimitedEventsScroll"); column.AddChild(scroll);
        _eventList = FrontendStyle.Column(10); _eventList.Name = "LimitedEventList";
        _eventList.SizeFlagsHorizontal = SizeFlags.ExpandFill; scroll.AddChild(_eventList);
    }

    private void RebuildList()
    {
        Clear(_eventList);
        var events = _session.Events.Where(view => view.Phase == LimitedEventPhases.Lobby).ToArray();
        _eventCount.Text = UiLocalization.Text("limited.events.count", events.Length);
        if (events.Length == 0)
        {
            _eventList.AddChild(Plain(UiLocalization.Text("limited.events.empty"), 18, MatchStyle.Muted, true));
            return;
        }
        foreach (var view in events)
        {
            var panel = FrontendStyle.Surface(12); panel.Name = "LimitedEventRow";
            var row = FrontendStyle.Row(14); panel.AddChild(row);
            var accent = new ColorRect { CustomMinimumSize = new Vector2(4, 0), Color = MatchStyle.Mint, MouseFilter = MouseFilterEnum.Ignore };
            row.AddChild(accent);
            var info = FrontendStyle.Column(5); info.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(info);
            var title = Plain(view.Name, 20, MatchStyle.Text, true); info.AddChild(title);
            info.AddChild(Plain(UiLocalization.Text("limited.event.summary", FormatName(view.Format), view.SetName, view.HostSeatName), 14, MatchStyle.Muted, true));
            var occupied = view.Seats.Count(seat => seat.Occupied);
            info.AddChild(Plain(UiLocalization.Text("limited.event.seats", occupied, view.MaxPlayers)
                + (view.PickSeconds > 0 ? "  ·  " + UiLocalization.Text("limited.event.pick_timer", view.PickSeconds) : ""), 15, MatchStyle.Gold));
            var join = FrontendStyle.Action("limited.event.join"); join.Name = "LimitedJoin";
            join.SetMeta("event_id", view.EventId);
            join.CustomMinimumSize = new Vector2(140, 44); join.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            join.Disabled = occupied >= view.MaxPlayers || _pending is not null;
            var id = view.EventId;
            join.Pressed += () => Request(new JoinLimitedEventMessage { RequestId = NewId(), EventId = id });
            row.AddChild(join);
            _eventList.AddChild(panel);
        }
    }

    private static string FormatName(string format)
    {
        var key = LimitedEventLabels.FormatKey(format);
        var text = UiLocalization.Text(key);
        return text == key ? format : text;
    }
}
