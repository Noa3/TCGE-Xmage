// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The host's Planechase switch and plane picker in the create-room form (Magic only, like the mulligan rule).
/// </summary>
/// <remarks>
/// The form only sends what the host chose (<c>CreateLobbyMessage.Planechase</c>, <c>.PlanechasePlanes</c>); the
/// server refuses a selection the rules do not accept, and that refusal reaches the host as any other refusal.
/// The picker checks a selection with the rules' own <see cref="MagicPlanechase.ValidateSelection"/>, so the
/// host sees the same sentence before sending.
/// </remarks>
public partial class LobbyScreen
{
    private Control _planechaseField = null!;
    private FrontendToggle _planechase = null!;
    private Button _planechaseChoose = null!;
    private Label _planechaseSummary = null!;
    private IReadOnlyList<string> _planechasePlanes = Array.Empty<string>();
    private PlanechasePickerDialog? _planechasePicker;

    /// <summary>The selection the form would send now; empty is the automatic planar decks.</summary>
    internal IReadOnlyList<string> PlanechaseSelection => _planechasePlanes;

    internal PlanechasePickerDialog? PlanechasePicker => _planechasePicker is { } picker && picker.IsOpen ? picker : null;

    private void BuildPlanechaseField(VBoxContainer fields)
    {
        // The same menu toggle as the opening-hand assist above it ("Planechase: OFF"), with no heading of its own; the
        // explanation is the tooltip. The column keeps the switch, its summary and the picker button together.
        var column = FrontendStyle.Column(8);
        _planechase = FrontendStyle.Toggle("CreatePlanechase", "lobby.planechase.toggle");
        _planechase.TooltipText = "lobby.planechase.help";
        column.AddChild(_planechase);
        _planechaseSummary = FrontendStyle.Text("", 14, FrontendStyle.Sage, true);
        _planechaseSummary.Name = "PlanechaseSelectionSummary";
        column.AddChild(_planechaseSummary);
        _planechaseChoose = FrontendStyle.Action("lobby.planechase.choose");
        _planechaseChoose.Name = "ChoosePlanechasePlanes";
        column.AddChild(_planechaseChoose);
        _planechaseField = column;
        _planechaseField.Name = "PlanechaseField";
        fields.AddChild(_planechaseField);
        _planechase.Toggled += _ => { RefreshPlanechaseChoice(); QueueRoomPreferencesSave(); };
        _planechaseChoose.Pressed += () => { if (CanUseLobbyButton(_planechaseChoose) && _planechase.ButtonPressed) OpenPlanechasePicker(); };
        RefreshPlanechaseChoice();
    }

    private bool PlanechaseOffered => ServerReads(TableOptionNames.Variants) && PlanechasePresentation.OfferedFor(SelectedId(_game), SelectedSeats);

    /// <summary>
    /// Whether the room the form would create shares team turns (Two-Headed Giant, the Archenemy team setup), so that only
    /// the team planes may be chosen (CR 901.12c). The rules' own question, asked with the server's seat count.
    /// </summary>
    internal bool PlanechaseSharesTeamTurns => _game is { } game && IsInstanceValid(game)
        && MagicPlanechase.SharesTeamTurns(SelectedId(game), RoomSeats);


    private void RefreshPlanechaseChoice()
    {
        if (_planechase is null || !IsInstanceValid(_planechase)) return;
        var offered = PlanechaseOffered;
        _planechaseField.Visible = offered;
        _planechase.Disabled = !offered || _pending is not null;
        var on = offered && _planechase.ButtonPressed;
        _planechaseChoose.Visible = on; _planechaseSummary.Visible = on;
        _planechaseChoose.Disabled = !on || _pending is not null;
        // A pending creation or a table without planes must not leave the picker editing a draft nobody sends; a table
        // that starts or stops sharing team turns offers other planes, so an open picker closes and reopens with them.
        if ((!on || _pending is not null || _planechasePicker?.SharedTeamTurns != PlanechaseSharesTeamTurns)
            && _planechasePicker is { IsOpen: true } picker) picker.Close();
        RefreshPlanechaseLanguage();
    }

    private void RefreshPlanechaseLanguage()
    {
        if (_planechaseSummary is null || !IsInstanceValid(_planechaseSummary)) return;
        _planechaseSummary.Text = _planechasePlanes.Count == 0
            ? UiLocalization.Text("lobby.planechase.summary_automatic", MagicPlanechase.AutomaticDeckSize, MagicPlanechase.MaximumPhenomena)
            : UiLocalization.Text("lobby.planechase.summary_chosen", _planechasePlanes.Count);
        _planechaseSummary.TooltipText = _planechasePlanes.Count == 0 ? "" : string.Join("\n", _planechasePlanes);
        // A host's selection made for another table may hold planes a team table cannot play: the rules' sentence says
        // which, before the server refuses the room with the same sentence.
        var problem = MagicPlanechase.ValidateSelection(_planechasePlanes, PlanechaseSharesTeamTurns);
        if (problem is not null) _planechaseSummary.Text += "\n" + ServerTextLocalization.Localize(problem);
        _planechaseSummary.Modulate = problem is null ? Colors.White : MatchStyle.Danger;
        _planechasePicker?.RefreshLanguage();
    }

    private void OpenPlanechasePicker()
    {
        if (_planechasePicker is { IsOpen: true } open) { open.Focus(); return; }
        _planechasePicker = new PlanechasePickerDialog(this, _planechasePlanes, PlanechaseSharesTeamTurns);
        _planechasePicker.Confirmed += selection =>
        {
            if (!IsInstanceValid(this) || !IsInsideTree() || _pending is not null || !PlanechaseOffered || !_planechase.ButtonPressed) return;
            _planechasePlanes = selection;
            RefreshPlanechaseLanguage();
            QueueRoomPreferencesSave();
            if (IsInstanceValid(_planechaseChoose) && _planechaseChoose.IsVisibleInTree()) _planechaseChoose.GrabFocus();
        };
    }

    /// <summary>Restores the saved switch and selection with the other room preferences of a game.</summary>
    private void ApplyPlanechasePreferences(RoomCreationPreferences saved)
    {
        _planechase.SetPressedNoSignal(saved.Planechase);
        _planechasePlanes = saved.PlanechasePlanes;
        RefreshPlanechaseChoice();
    }

    /// <summary>What <see cref="CreateRoom"/> sends: nothing at all for a game other than Magic.</summary>
    private (bool On, IReadOnlyList<string> Planes) PlanechaseRequest() =>
        PlanechaseOffered && _planechase.ButtonPressed ? (true, _planechasePlanes.ToArray()) : (false, Array.Empty<string>());
}
