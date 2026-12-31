// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The shared overview of the TCGE MTG look: its table has no terrain round it, so the camera comes as close as the hand and
/// the panels allow, and every seat plate sits at the rim of its own side instead of far out in the dark.
/// </summary>
public partial class MatchScreen
{
    private bool MtgOverview => UiLook.Edition?.Id == "mtg" && _presentation.Id == "magic" && !OsArgs.PlainMtgTable;

    partial void EditionOverviewClearance(ref float top, ref float bottom)
    {
        if (!MtgOverview) return;
        top = 28; bottom = 8;
    }

    partial void EditionSeatReach(ref float reach, ref float gutterScale)
    {
        if (!MtgOverview) return;
        reach = 1.1f;
    }

    private static class OsArgs
    {
        internal static readonly bool PlainMtgTable = Godot.OS.GetCmdlineUserArgs().Contains("--plain-mtg-table");
    }
}
