// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

// The Magic tile of the main menu: a quick match against the bot.
public partial class LoginScreen
{
    public event Action? QuickMagicRequested;
    private Button? _quickMagic;

    partial void AddGameTiles()
    {
        _quickMagic = new MenuTile("QuickMagicMatch", "tile-magic", "frontend.menu.magic", "frontend.menu.magic_help", GameTileTitle)
            { CustomMinimumSize = new Vector2(0, GameTileHeight), TooltipText = "quick_magic.help" };
        _menu.AddChild(_quickMagic);
        _quickMagic.Pressed += () => { if (Ready(_quickMagic)) QuickMagicRequested?.Invoke(); };
    }

    // An edition's own menu does not add the tile (AddGameTiles is the shared menu's).
    partial void SetGameTilesBusy(bool busy)
    {
        if (_quickMagic is not null) _quickMagic.Disabled = busy;
    }
}
