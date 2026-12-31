// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The result of a Limited event's match: no rematch (the event pairs the next round), and the way out leads back to
/// the event instead of out of a room the server has already moved the player out of.
/// </summary>
public partial class MatchResultScreen
{
    /// <summary>Raised when the player goes back to the event's screen.</summary>
    public event Action? EventReturnRequested;

    /// <summary>Whether the screen shows the event's way back instead of the room's.</summary>
    public bool EventReturn { get; private set; }

    public void ShowEventReturn()
    {
        if (EventReturn || _leave is null) return;
        EventReturn = true;
        _again.Visible = false;
        _leave.Pressed -= RequestLeave;
        _leave.Pressed += ReturnToEvent;
        _leave.Text = "limited.result.back";
        NoticeLocalized("limited.result.notice", false);
    }

    private void ReturnToEvent()
    {
        if (!CanRequestResultAction() || _pending is not null) return;
        EventReturnRequested?.Invoke();
    }
}
