// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If a source would deal damage to a creature or player, it deals double that
/// damage instead." (Furnace of Rath; Dictate of the Twin Gods: "permanent or
/// player"): a global replacement on every damage event. Each such permanent
/// doubles once, so the multiplier is 2^n (CR 614: the source's controller
/// chooses the order, and doubling commutes). Applied in
/// MagicRules.ApplyPlayerDamage and at the permanent-damage funnel
/// (DealProtectionCheckedDamage plus the unpreventable branch).
/// </summary>
internal static partial class DamageDoublingStatics
{
    [GeneratedRegex(@"\AIf a source would deal damage to a (?<kind>creature|permanent) or player, it deals double that damage to that \k<kind> or player instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().Match(line.Trim()).Success;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    /// <summary>How much damage is multiplied by: 2 per doubling permanent on the battlefield.</summary>
    internal static int Multiplier(MatchState state)
    {
        var count = state.Battlefields.Count(card => IsSource(state.Cards.GetDefinition(card.Id)));
        return count == 0 ? 1 : 1 << Math.Min(count, 30);
    }

    internal static int Doubled(MatchState state, int amount)
    {
        if (amount <= 0) return amount;
        var multiplier = Multiplier(state);
        if (multiplier == 1) return amount;
        var doubled = (long)amount * multiplier;
        return doubled > int.MaxValue ? int.MaxValue : (int)doubled;
    }
}
