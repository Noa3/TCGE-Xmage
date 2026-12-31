// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Games.Magic;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The host's avatar picker: one tab per seat of the room, and below it every avatar the rules run
/// (<see cref="MagicVanguard.ImplementedCards"/>) with its printed English text and its hand and life modifiers. A click
/// on an avatar gives it to the seat whose tab is open; the first row deals that seat one at random.
/// </summary>
/// <remarks>
/// <para>
/// The draft lives in <see cref="VanguardSeatDraft"/>. Every name in the list is one the rules run, so any combination
/// is a valid choice: Confirm is never refused here (the room check, <see cref="MagicVanguard.ValidateRoom"/>, only refuses
/// names the rules do not run and a wrong seat count, neither of which the picker can produce).
/// </para>
/// <para>Not a node: it owns one <see cref="FrontendStyle.Dialog"/> window under the lobby and frees it on close.</para>
/// </remarks>
public sealed class VanguardPickerDialog
{
    private readonly Window _window;
    private readonly VanguardSeatDraft _draft;
    private readonly List<Button> _tabs = new();
    private readonly List<(CheckBox Box, VanguardCard Card, Label Modifiers)> _rows = new();
    private readonly CheckBox _random;
    private readonly Label _randomHelp, _seatHelp;
    private readonly Button _confirm;
    private bool _syncing;

    /// <summary>The confirmed draft: one entry per seat, <c>""</c> for a random seat.</summary>
    public event Action<IReadOnlyList<string>>? Confirmed;

    public bool IsOpen => GodotObject.IsInstanceValid(_window) && !_window.IsQueuedForDeletion() && _window.Visible;

    public Window Window => _window;

    public VanguardSeatDraft Draft => _draft;

    /// <summary>The seats the open draft has; the form closes the picker when the room's seat count changes.</summary>
    public int Seats => _draft.Seats;

    public VanguardPickerDialog(Control owner, IReadOnlyList<string> initial)
    {
        _draft = new VanguardSeatDraft(initial, initial.Count);
        var size = new Vector2I(980, 780);
        var (window, body) = FrontendStyle.Dialog("VanguardPicker", "vanguard.picker.window", size, 10);
        _window = window;
        owner.AddChild(window); FrontendStyle.Dim(owner, window);
        body.AddChild(FrontendStyle.Heading("vanguard.picker.title", 26));
        body.AddChild(FrontendStyle.Text("vanguard.picker.explain", 14, FrontendStyle.Sage, true));

        var tabs = new HFlowContainer { Name = "VanguardSeatTabs" };
        tabs.AddThemeConstantOverride("h_separation", 8); tabs.AddThemeConstantOverride("v_separation", 8);
        body.AddChild(tabs);
        for (var seat = 0; seat < _draft.Seats; seat++)
        {
            var tab = FrontendStyle.Chip("");
            tab.Name = "VanguardSeatTab" + seat; tab.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled; // holds a card name
            tab.CustomMinimumSize = new Vector2(200, 38);
            var index = seat;
            tab.Pressed += () =>
            {
                if (_syncing || !IsOpen) return;
                _draft.Choose(index); Sync();
            };
            tabs.AddChild(tab); _tabs.Add(tab);
        }
        _seatHelp = FrontendStyle.Text("", 14, MatchStyle.Muted, true); _seatHelp.Name = "VanguardSeatHelp";
        _seatHelp.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled; body.AddChild(_seatHelp);

        var scroll = FrontendStyle.Scroll("VanguardCards"); body.AddChild(scroll);
        var list = FrontendStyle.Column(8); list.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; scroll.AddChild(list);

        var randomEntry = FrontendStyle.Surface(10); randomEntry.Name = "VanguardRandomRow";
        FrontendStyle.Skin(randomEntry, 10, inset: true); list.AddChild(randomEntry);
        var randomRow = FrontendStyle.Row(14); randomEntry.AddChild(randomRow);
        _random = new CheckBox
        {
            Name = "VanguardRandom", Text = "vanguard.picker.random", CustomMinimumSize = new Vector2(300, 36),
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
        };
        _random.AddThemeFontSizeOverride("font_size", 16); FrontendStyle.StyleToggle(_random);
        randomRow.AddChild(_random);
        _randomHelp = FrontendStyle.Text("", 14, MatchStyle.Muted, true); _randomHelp.Name = "VanguardRandomHelp";
        _randomHelp.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; randomRow.AddChild(_randomHelp);
        _random.Toggled += _ =>
        {
            if (_syncing || !IsOpen) return;
            _draft.Assign(null); Sync();
        };

        var index2 = 0;
        foreach (var card in MagicVanguard.ImplementedCards)
        {
            var entry = FrontendStyle.Surface(10); entry.Name = "VanguardCardRow" + index2;
            FrontendStyle.Skin(entry, 10, inset: true); list.AddChild(entry);
            var row = FrontendStyle.Row(14); entry.AddChild(row);
            var box = new CheckBox
            {
                Name = "VanguardCard" + index2, Text = card.Name, CustomMinimumSize = new Vector2(300, 36),
                AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            };
            box.SetMeta("avatar", card.Name);
            box.AddThemeFontSizeOverride("font_size", 16); FrontendStyle.StyleToggle(box);
            row.AddChild(box);
            var text = FrontendStyle.Column(2); text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; row.AddChild(text);
            var modifiers = FrontendStyle.Text("", 14, MatchStyle.Gold, true); modifiers.Name = "VanguardModifiers" + index2;
            modifiers.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled; text.AddChild(modifiers);
            // Printed card text stays English, like every card name and card text on the table.
            var oracle = FrontendStyle.Text(card.OracleText, 14, MatchStyle.Text, true);
            oracle.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled; text.AddChild(oracle);
            _rows.Add((box, card, modifiers));
            var name = card.Name;
            box.Toggled += pressed =>
            {
                if (_syncing || !IsOpen) return;
                // A click on the seat's own avatar takes it back to random; any other click gives the seat this one.
                _draft.Assign(pressed ? name : null); Sync();
            };
            index2++;
        }

        var bottom = FrontendStyle.Row(10); body.AddChild(bottom);
        var allRandom = FrontendStyle.Action("vanguard.picker.all_random"); allRandom.Name = "VanguardAllRandom";
        allRandom.CustomMinimumSize = new Vector2(180, 42); bottom.AddChild(allRandom);
        bottom.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        var cancel = FrontendStyle.Action("common.cancel"); cancel.Name = "VanguardCancel"; cancel.CustomMinimumSize = new Vector2(150, 42);
        bottom.AddChild(cancel);
        _confirm = FrontendStyle.Action("vanguard.picker.confirm", true); _confirm.Name = "VanguardConfirm";
        _confirm.CustomMinimumSize = new Vector2(220, 42); bottom.AddChild(_confirm);
        allRandom.Pressed += () => { if (!IsOpen) return; _draft.Clear(); Sync(); };
        cancel.Pressed += Close;
        window.CloseRequested += Close;
        _confirm.Pressed += Confirm;

        Sync();
        window.PopupCentered(size);
        Focus();
    }

    /// <summary>Hands back every seat's entry, in seat order.</summary>
    public void Confirm()
    {
        if (!IsOpen) return;
        var selection = _draft.Selected;
        Close();
        Confirmed?.Invoke(selection);
    }

    public void Close()
    {
        if (!GodotObject.IsInstanceValid(_window) || _window.IsQueuedForDeletion()) return;
        _window.Hide(); _window.QueueFree();
    }

    public void Focus()
    {
        if (!IsOpen) return;
        _window.GrabFocus();
        var tab = _draft.Active < _tabs.Count ? _tabs[_draft.Active] : null;
        if (tab is not null && GodotObject.IsInstanceValid(tab)) tab.GrabFocus();
    }

    /// <summary>Re-words the composed texts; the plain keys switch on their own.</summary>
    public void RefreshLanguage()
    {
        if (!GodotObject.IsInstanceValid(_window) || _window.IsQueuedForDeletion()) return;
        for (var seat = 0; seat < _tabs.Count; seat++)
            _tabs[seat].Text = _draft[seat].Length > 0
                ? UiLocalization.Text("room.vanguard.detail_seat", seat + 1, _draft[seat])
                : UiLocalization.Text("room.vanguard.detail_seat_random", seat + 1);
        _seatHelp.Text = UiLocalization.Text("vanguard.picker.choosing_for", _draft.Active + 1);
        _randomHelp.Text = UiLocalization.Text("vanguard.picker.random_help", MagicVanguard.Implemented.Count);
        foreach (var (_, card, modifiers) in _rows)
            modifiers.Text = UiLocalization.Text("vanguard.picker.modifiers", VanguardPresentation.Signed(card.HandModifier),
                VanguardPresentation.Signed(card.LifeModifier), VanguardPresentation.StartingHand(card), VanguardPresentation.StartingLife(card));
    }

    private void Sync()
    {
        _syncing = true;
        try
        {
            var current = _draft[_draft.Active];
            for (var seat = 0; seat < _tabs.Count; seat++) _tabs[seat].SetPressedNoSignal(seat == _draft.Active);
            foreach (var (box, card, _) in _rows)
                if (box.ButtonPressed != (card.Name == current)) box.SetPressedNoSignal(card.Name == current);
            _random.SetPressedNoSignal(current.Length == 0);
            RefreshLanguage();
        }
        finally { _syncing = false; }
    }
}
