// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

public partial class ArenaTable
{
    static partial void AddFigureMotif(CardView card, ref int motifs) =>
        motifs |= SpiritFigurePolicy.Archetype(card) switch { "spirit" => 1, "golem" => 2, "thopter" => 4, _ => 0 };
}
