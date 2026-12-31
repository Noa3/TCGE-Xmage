// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Client.Presentation;
using TCGEngine.Server;

namespace TCGEngine.Client;

/// <summary>
/// The sideboard step between two games: the push opens a button on the result screen, the button opens the editor. Who
/// does nothing plays on with the deck as it is, either by "next game" or when the server's time is up.
/// </summary>
public partial class App
{
    private SideboardMessage? _sideboardStep;
    private ulong _sideboardUntil;
    private SideboardEditor? _sideboardEditor;

    /// <summary>The open editor; for checks and tours.</summary>
    public SideboardEditor? VisibleSideboard => _sideboardEditor is { } editor && IsInstanceValid(editor) && editor.IsInsideTree() && !editor.IsQueuedForDeletion() ? editor : null;

    private bool HandleSideboard(ServerMessage message)
    {
        switch (message)
        {
            case SideboardMessage step:
                // The step may arrive before the result of the game it follows is on the screen.
                _sideboardStep = step.Submitted ? null : step;
                _sideboardUntil = Time.GetTicksMsec() + (ulong)Math.Max(0, step.SecondsLeft) * 1000;
                if (step.Submitted) CloseSideboard();
                if (_resultScreen is { } result && IsInstanceValid(result) && result.IsInsideTree()) result.ShowSideboardStep(step, _sideboardUntil);
                return true;
            case ErrorMessage error when VisibleSideboard is { } editor && editor.Awaits(error.RequestId):
                editor.Reject(ServerTextLocalization.Localize(error.Reason));
                return true;
            default:
                return false;
        }
    }

    /// <summary>A result that was just built takes the step that is already open for it.</summary>
    private void ConfigureSideboard(MatchResultScreen result, bool first)
    {
        if (first) result.SideboardRequested += OpenSideboard;
        if (_sideboardStep is { } step && step.LobbyId == _model.Room.LobbyId && Time.GetTicksMsec() < _sideboardUntil) result.ShowSideboardStep(step, _sideboardUntil);
    }

    private void OpenSideboard()
    {
        if (_sideboardStep is not { } step || VisibleSideboard is not null) return;
        var editor = _sideboardEditor = new SideboardEditor(step, _sideboardUntil, LimitedCardDefinition);
        editor.Closed += CloseSideboard;
        editor.SubmitRequested += submit => _ = SendSideboardAsync(editor, submit);
        _screen.AddChild(editor);
    }

    private void CloseSideboard()
    {
        if (VisibleSideboard is { } editor) editor.QueueFree();
        _sideboardEditor = null;
    }

    private async Task SendSideboardAsync(SideboardEditor editor, SubmitSideboardMessage submit)
    {
        try
        {
            if (_connection is null || !_connection.IsConnected) throw new InvalidOperationException(UiLocalization.Text("common.not_connected"));
            if (IsVisualCheck) VisualCommandStarted?.Invoke(submit);
            await _connection.SendAsync(submit);
        }
        catch (Exception ex)
        {
            if (IsInstanceValid(editor) && editor.IsInsideTree()) editor.Reject(ex.Message);
        }
    }
}
