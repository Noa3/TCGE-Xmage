// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

/// <summary>The length of the match and each player's clock, for a table whose server says them.</summary>
public partial class RoomScreen
{
    private Label _matchTerms = null!;
    private Button _cardBacks = null!;

    private void CreateMatchTermsFeedback(VBoxContainer parent)
    {
        _matchTerms = Wrapped("", 16, MatchStyle.Muted);
        _matchTerms.Name = "RoomMatchTerms"; _matchTerms.AutoTranslateMode = AutoTranslateModeEnum.Disabled; _matchTerms.Visible = false;
        parent.AddChild(_matchTerms);
    }

    private void RefreshMatchTermsFeedback()
    {
        if (_matchTerms is null) return;
        _matchTerms.Text = MatchTerms.Of(_room);
        _matchTerms.Visible = _matchTerms.Text.Length > 0;
    }
}
