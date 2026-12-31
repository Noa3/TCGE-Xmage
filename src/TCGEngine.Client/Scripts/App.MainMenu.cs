// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Presentation;

namespace TCGEngine.Client;

/// <summary>What the main menu of every edition can open besides a match.</summary>
public partial class App
{
    private CanvasLayer? _optionsLayer;

    /// <summary>The main menu stands alone: no window of the app is open that a question would lie on.</summary>
    private bool MenuIsFree() => !_closing && _loginScreen is { } login && IsInstanceValid(login) && login.IsVisibleInTree()
        && _pictureDownload is null && _optionsLayer is null && !GetChildren().OfType<Window>().Any(window => window.Visible);

    /// <summary>The options of the device (visuals, sound, display) outside a match.</summary>
    private void OpenMainMenuOptions()
    {
        if (_optionsLayer is not null && IsInstanceValid(_optionsLayer)) return;
        var layer = new CanvasLayer { Layer = 20, Name = "MainMenuOptions" };
        var menu = new MatchMenu { Name = "MainMenuOptionsMenu", OutsideMatch = true };
        layer.AddChild(menu); BackKey.Leaves(menu);
        AddChild(layer);
        _optionsLayer = layer;
        menu.PreferencesChanged += _ => MainMenuOptionsChanged();
        menu.OpenChanged += open =>
        {
            if (open) return;
            MainMenuOptionsChanged();
            _optionsLayer = null;
            Callable.From(() => { if (IsInstanceValid(layer)) layer.QueueFree(); }).CallDeferred();
        };
        menu.Open(ClientPreferences.Load(), CardDisplayMode.Compact, false);
    }

    /// <summary>A game that acts on the device's options follows a change here.</summary>
    partial void MainMenuOptionsChanged();
}
