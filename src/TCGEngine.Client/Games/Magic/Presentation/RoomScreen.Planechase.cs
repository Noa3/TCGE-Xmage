// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using Godot;
using TCGEngine.Client.Localization;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Tells everyone in the room - seated players and spectators - that the room plays Planechase, and whether
/// the planar decks are automatic or which planes the host chose (<c>LobbyView.Planechase</c>, <c>.PlanechasePlanes</c>).
/// </summary>
/// <remarks>
/// The line is a quiet button so that the keyboard reaches it too: its tooltip carries the detail for a
/// pointer, and pressing it unfolds the same detail below it for a keyboard or a touch screen.
/// </remarks>
public partial class RoomScreen
{
    private Button _planechaseInfo = null!;
    private Label _planechaseDetails = null!;

    private void CreatePlanechaseFeedback(VBoxContainer parent)
    {
        _planechaseInfo = new Button { Name = "RoomPlanechase", Alignment = HorizontalAlignment.Left, Visible = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, ToggleMode = true, CustomMinimumSize = new Vector2(0, 38),
            MouseDefaultCursorShape = CursorShape.PointingHand };
        FrontendStyle.StyleQuiet(_planechaseInfo);
        _planechaseInfo.AddThemeColorOverride("font_color", MatchStyle.Gold);
        _planechaseInfo.AddThemeColorOverride("font_focus_color", MatchStyle.Gold);
        parent.AddChild(_planechaseInfo);
        _planechaseDetails = Wrapped("", 14, MatchStyle.Muted);
        _planechaseDetails.Name = "RoomPlanechaseDetails"; _planechaseDetails.Visible = false;
        _planechaseDetails.AutoTranslateMode = AutoTranslateModeEnum.Disabled; // holds card names
        parent.AddChild(_planechaseDetails);
        _planechaseInfo.Toggled += open => { if (IsInstanceValid(_planechaseDetails)) _planechaseDetails.Visible = open && _planechaseInfo.Visible; };
    }

    private void RefreshPlanechaseFeedback()
    {
        if (!IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion() || _planechaseInfo is null) return;
        var on = _room.Planechase;
        _planechaseInfo.Visible = on;
        if (!on)
        {
            _planechaseInfo.Text = ""; _planechaseInfo.TooltipText = ""; _planechaseInfo.SetPressedNoSignal(false);
            _planechaseDetails.Text = ""; _planechaseDetails.Visible = false; return;
        }
        var planes = _room.PlanechasePlanes;
        _planechaseInfo.Text = planes.Count == 0 ? UiLocalization.Text("room.planechase.summary_automatic")
            : UiLocalization.Text("room.planechase.summary_chosen", planes.Count);
        // Card names stay English; the sentence around them is the reader's.
        var detail = planes.Count == 0
            ? UiLocalization.Text("room.planechase.detail_automatic", MagicPlanechase.AutomaticDeckSize, MagicPlanechase.MaximumPhenomena)
            : UiLocalization.Text("room.planechase.detail_chosen") + "\n" + string.Join("\n", planes.Select(name => "• " + name));
        _planechaseInfo.TooltipText = detail;
        _planechaseDetails.Text = detail;
        _planechaseDetails.Visible = _planechaseInfo.ButtonPressed;
    }
}
