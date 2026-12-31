// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Client.Presentation;

// Magic's offline Scryfall symbol pictures (Assets/UI/Mana, index embedded by Magic.props).
internal static partial class ManaSymbolAssets
{
    static partial void SymbolSource(ref string? resource, ref string? folder)
    {
        resource = "TCGEngine.Client.ManaSymbols.json";
        folder = "res://Assets/UI/Mana/";
    }
}
