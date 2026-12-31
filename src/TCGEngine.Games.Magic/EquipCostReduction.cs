// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Equip abilities you activate cost {2} less to activate." (Fighter Class level 2): a standing
/// reduction of the generic part of equip activation costs, held only at the printed band. Read from
/// the definition where the cost is validated (MagicRules.ValidateActivationCostsAndTargets) and paid
/// (MagicCardPool.PayAbilityCosts), the two places an activation's mana cost is decided.
/// </summary>
internal static partial class EquipCostReduction
{
    [GeneratedRegex(@"\AEquip abilities you activate cost \{(?<n>\d{1,2})\} less to activate\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    /// <summary>Whether the line is this reduction sentence (band gating is a runtime state question).</summary>
    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    /// <summary>Whether this ability is an equip activation whose cost the reduction can touch.</summary>
    internal static bool IsEquip(ActivatedAbility ability) =>
        ability.Name == "Equip" || ability.Effects.OfType<EquipEffect>().Any();

    /// <summary>The generic mana this activation costs less, from the player's face-up permanents.</summary>
    internal static int For(MatchState state, ActivatedAbility ability, PlayerId player)
    {
        if (!IsEquip(ability)) return 0;
        var total = 0;
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown || permanent.Controller != player) continue;
            var definition = state.Cards.GetDefinition(permanent.Id);
            foreach (var line in definition.OracleText.Split('$'))
            {
                if (Line().Match(line.Trim()) is { Success: true } match
                    && permanent.CounterTotal(LevelUp.Counter) >= ClassEnchantment.RequiredCounters(definition, line.Trim())
                    && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                    total += amount;
            }
        }
        return total;
    }

    /// <summary>The cost with the reduction taken from its generic part (colored symbols are never reduced).</summary>
    internal static MagicMana.ManaCost Reduced(MatchState state, ActivatedAbility ability, PlayerId player, MagicMana.ManaCost cost)
    {
        var reduction = Math.Min(For(state, ability, player), cost.Value);
        return reduction <= 0 ? cost : new MagicMana.ManaCost(cost.Value - reduction, cost.Colors);
    }
}
