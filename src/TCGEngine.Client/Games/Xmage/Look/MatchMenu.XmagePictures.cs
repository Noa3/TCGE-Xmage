// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

/// <summary>The switch for the card pictures at an XMage table, in the options.</summary>
public partial class MatchMenu
{
    partial void AddPictureRows(VBoxContainer settings)
    {
        if (UiLook.Edition?.EntryMenu != "xmage") return;
        var on = Toggle("MenuTablePictures", XmagePictureFeed.Allowed);
        Row(settings, "xmage.pictures.option", on);
        on.TooltipText = "xmage.pictures.body";
        on.Toggled += XmagePictureFeed.Allow;
    }
}
