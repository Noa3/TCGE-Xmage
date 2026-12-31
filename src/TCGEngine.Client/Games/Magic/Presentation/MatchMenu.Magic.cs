// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;

namespace TCGEngine.Client.Presentation;

// The match menu's switch for Magic's figures over the cards (card miniatures).
public partial class MatchMenu
{
    partial void AddGameVisualRows(VBoxContainer settings)
    {
        var spirits = Toggle("MenuSpiritModels", SpiritModels);
        Row(settings, "match.visual.spirit_models", spirits);
        spirits.TooltipText = "match.visual.spirit_models_help";
        spirits.Toggled += value =>
        {
            if (!CanUse(spirits)) return;
            SpiritModels = value; SpiritModelsChanged?.Invoke(value);
            // A player's choice is kept for the next match. Check scenes expect each match to start without models,
            // so a scripted run keeps the switch to the current match.
            if (!ClientPreferences.IsVisualCheck) ApplyPreference(p => p with { CardMiniatures = value });
        };
    }
}
