// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

/// <summary>The TCGE MTG look lays Magic's matches on its own table body (<see cref="MtgTable3D"/>) instead of the shared décor.</summary>
public partial class ArenaTable
{
    // The shared décor the edition's table replaces: river rim, vines and palms, seat bowls, terrain pieces, lanterns.
    private static readonly string[] SharedDecor =
    [
        "Dressing", "Base", "StoneSurround", "SharedRuinGarden", "SharedNatureInset", "SharedTidalInset", "SharedEmberInset",
        "SharedSwampInset", "SharedSunlitInset", "MoorSeam", "NearLandforms", "FarLandforms", "DuelCorners", "SharedPlayerModules",
        "SharedCentre", "CourtStoneLips", "TableHardware", "LivingLandmarks", "PolygonTable/Rim", "PolygonTable/Water",
    ];

    private MtgTable3D? _mtgTable;
    // --plain-mtg-table shows the shared décor in the edition as well, for checks and measurements.
    private static readonly bool PlainMtgTable = OS.GetCmdlineUserArgs().Contains("--plain-mtg-table");

    /// <summary>True while a Magic match of the TCGE MTG look lies on the edition's own table.</summary>
    public bool MtgTableShown => _mtgTable?.Visible == true;

    partial void DressEditionTable()
    {
        var shown = UiLook.Edition?.Id == "mtg" && _confluencePresentation && !OwnStage && !PlainMtgTable;
        if (!shown) { if (_mtgTable is not null) _mtgTable.Visible = false; return; }
        foreach (var name in SharedDecor)
            if (GetNodeOrNull<Node3D>(name) is { Visible: true } decor) decor.Visible = false;
        if (_mtgTable is null) { _mtgTable = new MtgTable3D { Name = "MtgTable" }; AddChild(_mtgTable); }
        _mtgTable.Visible = true;
        _mtgTable.Configure(_tableSides, Quality);
        // Cool morning light from the key, a warm edge from the low lamp behind the far side.
        GetNode<DirectionalLight3D>("KeyLight").LightColor = new Color("dfeaff");
        GetNode<OmniLight3D>("RimLight").LightColor = new Color("ffb37c");
        _environment.BackgroundColor = new Color("06090a");
    }
}
