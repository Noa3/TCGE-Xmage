// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class EachPlayerUpkeep
{
    internal static string? Source(ICardAbility ability) => CopperTabletRecipe.Source(ability) ?? KarmaRecipe.Source(ability);

    // The active seat is an event participant, not a target or the ability's controller.
    internal static bool HasUpkeepPlayer(EventController? witness) => witness is { Player.IsValid: true, Object.Value: 0 };
}
