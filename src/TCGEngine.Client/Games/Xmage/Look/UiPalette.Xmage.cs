// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Client.Presentation;

public sealed partial record UiPalette
{
    /// <summary>
    /// TCGE Xmage, the client for XMage servers: the dawn atlas's sister at dusk. Graphite violet as the ground, lavender
    /// for line work and captions, mint for what can be done now, amber for what is held, on or has the keyboard; rose for what fails.
    /// </summary>
    /// <remarks>Written by the look's palette script (kept with the full repository) from the role colours of the other duel look.</remarks>
    public static UiPalette Xmage { get; } = new()
    {
        Id = "xmage", Frames = "xmage/", Pictures = "xmage/", TablePicture = "xmage/tile-online",
        ControlTheme = "res://Assets/UI/client-theme-xmage.tres",
        Brand = "T C G E   ·   X M A G E", ModalVeil = "0a0912", TileShadeReach = .55f, CardMetal = (.98f, .98f, 1.04f),
        TitleFont = "res://Assets/UI/Fonts/Oxanium.ttf", HoverLine = 2, PressedLine = 3,
        Night = "09080c", Lead = "a99ed5", LeadBright = "d3cded", Quiet = "b4b0c3", Grove = "1b1827", Seam = "645e7e", Recess = "0f0d15",
        Focus = "ecd4a4", Rule = "968ac933", RuleMark = "e3c68f80", Engraving = "a195d0", BannerShade = "09080e", MenuShade = "060609",
        TileShade = "08070b", Veil = "040306", Detail = "dcd9e8", DisabledText = "8d8a9a", QuietDisabledText = "797685", StepDisabledText = "6a6775",
        FieldHover = "262237", FieldDisabled = "15131c", Selected = "2a2441", SelectedLit = "332b52", ToggleOnHover = "2e2849", EntryHover = "1e1b2b",
        EntryOn = "28223e", EntryOnHover = "302a4a", ChipHover = "221e31", ChipOn = "44361c", ChipOnHover = "544323", QuietPressed = "3c311b",
        StepPressed = "483a1f", StepPressedHover = "564525", StepDisabled = "131119", PlainPanel = "110f18f5", PlainEdge = "635d7a",
        Backdrop = "07060a", Ink = "0c0b11", Panel = "16141dee", Gold = "66ffb6", Text = "eceaf5", Muted = "b2aec1", Mint = "b9e491", Press = "e3c68f",
        Danger = "ff9fac", Edge = "625c7b", ButtonHover = "282439", ButtonPressed = "3f321a", ButtonDisabled = "121117", Plate = "0b0a10",
        DiscHover = "252135f5", DiscEdge = "635d7b", DiscDisabledEdge = "2f2c3c", RingPlate = "0a090ef7", RingDisc = "121019f5",
        RingDisabled = "14121ad0", RingDisabledEdge = "444056", RingDisabledIcon = "797684", HudPlate = "0b0a11ed", HudEdge = "605a7c",
        HudActive = "211c36ed", HudBadge = "191720fa", HudZones = "100e16e8", HudOutline = "08070d", HistoryPanel = "13111a", HistoryRow = "1e1b29",
        HistoryOn = "41351d", HistoryOnHover = "504124", MenuPanel = "121019", MenuCap = "211e2e", PresencePanel = "14111ff5",
        RailOverlay = "09080d70", SeatEdge = "625c78", Candidate = "3a2e17ef", Chosen = "292244ef", TurnPlate = "0e0c14ed", SplashPlate = "08070be0",
        ChatPlate = "14121be8", StackPlate = "100e17ee", StackBadge = "eee0c4", ResultPlate = "0f0d16f7", ResultRow = "191723",
        ResultRowEdge = "4c4566", CardEdge = "786ea1", SceneCaption = "a89dd4",
    };
}
