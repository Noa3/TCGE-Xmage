// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Presentation;
using TCGEngine.Client.Updates;

namespace TCGEngine.Client;

/// <summary>A newer version of the game: the question for it at the start, its window, and the change to it.</summary>
public partial class App
{
    private Window? _updateWindow;
    private bool _updatesStarted, _updateShown;
    private ulong _updatesSince;
    private static bool IsPlayCheck => PlayCheckArg("play-check") is not null;

    /// <summary>Once, when the menu stands for the first time.</summary>
    private void StartUpdates()
    {
        if (_updatesStarted || AppUpdates.Service is not { } service || IsVisualCheck) return;
        _updatesStarted = true; _updatesSince = Time.GetTicksMsec();
        AppUpdates.TidyUp();
        if (AppUpdates.LastResult == false) service.Failed(UpdateProblem.NotReplaced);
        else if (ClientPreferences.Load().SearchUpdates && !IsPlayCheck) _ = service.CheckAsync();
    }

    /// <summary>
    /// A version that was not seen yet opens its window by itself, once, in the first moments of the menu. Later the player is
    /// doing something, and only the button tells of it.
    /// </summary>
    private void OfferUpdate()
    {
        if (_updateShown || !_updatesStarted || IsPlayCheck || AppUpdates.Service is not { } service) return;
        if (Time.GetTicksMsec() - _updatesSince > 10_000) { _updateShown = true; return; }
        var failed = AppUpdates.LastResult == false;
        if (!failed && service.Status is not { Phase: UpdatePhase.Offered, Offer: not null } || !MenuIsFree()) return;
        _updateShown = true;
        if (!failed && ClientPreferences.Load().UpdateSeen == service.Status.Offer!.Version.ToString(3)) return;
        OpenUpdates();
    }

    private void OpenUpdates()
    {
        if (AppUpdates.Service is not { } service) return;
        if (_updateWindow is { } open && IsInstanceValid(open) && !open.IsQueuedForDeletion()) { open.GrabFocus(); return; }
        if (!MenuIsFree()) return;
        // Whoever opens the window wants to know now. A failed exchange keeps its words until it is tried again.
        if (service.Status.Phase is UpdatePhase.Unknown or UpdatePhase.Newest || service.Status is { Phase: UpdatePhase.Failed, HasOffer: false, Problem: not UpdateProblem.NotReplaced })
            _ = service.CheckAsync();
        var size = new Vector2I(720, 560);
        var (window, body) = FrontendStyle.Dialog("UpdateWindow", "update.title", size, 12);
        _updateWindow = window; _updateShown = true;
        void Close()
        {
            if (ReferenceEquals(_updateWindow, window)) _updateWindow = null;
            if (IsInstanceValid(window)) { window.Hide(); window.QueueFree(); }
        }
        var panel = new UpdatePanel(service, Close, InstallUpdate); body.AddChild(panel);
        window.CloseRequested += () => { if (!panel.Changing) Close(); };
        window.WindowInput += input => { if (input.IsActionPressed("ui_cancel") && !panel.Changing) Close(); };
        AddChild(window); DimBehind(window); window.PopupCentered(size);
    }

    /// <summary>The last step, which the player presses: this game ends and the new one takes its place, or the system's installer asks.</summary>
    private async Task InstallUpdate(UpdateService service)
    {
        if (service.Way == UpdateWay.Installer)
        {
            if (service.File is not { } file || OS.ShellOpen(file) != Error.Ok) service.Failed(UpdateProblem.NoInstaller);
            return;
        }
        if (!await AppUpdates.StartSuccessorAsync()) { service.Failed(UpdateProblem.DoesNotStart); return; }
        OnClientCloseRequested();
    }
}
