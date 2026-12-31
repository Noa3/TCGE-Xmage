// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Presentation;

namespace TCGEngine.Client;

/// <summary>The one question about the card pictures at an XMage table, and the window that changes the answer.</summary>
public partial class App
{
    private Window? _tablePictures;

    /// <summary>Starts the loading, and asks once when the menu stands for the first time.</summary>
    private void StartTablePictures()
    {
        if (UiLook.Edition?.EntryMenu != "xmage") return;
        XmagePictureFeed.Attach(this);
        if (XmagePictureFeed.Answered || IsPlayCheck) return;
        // After a frame, so that a window the start itself opens (the card list, an update) comes first.
        GetTree().CreateTimer(1).Timeout += () => { if (IsInstanceValid(this) && !XmagePictureFeed.Answered) AskAboutTablePictures(); };
    }

    private void AskAboutTablePictures()
    {
        if (_tablePictures is { } open && IsInstanceValid(open) && !open.IsQueuedForDeletion()) { open.GrabFocus(); return; }
        if (!MenuIsFree()) return;
        var size = new Vector2I(700, 430);
        var (window, body) = FrontendStyle.Dialog("TablePicturesWindow", "pictures.ask.title", size, 12);
        _tablePictures = window;
        body.AddChild(FrontendStyle.Heading("xmage.pictures.heading", 26, true));
        body.AddChild(FrontendStyle.Text("xmage.pictures.body", 16, FrontendStyle.Sage, true));
        if (XmagePictureFeed.Answered)
        {
            var state = FrontendStyle.Text(XmagePictureFeed.Allowed ? "xmage.pictures.is_on" : "xmage.pictures.is_off", 15, FrontendStyle.Brass, true);
            state.Name = "TablePicturesState"; body.AddChild(state);
        }
        body.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        var actions = FrontendStyle.Row(8); body.AddChild(actions);
        var yes = FrontendStyle.Action("xmage.pictures.yes", true); yes.Name = "TablePicturesYes";
        yes.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; yes.CustomMinimumSize = new Vector2(0, 56); actions.AddChild(yes);
        var no = FrontendStyle.Action("xmage.pictures.no"); no.Name = "TablePicturesNo"; no.CustomMinimumSize = new Vector2(220, 56); actions.AddChild(no);
        var closed = false;
        void Close(bool? load)
        {
            if (closed) return;
            closed = true;
            // Closing the first question is a "no" and is not asked again; closing the window later changes nothing.
            if (load is { } answer) XmagePictureFeed.Allow(answer); else if (!XmagePictureFeed.Answered) XmagePictureFeed.Allow(false);
            if (ReferenceEquals(_tablePictures, window)) _tablePictures = null;
            if (IsInstanceValid(window)) { window.Hide(); window.QueueFree(); }
        }
        window.CloseRequested += () => Close(null);
        window.WindowInput += input => { if (input.IsActionPressed("ui_cancel")) Close(null); };
        yes.Pressed += () => Close(true);
        no.Pressed += () => Close(false);
        AddChild(window);
        FrontendStyle.Dim(_loginScreen!, window);
        window.PopupCentered(size);
        yes.GrabFocus();
    }
}
