// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The player plate of the TCGE MTG and TCGE Xmage looks: a wider plate, the name and the counts larger, the mana pool as a row
/// of six pips (letter over amount, so a colour is never told by its tint alone) and the pool's notice centred inside the
/// plate, wrapped at words, never running out of it in any language.
/// </summary>
public partial class DuelPlayerHud
{
    internal static bool EditionPlate => UiLook.Edition?.Id is "mtg" or "xmage";

    partial void DressEditionHud()
    {
        if (!EditionPlate || _mana is null) return;
        CustomMinimumSize = new Vector2(204, 0);
        _name.AddThemeFontSizeOverride("font_size", 19);
        _counts.AddThemeFontSizeOverride("font_size", 15);
        _roles.AddThemeFontSizeOverride("font_size", 14);
        _resources.AddThemeFontSizeOverride("font_size", 14);
        _caption.AddThemeFontSizeOverride("font_size", 13);
        foreach (var line in new[] { _counts, _roles, _resources, _caption })
        { line.AutowrapMode = TextServer.AutowrapMode.WordSmart; line.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming; }
        // The notice leaves the pip grid for a line of its own, with the plate's margins.
        var notice = _mana.Notice;
        var room = new MarginContainer { Name = "PoolNoticeRoom", MouseFilter = MouseFilterEnum.Ignore };
        foreach (var side in new[] { "margin_left", "margin_right" }) room.AddThemeConstantOverride(side, 12);
        notice.GetParent().RemoveChild(notice); room.AddChild(notice);
        AddChild(room); MoveChild(room, _mana.GetIndex() + 1);
        notice.HorizontalAlignment = HorizontalAlignment.Center;
        notice.AddThemeFontSizeOverride("font_size", 14);
        notice.CustomMinimumSize = Vector2.Zero;
        notice.VisibilityChanged += () => room.Visible = notice.Visible;
        _mana.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
    }
}

public partial class ManaPoolPanel
{
    private static readonly string[] Letters = ["W", "U", "B", "R", "G", "C"];

    partial void DressEditionPool(bool shown)
    {
        if (!DuelPlayerHud.EditionPlate) return;
        Columns = shown ? 6 : 1;
        AddThemeConstantOverride("h_separation", 3);
        foreach (var (key, pip) in Pips)
        {
            pip.CustomMinimumSize = new Vector2(29, 40);
            pip.AddThemeFontSizeOverride("font_size", 12);
            // "G 2" becomes the letter over the amount.
            if (shown && pip.Text.IndexOf(' ') is var space and > 0) pip.Text = pip.Text[..space] + "\n" + pip.Text[(space + 1)..];
        }
    }
}
