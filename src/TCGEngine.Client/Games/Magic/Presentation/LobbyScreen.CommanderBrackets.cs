// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;

namespace TCGEngine.Client.Presentation;

public partial class LobbyScreen
{
    private sealed partial class RoomRow
    {
        private readonly Label _commanderBracketSummary = FrontendStyle.Text("", 14, MatchStyle.Muted, true);

        partial void AddGameNotes(VBoxContainer parent)
        {
            _commanderBracketSummary.Name = "RoomBracketSummary";
            _commanderBracketSummary.MouseFilter = Control.MouseFilterEnum.Pass;
            parent.AddChild(_commanderBracketSummary);
        }

        partial void RefreshGameNotes()
        {
            var text = CommanderBracketPresentation.Roster(Room);
            _commanderBracketSummary.Visible = text.Length > 0;
            _commanderBracketSummary.Text = text;
            _commanderBracketSummary.TooltipText = text.Length == 0 ? "" : text + "\n\n" + UiLocalization.Text("commander_bracket.help");
        }

        partial void AddGameVariants(ref string format)
        {
            if (Room.Planechase) format += "  ·  " + UiLocalization.Text("lobby.room.planechase");
            if (Room.Vanguard) format += "  ·  " + UiLocalization.Text("lobby.room.vanguard");
        }
    }
}
