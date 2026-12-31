// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Tells everyone in the room - seated players and spectators - that the room plays Vanguard, and whether every
/// avatar is dealt at random or which avatar the host gave each seat (<c>LobbyView.Vanguard</c>, <c>.VanguardAvatars</c>).
/// </summary>
/// <remarks>
/// The same quiet button as the Planechase line: its tooltip carries the detail for a pointer, and pressing it unfolds
/// the same detail below it for a keyboard or a touch screen. Momir Basic plays Vanguard by its format, not by the
/// switch, so its room shows no line (its format name already says it).
/// </remarks>
public partial class RoomScreen
{
    private Button _vanguardInfo = null!;
    private Label _vanguardDetails = null!;

    private void CreateVanguardFeedback(VBoxContainer parent)
    {
        _vanguardInfo = new Button { Name = "RoomVanguard", Alignment = HorizontalAlignment.Left, Visible = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, ToggleMode = true, CustomMinimumSize = new Vector2(0, 38),
            MouseDefaultCursorShape = CursorShape.PointingHand };
        FrontendStyle.StyleQuiet(_vanguardInfo);
        _vanguardInfo.AddThemeColorOverride("font_color", MatchStyle.Gold);
        _vanguardInfo.AddThemeColorOverride("font_focus_color", MatchStyle.Gold);
        parent.AddChild(_vanguardInfo);
        _vanguardDetails = Wrapped("", 14, MatchStyle.Muted);
        _vanguardDetails.Name = "RoomVanguardDetails"; _vanguardDetails.Visible = false;
        _vanguardDetails.AutoTranslateMode = AutoTranslateModeEnum.Disabled; // holds card names
        parent.AddChild(_vanguardDetails);
        _vanguardInfo.Toggled += open => { if (IsInstanceValid(_vanguardDetails)) _vanguardDetails.Visible = open && _vanguardInfo.Visible; };
    }

    private void RefreshVanguardFeedback()
    {
        if (!IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion() || _vanguardInfo is null) return;
        var on = _room.Vanguard;
        _vanguardInfo.Visible = on;
        if (!on)
        {
            _vanguardInfo.Text = ""; _vanguardInfo.TooltipText = ""; _vanguardInfo.SetPressedNoSignal(false);
            _vanguardDetails.Text = ""; _vanguardDetails.Visible = false; return;
        }
        var avatars = _room.VanguardAvatars;
        var chosen = avatars.Any(name => !string.IsNullOrEmpty(name));
        _vanguardInfo.Text = UiLocalization.Text(chosen ? "room.vanguard.summary_chosen" : "room.vanguard.summary_random");
        // Card names and the printed modifiers stay as printed; the sentence around them is the reader's.
        var detail = !chosen
            ? UiLocalization.Text("room.vanguard.detail_random", VanguardPresentation.Avatars.Count)
            : string.Join("\n", avatars.Select((name, seat) => VanguardPresentation.Find(name) is { } card
                ? UiLocalization.Text("room.vanguard.detail_seat_card", seat + 1, card.Name,
                    VanguardPresentation.Signed(card.HandModifier), VanguardPresentation.Signed(card.LifeModifier))
                : UiLocalization.Text("room.vanguard.detail_seat_random", seat + 1)));
        _vanguardInfo.TooltipText = detail;
        _vanguardDetails.Text = detail;
        _vanguardDetails.Visible = _vanguardInfo.ButtonPressed;
    }
}
