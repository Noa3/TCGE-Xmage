// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Games.Magic;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The host's plane picker: every plane and phenomenon the rules can run, with its printed English text, a
/// check box each, and the automatic planar decks as the default.
/// </summary>
/// <remarks>
/// <para>
/// The draft lives in <see cref="PlanechaseSelectionDraft"/>; whether it is a planar deck is the rules' own
/// sentence (<see cref="MagicPlanechase.ValidateSelection"/>), shown through the server-text catalogue like
/// every other rules sentence. Confirm stays disabled while that sentence exists, so the dialog never hands
/// back a selection the server would refuse for CR 901.3.
/// </para>
/// <para>
/// Not a node: it owns one <see cref="FrontendStyle.Dialog"/> window under the lobby and frees it on close.
/// </para>
/// </remarks>
public sealed class PlanechasePickerDialog
{
    private readonly Window _window;
    private readonly PlanechaseSelectionDraft _draft;
    private readonly List<(CheckBox Box, PlanechaseCard Card)> _rows = new();
    private readonly Button _automatic, _confirm;
    private readonly Label _automaticHelp, _count, _problem, _teamNote;
    private bool _syncing;

    /// <summary>The confirmed selection in catalogue order; empty is the automatic planar decks.</summary>
    public event Action<IReadOnlyList<string>>? Confirmed;

    public bool IsOpen => GodotObject.IsInstanceValid(_window) && !_window.IsQueuedForDeletion() && _window.Visible;

    public Window Window => _window;

    public PlanechaseSelectionDraft Draft => _draft;

    /// <summary>Whether the picker lists only the planes a table with shared team turns can play.</summary>
    public bool SharedTeamTurns => _draft.SharedTeamTurns;

    /// <param name="sharedTeamTurns">
    /// Whether the table shares team turns: the list then holds only the cards that can be played there
    /// (<see cref="MagicPlanechase.ImplementedWithSharedTeamTurns"/>) and a line says why.
    /// </param>
    public PlanechasePickerDialog(Control owner, IEnumerable<string> initial, bool sharedTeamTurns = false)
    {
        _draft = new PlanechaseSelectionDraft(initial, sharedTeamTurns);
        var size = new Vector2I(980, 780);
        var (window, body) = FrontendStyle.Dialog("PlanechasePicker", "planechase.picker.window", size, 10);
        _window = window;
        owner.AddChild(window); FrontendStyle.Dim(owner, window);
        body.AddChild(FrontendStyle.Heading("planechase.picker.title", 26));
        body.AddChild(FrontendStyle.Text("planechase.picker.explain", 14, FrontendStyle.Sage, true));
        _teamNote = FrontendStyle.Text("", 14, MatchStyle.Gold, true); _teamNote.Name = "PlanechaseTeamNote";
        _teamNote.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled; _teamNote.Visible = sharedTeamTurns;
        body.AddChild(_teamNote);

        var automaticRow = FrontendStyle.Row(12); body.AddChild(automaticRow);
        _automatic = FrontendStyle.Chip("planechase.picker.automatic");
        _automatic.Name = "PlanechaseAutomatic"; _automatic.CustomMinimumSize = new Vector2(220, 38);
        automaticRow.AddChild(_automatic);
        _automaticHelp = FrontendStyle.Text("", 14, MatchStyle.Muted, true);
        _automaticHelp.Name = "PlanechaseAutomaticHelp";
        _automaticHelp.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; _automaticHelp.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        automaticRow.AddChild(_automaticHelp);
        _automatic.Pressed += () =>
        {
            if (_syncing || !IsOpen) return;
            _draft.Clear(); Sync();
        };

        var scroll = FrontendStyle.Scroll("PlanechaseCards"); body.AddChild(scroll);
        var list = FrontendStyle.Column(8); list.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; scroll.AddChild(list);
        var index = 0;
        foreach (var card in MagicPlanechase.ImplementedCards.Where(card => _draft.Offered.Contains(card.Name, StringComparer.Ordinal)))
        {
            var entry = FrontendStyle.Surface(10); entry.Name = "PlanechaseCardRow" + index;
            FrontendStyle.Skin(entry, 10, inset: true);
            list.AddChild(entry);
            var row = FrontendStyle.Row(14); entry.AddChild(row);
            var box = new CheckBox
            {
                Name = "PlanechaseCard" + index, Text = card.Name, CustomMinimumSize = new Vector2(300, 36),
                AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            };
            box.SetMeta("plane", card.Name);
            box.AddThemeFontSizeOverride("font_size", 16);
            FrontendStyle.StyleToggle(box);
            row.AddChild(box);
            var text = FrontendStyle.Column(2); text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; row.AddChild(text);
            // Printed card text stays English, like every card name and card text on the table.
            var type = FrontendStyle.Text(card.TypeLine, 14, card.IsPhenomenon ? MatchStyle.Gold : FrontendStyle.Brass, true);
            type.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled; text.AddChild(type);
            var oracle = FrontendStyle.Text(card.OracleText, 14, MatchStyle.Text, true);
            oracle.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled; text.AddChild(oracle);
            _rows.Add((box, card));
            box.Toggled += pressed =>
            {
                if (_syncing || !IsOpen) return;
                _draft.Set(card.Name, pressed); Sync();
            };
            index++;
        }

        _count = FrontendStyle.Text("", 15, MatchStyle.Text, true); _count.Name = "PlanechaseSelectionCount";
        _count.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled; body.AddChild(_count);
        _problem = FrontendStyle.Text("", 15, MatchStyle.Danger, true); _problem.Name = "PlanechaseSelectionProblem";
        _problem.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled; body.AddChild(_problem);

        var bottom = FrontendStyle.Row(10); body.AddChild(bottom);
        bottom.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        var cancel = FrontendStyle.Action("common.cancel"); cancel.Name = "PlanechaseCancel"; cancel.CustomMinimumSize = new Vector2(150, 42);
        bottom.AddChild(cancel);
        _confirm = FrontendStyle.Action("planechase.picker.confirm", true); _confirm.Name = "PlanechaseConfirm";
        _confirm.CustomMinimumSize = new Vector2(220, 42); bottom.AddChild(_confirm);
        cancel.Pressed += Close;
        window.CloseRequested += Close;
        _confirm.Pressed += Confirm;

        Sync();
        window.PopupCentered(size);
        Focus();
    }

    /// <summary>Hands back the draft when the rules accept it; an invalid selection is never handed back.</summary>
    public void Confirm()
    {
        if (!IsOpen || _confirm.Disabled || !_draft.CanConfirm) return;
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
        var first = _rows.FirstOrDefault(row => row.Box.ButtonPressed).Box ?? _automatic;
        if (GodotObject.IsInstanceValid(first)) first.GrabFocus();
    }

    /// <summary>Re-words the composed texts; the plain keys switch on their own.</summary>
    public void RefreshLanguage()
    {
        if (!GodotObject.IsInstanceValid(_window) || _window.IsQueuedForDeletion()) return;
        _teamNote.Text = UiLocalization.Text("planechase.picker.team_note", _draft.Offered.Count, MagicPlanechase.Implemented.Count);
        _automaticHelp.Text = UiLocalization.Text("planechase.picker.automatic_help",
            MagicPlanechase.AutomaticDeckSize, MagicPlanechase.MaximumPhenomena);
        _count.Text = UiLocalization.Text("planechase.picker.count", _draft.Count, _draft.Phenomena,
            MagicPlanechase.MinimumDeckSize, MagicPlanechase.MaximumPhenomena);
        // The rules' sentence (CR 901.3), translated by its English template like any server refusal.
        _problem.Text = _draft.Problem is { } problem ? ServerTextLocalization.Localize(problem) : "";
        _problem.Visible = _problem.Text.Length > 0;
    }

    private void Sync()
    {
        _syncing = true;
        try
        {
            foreach (var (box, card) in _rows)
                if (box.ButtonPressed != _draft.Contains(card.Name)) box.SetPressedNoSignal(_draft.Contains(card.Name));
            _automatic.SetPressedNoSignal(_draft.Automatic);
            _confirm.Disabled = !_draft.CanConfirm;
            RefreshLanguage();
        }
        finally { _syncing = false; }
    }
}
