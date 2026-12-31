// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Client.Presentation;

public sealed partial record EditionLook
{
    /// <summary>
    /// TCGE Xmage, the client for XMage servers: its own palette and frames (the dawn atlas's sister at dusk), menu pictures,
    /// name plate and icon. The server decides the match, so the entry leads to the connect form; it has no table of its own.
    /// </summary>
    public static readonly EditionLook Xmage = new("xmage", UiPalette.Xmage, "res://Assets/XmageEdition/")
    {
        EntryMenu = "xmage",
        CardsFromServer = true,
    };

    static partial void AddServerLook(List<EditionLook> looks) => looks.Add(Xmage);
}
