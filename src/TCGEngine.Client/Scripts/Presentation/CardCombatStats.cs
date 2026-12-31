// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>Labels the current authorized combat values, never stats printed in cached artwork.</summary>
public static class CardCombatStats
{
    public static string? Text(CardView? card)
    {
        if (card is null) return null;
        if (card.Types.Contains("Monster", StringComparer.OrdinalIgnoreCase))
            return FormattableString.Invariant($"ATK {card.Power} · DEF {card.Toughness}");
        return card.Types.Contains("Creature", StringComparer.OrdinalIgnoreCase)
            ? FormattableString.Invariant($"{card.Power} / {card.Toughness}") : null;
    }

}
