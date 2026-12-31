// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Client.Presentation;

public sealed partial record EditionLook
{
    /// <summary>The TCGE MTG edition's look: the dawn atlas palette and frames, menu pictures, name plate, icon and its table.</summary>
    public static readonly EditionLook Mtg = new("mtg", UiPalette.Mtg, "res://Assets/MtgEdition/")
    {
        EntryMenu = "mtg",
        TableStyle = "dawn",
    };

    static partial void AddSpellLook(List<EditionLook> looks) => looks.Add(Mtg);
}
