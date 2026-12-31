// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The sideboard step between two games of a match: the deck on the left, the sideboard on the right, one press moves a
/// copy to the other side. The server gives the cards and the time and checks the deck; this screen moves and sends.
/// </summary>
public partial class SideboardEditor : Control
{
    public event Action<SubmitSideboardMessage>? SubmitRequested;
    public event Action? Closed;

    private readonly SideboardMessage _step;
    private readonly ulong _until;
    private readonly Func<LimitedCardView, CardDefinition?>? _lookup;
    private readonly LimitedDeckDraft _deck = new();
    private readonly Dictionary<string, (LimitedCardFace Main, LimitedCardFace Side)> _faces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Label> _landCounts = new(StringComparer.Ordinal);
    private Label _mainCount = null!, _sideCount = null!, _time = null!, _notice = null!;
    private Button _confirm = null!, _reset = null!, _back = null!;
    private PanelContainer _panel = null!;
    private string? _pending;
    private int _shownSeconds = -1;

    public SideboardEditor(SideboardMessage step, ulong until, Func<LimitedCardView, CardDefinition?>? lookup)
    {
        Name = "SideboardEditor"; _step = step; _until = until; _lookup = lookup;
        LoadStep();
    }

    /// <summary>The deck as it stands in the editor; for checks.</summary>
    public LimitedDeckDraft Draft => _deck;

    /// <summary>One name's face on a side; for checks and tours.</summary>
    public LimitedCardFace? FaceOf(string name, bool main) => _faces.TryGetValue(name, out var pair) ? main ? pair.Main : pair.Side : null;

    private void LoadStep()
    {
        _deck.Accepted();
        _deck.Sync(new LimitedSeatPrivateView { Pool = _step.Cards, MainDeck = _step.MainDeck, BasicLands = _step.BasicLands }, _step.MinimumDeckSize);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); ZIndex = FrontendStyle.DialogLayer; // above the result it is opened from
        MouseFilter = MouseFilterEnum.Stop;
        var veil = new ColorRect { Name = "Veil", Color = new Color(UiLook.Now.ModalVeil) { A = .78f }, MouseFilter = MouseFilterEnum.Stop };
        veil.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); AddChild(veil);
        _panel = FrontendStyle.Surface(22, featured: true); _panel.Name = "SideboardPanel"; AddChild(_panel);
        var column = FrontendStyle.Column(12); _panel.AddChild(column);
        var reader = new LimitedCardReader();

        var head = FrontendStyle.Row(16); column.AddChild(head);
        var titles = FrontendStyle.Column(2); titles.SizeFlagsHorizontal = SizeFlags.ExpandFill; head.AddChild(titles);
        titles.AddChild(FrontendStyle.Heading("sideboard.title", 30));
        titles.AddChild(FrontendStyle.Text("sideboard.help", 15, FrontendStyle.Sage, true));
        _time = Plain("", 24, FrontendStyle.Brass); _time.Name = "SideboardTime"; _time.SizeFlagsVertical = SizeFlags.ShrinkCenter; head.AddChild(_time);

        var sides = FrontendStyle.Row(20); sides.SizeFlagsVertical = SizeFlags.ExpandFill; column.AddChild(sides);
        var mainFlow = Side(sides, "SideboardMain", 2.1f, out _mainCount);
        var sideFlow = Side(sides, "SideboardSide", 1, out _sideCount);
        foreach (var group in _deck.Groups())
        {
            var card = group.Card; var name = card.Name;
            var definition = _lookup?.Invoke(card) ?? LimitedCardFace.Plain(card);
            var inMain = new LimitedCardFace(card, definition, .56f); var inSide = new LimitedCardFace(card, definition, .56f);
            inMain.Pressed += () => Move(name, false); inSide.Pressed += () => Move(name, true);
            reader.Watch(inMain); reader.Watch(inSide);
            mainFlow.AddChild(inMain); sideFlow.AddChild(inSide); _faces[name] = (inMain, inSide);
        }
        if (_step.AddBasicLands) column.AddChild(Lands());

        _notice = Plain("", 15, MatchStyle.Danger); _notice.Name = "SideboardNotice"; _notice.AutowrapMode = TextServer.AutowrapMode.WordSmart; column.AddChild(_notice);
        var actions = FrontendStyle.Row(12); column.AddChild(actions);
        _back = FrontendStyle.Action("sideboard.back"); _back.Name = "SideboardBack"; actions.AddChild(_back);
        _back.Pressed += () => Closed?.Invoke(); BackKey.Leaves(_back, BackKey.Dialog);
        _reset = FrontendStyle.Action("sideboard.reset"); _reset.Name = "SideboardReset"; actions.AddChild(_reset);
        _reset.Pressed += () => { LoadStep(); Refresh(); };
        actions.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _confirm = FrontendStyle.Action("sideboard.confirm", true); _confirm.Name = "SideboardConfirm"; _confirm.CustomMinimumSize = new Vector2(320, 52);
        _confirm.Pressed += Submit; actions.AddChild(_confirm);
        AddChild(reader);
        Resized += Reflow; Reflow(); Refresh(); Tick();
        _confirm.GrabFocus();
    }

    private static Label Plain(string text, int size, Color colour)
    {
        var label = FrontendStyle.Text(text, size, colour); label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        return label;
    }

    private static HFlowContainer Side(HBoxContainer row, string name, float share, out Label count)
    {
        var column = FrontendStyle.Column(8); column.SizeFlagsHorizontal = SizeFlags.ExpandFill; column.SizeFlagsStretchRatio = share; row.AddChild(column);
        count = Plain("", 18, MatchStyle.Text); count.Name = name + "Count"; column.AddChild(count);
        var scroll = FrontendStyle.Scroll(name + "Scroll"); column.AddChild(scroll);
        var flow = LimitedEventScreen.FaceFlow(name); scroll.AddChild(flow);
        return flow;
    }

    private Control Lands()
    {
        var flow = new HFlowContainer { Name = "SideboardLands" }; flow.AddThemeConstantOverride("h_separation", 22);
        foreach (var land in LimitedDeckDraft.BasicLandNames)
        {
            var line = FrontendStyle.Row(6); line.Name = "SideboardLand_" + land; flow.AddChild(line);
            line.AddChild(Plain(UiLocalization.Text(LandKey(land)), 15, MatchStyle.Text));
            var minus = DeckCardTile.StepButton("−", 30); minus.Name = "Minus"; var plus = DeckCardTile.StepButton("+", 30); plus.Name = "Plus";
            var count = Plain("0", 16, FrontendStyle.Brass); count.CustomMinimumSize = new Vector2(30, 0); count.HorizontalAlignment = HorizontalAlignment.Center;
            minus.Pressed += () => { if (_pending is null && _deck.Step(land, -1)) Refresh(); };
            plus.Pressed += () => { if (_pending is null && _deck.Step(land, 1)) Refresh(); };
            line.AddChild(minus); line.AddChild(count); line.AddChild(plus); _landCounts[land] = count;
        }
        return flow;
    }

    private static string LandKey(string land) => land switch
    {
        "Plains" => "limited.basic.plains", "Island" => "limited.basic.island", "Swamp" => "limited.basic.swamp",
        "Mountain" => "limited.basic.mountain", _ => "limited.basic.forest",
    };

    private void Move(string name, bool intoDeck)
    {
        if (_pending is not null) return;
        if (intoDeck ? _deck.AddCopy(name) : _deck.RemoveCopy(name)) Refresh();
    }

    private void Refresh()
    {
        var side = 0;
        foreach (var (name, (inMain, inSide)) in _faces)
        {
            int held = _deck.CopiesInMain(name), rest = _deck.CopiesAvailable(name) - held; side += rest;
            // The keyboard follows the card when its last copy leaves a side.
            var follow = held == 0 && inMain.HasFocus() ? inSide : rest == 0 && inSide.HasFocus() ? inMain : null;
            inMain.Visible = held > 0; inSide.Visible = rest > 0;
            inMain.SetBadge(FormattableString.Invariant($"\u00d7{held}")); inSide.SetBadge(FormattableString.Invariant($"\u00d7{rest}"));
            follow?.GrabFocus();
        }
        foreach (var (land, label) in _landCounts) label.Text = _deck.Basics[land].ToString(System.Globalization.CultureInfo.InvariantCulture);
        var before = _step.MainDeck.Count + _step.BasicLands.Values.Sum();
        _mainCount.Text = UiLocalization.Text("sideboard.deck", _deck.Count, before);
        _mainCount.AddThemeColorOverride("font_color", _deck.Count < Math.Max(_step.MinimumDeckSize, 1) ? MatchStyle.Danger : _deck.Count == before ? MatchStyle.Text : MatchStyle.Gold);
        _sideCount.Text = UiLocalization.Text("sideboard.side", side);
        _confirm.Disabled = _pending is not null || _deck.Count == 0; _reset.Disabled = _pending is not null || !_deck.Edited;
    }

    private void Submit()
    {
        if (_pending is not null || _deck.Count == 0) return;
        _pending = Guid.NewGuid().ToString("N"); _notice.Text = ""; Refresh();
        SubmitRequested?.Invoke(new SubmitSideboardMessage
        {
            RequestId = _pending, LobbyId = _step.LobbyId,
            MainDeck = _step.Cards.Where(card => _deck.InMain(card.CardId)).Select(card => card.CardId).ToArray(),
            BasicLands = _deck.Basics.Where(pair => pair.Value > 0).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
        });
    }

    public bool Awaits(string requestId) => _pending is not null && requestId == _pending;

    /// <summary>The server did not take the deck: its sentence, in the player's language, and the editor is free again.</summary>
    public void Reject(string reason) { _pending = null; _notice.Text = reason; Refresh(); }

    public override void _Process(double delta) => Tick();

    private void Tick()
    {
        var now = Time.GetTicksMsec(); var seconds = now >= _until ? 0 : (int)((_until - now + 999) / 1000);
        if (seconds == _shownSeconds) return;
        _shownSeconds = seconds;
        _time.Text = Clock(seconds);
        _time.AddThemeColorOverride("font_color", seconds <= 20 ? MatchStyle.Danger : FrontendStyle.Brass);
    }

    internal static string Clock(int seconds) => FormattableString.Invariant($"{seconds / 60}:{seconds % 60:00}");

    private void Reflow()
    {
        var margin = Size.X < 1450 ? 18f : 40f;
        // Anchored, not sized: the wrapped texts ask for a great height until they have a width, and a size that was set
        // while they did stays that high, which put the buttons below the edge of the window.
        _panel.SetAnchorsPreset(LayoutPreset.FullRect);
        _panel.OffsetLeft = margin; _panel.OffsetTop = margin; _panel.OffsetRight = -margin; _panel.OffsetBottom = -margin;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _confirm is not null && IsInsideTree()) Refresh();
    }
}
