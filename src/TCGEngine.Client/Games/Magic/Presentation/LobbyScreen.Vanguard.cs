// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The host's Vanguard switch and avatar picker in the create-room form (CR 902; Magic only, like Planechase).
/// </summary>
/// <remarks>
/// <para>
/// The form sends what the host chose (<c>CreateLobbyMessage.Vanguard</c>, <c>.VanguardAvatars</c>): nothing per seat
/// when every seat is dealt at random, otherwise one name per seat of the room, <c>""</c> for a random seat. The seat
/// count is the server's own (<see cref="LobbyRegistry.SeatsOf"/>), so a duel arrangement sends two entries even when
/// the seat choice says six.
/// </para>
/// <para>
/// The switch is shown only where the rules accept Vanguard (<see cref="VanguardPresentation.OfferedFor"/> asks
/// <see cref="MagicVanguard.ValidateRoom"/>): not with Commander, Two-Headed Giant, Archenemy or a Limited format, and not
/// for Momir Basic, which plays Vanguard by itself. It is remembered per format with the other room preferences.
/// </para>
/// </remarks>
public partial class LobbyScreen
{
    private Control _vanguardField = null!;
    private FrontendToggle _vanguard = null!;
    private Button _vanguardChoose = null!;
    private Label _vanguardSummary = null!;
    private IReadOnlyList<string> _vanguardAvatars = Array.Empty<string>();
    private VanguardPickerDialog? _vanguardPicker;

    /// <summary>The host's per-seat draft as edited (it is fitted to the room's seats when sent).</summary>
    internal IReadOnlyList<string> VanguardSelection => _vanguardAvatars;

    internal VanguardPickerDialog? VanguardPicker => _vanguardPicker is { } picker && picker.IsOpen ? picker : null;

    private void BuildVanguardField(VBoxContainer fields)
    {
        // A menu toggle like Planechase above it ("Vanguard: OFF"), without a heading; the explanation is the tooltip.
        var column = FrontendStyle.Column(8);
        _vanguard = FrontendStyle.Toggle("CreateVanguard", "lobby.vanguard.toggle");
        _vanguard.TooltipText = "lobby.vanguard.help";
        column.AddChild(_vanguard);
        _vanguardSummary = FrontendStyle.Text("", 14, FrontendStyle.Sage, true);
        _vanguardSummary.Name = "VanguardSelectionSummary";
        _vanguardSummary.AutoTranslateMode = AutoTranslateModeEnum.Disabled; // composed; holds card names in its tooltip
        column.AddChild(_vanguardSummary);
        _vanguardChoose = FrontendStyle.Action("lobby.vanguard.choose");
        _vanguardChoose.Name = "ChooseVanguardAvatars";
        column.AddChild(_vanguardChoose);
        _vanguardField = column;
        _vanguardField.Name = "VanguardField";
        fields.AddChild(_vanguardField);
        _vanguard.Toggled += _ => { RefreshVanguardChoice(); QueueRoomPreferencesSave(); };
        _vanguardChoose.Pressed += () => { if (CanUseLobbyButton(_vanguardChoose) && _vanguard.ButtonPressed) OpenVanguardPicker(); };
        RefreshVanguardChoice();
    }




    private bool VanguardOffered => ServerReads(TableOptionNames.Variants) && _game is { } game && IsInstanceValid(game)
        && VanguardPresentation.OfferedFor(SelectedId(game), LeaderArrangement, RoomSeats);

    private void RefreshVanguardChoice()
    {
        if (_vanguard is null || !IsInstanceValid(_vanguard)) return;
        var offered = VanguardOffered;
        _vanguardField.Visible = offered;
        _vanguard.Disabled = !offered || _pending is not null;
        var on = offered && _vanguard.ButtonPressed;
        _vanguardChoose.Visible = on; _vanguardSummary.Visible = on;
        _vanguardChoose.Disabled = !on || _pending is not null;
        // A pending creation or a table without Vanguard must not leave the picker editing a draft nobody sends; a
        // new seat count makes the open draft's seats wrong, so it closes too and reopens with the new seats.
        if (_vanguardPicker is { IsOpen: true } picker && (!on || _pending is not null || picker.Seats != RoomSeats)) picker.Close();
        RefreshVanguardLanguage();
    }

    private void RefreshVanguardLanguage()
    {
        if (_vanguardSummary is null || !IsInstanceValid(_vanguardSummary)) return;
        var seats = RoomSeats;
        var fitted = VanguardPresentation.Fit(_vanguardAvatars, seats);
        var chosen = fitted.Count(name => name.Length > 0);
        _vanguardSummary.Text = chosen == 0
            ? UiLocalization.Text("lobby.vanguard.summary_random", VanguardPresentation.Avatars.Count)
            : UiLocalization.Text("lobby.vanguard.summary_chosen", chosen, seats);
        _vanguardSummary.TooltipText = chosen == 0 ? "" : string.Join("\n", fitted.Select((name, seat) => name.Length > 0
            ? UiLocalization.Text("room.vanguard.detail_seat", seat + 1, name)
            : UiLocalization.Text("room.vanguard.detail_seat_random", seat + 1)));
        _vanguardPicker?.RefreshLanguage();
    }

    private void OpenVanguardPicker()
    {
        if (_vanguardPicker is { IsOpen: true } open) { open.Focus(); return; }
        _vanguardPicker = new VanguardPickerDialog(this, VanguardPresentation.Fit(_vanguardAvatars, RoomSeats));
        _vanguardPicker.Confirmed += selection =>
        {
            if (!IsInstanceValid(this) || !IsInsideTree() || _pending is not null || !VanguardOffered || !_vanguard.ButtonPressed) return;
            _vanguardAvatars = selection.ToArray();
            RefreshVanguardLanguage();
            QueueRoomPreferencesSave();
            if (IsInstanceValid(_vanguardChoose) && _vanguardChoose.IsVisibleInTree()) _vanguardChoose.GrabFocus();
        };
    }

    /// <summary>Restores the saved switch and per-seat draft with the other room preferences of a game.</summary>
    private void ApplyVanguardPreferences(RoomCreationPreferences saved)
    {
        _vanguard.SetPressedNoSignal(saved.Vanguard);
        _vanguardAvatars = saved.VanguardAvatars;
        RefreshVanguardChoice();
    }

    /// <summary>What <see cref="CreateRoom"/> sends: nothing at all where the switch is not offered or off.</summary>
    private (bool On, IReadOnlyList<string> Avatars) VanguardRequest() =>
        VanguardOffered && _vanguard.ButtonPressed ? (true, VanguardPresentation.Request(_vanguardAvatars, RoomSeats))
            : (false, Array.Empty<string>());
}
