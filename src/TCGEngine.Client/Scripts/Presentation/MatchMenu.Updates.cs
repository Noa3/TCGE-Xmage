// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Updates;

namespace TCGEngine.Client.Presentation;

/// <summary>Whether the game asks for a newer version of itself at its start (only in a build that can).</summary>
public partial class MatchMenu
{
    private void AddUpdateRow(VBoxContainer settings)
    {
        if (AppUpdates.Service is null || !OutsideMatch) return;
        var search = Toggle("MenuSearchUpdates", _preferences.SearchUpdates); Row(settings, "update.search", search);
        search.TooltipText = "update.search_help";
        search.Toggled += value => Update(search, p => p with { SearchUpdates = value });
    }
}
