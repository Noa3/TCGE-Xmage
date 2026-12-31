// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>The way into the sideboard step from the result of a game: one more button, and the time the server gives.</summary>
public partial class MatchResultScreen
{
    /// <summary>The player wants to change the deck for the next game.</summary>
    public event Action? SideboardRequested;

    private Button? _sideboard;
    private Godot.Timer? _sideboardClock;
    private ulong _sideboardUntil;

    /// <summary>Whether the way into the step is open; for checks.</summary>
    public bool OffersSideboard => _sideboard is { Visible: true };

    /// <summary>Shows the step the server opened, or closes it once the deck is in.</summary>
    /// <param name="until">When the server goes on without an answer, in <see cref="Time.GetTicksMsec"/>.</param>
    public void ShowSideboardStep(SideboardMessage step, ulong until)
    {
        if (_again is null || !_configured) return;
        if (step.Submitted)
        {
            _sideboardClock?.Stop(); if (_sideboard is not null) _sideboard.Visible = false;
            _nextGameAgreed = true; _pending = null; SetProcess(false);
            NoticeLocalized("result.series.pending", false); UpdateButtons(); _panel.GrabFocus();
            return;
        }
        if (_sideboard is null)
        {
            _sideboard = MatchStyle.Button("sideboard.open"); _sideboard.Name = "OpenSideboard"; FrontendStyle.StyleAction(_sideboard);
            _sideboard.CustomMinimumSize = new Vector2(190, 48);
            _sideboard.Pressed += () => { if (CanRequestResultAction() && _pending is null) SideboardRequested?.Invoke(); };
            var row = _again.GetParent(); row.AddChild(_sideboard); row.MoveChild(_sideboard, _again.GetIndex() + 1);
            _sideboardClock = new Godot.Timer { Name = "SideboardClock", WaitTime = 1 }; AddChild(_sideboardClock);
            _sideboardClock.Timeout += SideboardNotice;
        }
        _sideboard.Visible = true; _sideboardUntil = until; _sideboardClock!.Start();
        SideboardNotice();
    }

    private void SideboardNotice()
    {
        if (_pending is not null) return;
        var now = Time.GetTicksMsec();
        Notice(UiLocalization.Text("sideboard.notice", SideboardEditor.Clock(now >= _sideboardUntil ? 0 : (int)((_sideboardUntil - now) / 1000))), false);
    }
}
