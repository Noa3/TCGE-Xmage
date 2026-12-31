// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The X announced for a cycling cost ("Cycling {X}{2}{W}", Valor's Flagship): recorded on the
/// card as it is discarded for the cost, read by its "When you cycle this card" trigger.
/// </summary>
internal sealed record CycledXAmount : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        if (state.Cards.TryGet(resolution.Source) is not { } card) return 0;
        var amount = 0;
        foreach (var tag in card.Tags)
            if (tag.StartsWith(DiscardTriggers.CycledXTagPrefix, StringComparison.Ordinal)
                && int.TryParse(tag.AsSpan(DiscardTriggers.CycledXTagPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
                amount = parsed;
        return amount;
    }

    public string Describe() => "X";
}
