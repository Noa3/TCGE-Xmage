// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Client.Presentation;

public sealed partial record UiPalette
{
    /// <summary>
    /// The TCGE MTG edition: the dawn atlas. Teal slate as the ground, pale verdigris for line work and captions, copper for
    /// what can be done now, sky blue for what is held, on or has the keyboard; a rose red is kept for what fails or ends something.
    /// </summary>
    /// <remarks>Written by the look's palette script (kept with the full repository) from the role colours of another duel look.</remarks>
    public static UiPalette Mtg { get; } = new()
    {
        Id = "mtg", Frames = "mtg/", Pictures = "mtg/", TablePicture = "mtg/tile-quick",
        ControlTheme = "res://Assets/UI/client-theme-mtg.tres",
        Brand = "T C G E   ·   M T G", ModalVeil = "07100f", TileShadeReach = .55f, CardMetal = (1.04f, 1.0f, .96f),
        TitleFont = "res://Assets/UI/Fonts/Cinzel.ttf", HoverLine = 2, PressedLine = 3,
        Night = "080c0c", Lead = "a3d1b0", LeadBright = "d0ead7", Quiet = "b0c3bc", Grove = "182726", Seam = "557267", Recess = "0d1514",
        Focus = "a4d2ec", Rule = "8fc49e33", RuleMark = "8fc5e380", Engraving = "9acba8", BannerShade = "080e0e", MenuShade = "060909",
        TileShade = "070b0b", Veil = "030605", Detail = "dae7de", DisabledText = "8a9a94", QuietDisabledText = "768580", StepDisabledText = "677570",
        FieldHover = "223735", FieldDisabled = "131c1b", Selected = "24413f", SelectedLit = "2b524f", ToggleOnHover = "284947", EntryHover = "1b2b2a",
        EntryOn = "223e3c", EntryOnHover = "2a4a49", ChipHover = "1e3130", ChipOn = "1c3644", ChipOnHover = "234254", QuietPressed = "1b303c",
        StepPressed = "1f3948", StepPressedHover = "254456", StepDisabled = "111918", PlainPanel = "0f1817f5", PlainEdge = "57746a",
        Backdrop = "060a0a", Ink = "0b1111", Panel = "141d1dee", Gold = "ffab66", Text = "ebf4ed", Muted = "aec1ba", Mint = "b9e490", Press = "8fc5e3",
        Danger = "ff9fab", Edge = "536f65", ButtonHover = "243937", ButtonPressed = "1a323f", ButtonDisabled = "111717", Plate = "0a1010",
        DiscHover = "213534f5", DiscEdge = "5a786d", DiscDisabledEdge = "2c3c3b", RingPlate = "090e0ef7", RingDisc = "101918f5",
        RingDisabled = "121a19d0", RingDisabledEdge = "405655", RingDisabledIcon = "76847f", HudPlate = "0a1110ed", HudEdge = "57786c",
        HudActive = "1c3634ed", HudBadge = "172020fa", HudZones = "0e1615e8", HudOutline = "070d0d", HistoryPanel = "111a1a", HistoryRow = "1b2928",
        HistoryOn = "1d3441", HistoryOnHover = "244050", MenuPanel = "101919", MenuCap = "1e2e2d", PresencePanel = "111f1ef5",
        RailOverlay = "080d0d70", SeatEdge = "5c786e", Candidate = "172d3aef", Chosen = "224442ef", TurnPlate = "0c1413ed", SplashPlate = "070b0be0",
        ChatPlate = "121b1be8", StackPlate = "0e1716ee", StackBadge = "c4dfee", ResultPlate = "0d1615f7", ResultRow = "172322",
        ResultRowEdge = "456664", CardEdge = "6ea18f", SceneCaption = "a1d0ae",
    };
}
