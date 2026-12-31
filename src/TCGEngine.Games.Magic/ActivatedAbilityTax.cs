// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Standing taxes on activated abilities: "Activated abilities of white enchantments cost {3}
/// more to activate." (Gloom) and "Activated abilities cost {2} more to activate unless they're
/// mana abilities." (Suppression Field). Read live from face-up permanents' definitions where
/// an activation's mana cost is decided - validated in MagicRules.ValidateActivationCostsAndTargets
/// and paid in MagicCardPool.PayAbilityCosts, the two places EquipCostReduction also hooks.
/// </summary>
internal static partial class ActivatedAbilityTax
{
    [GeneratedRegex(@"\AActivated abilities of (?<color>white|blue|black|red|green) (?<type>enchantments) cost \{(?<n>\d{1,2})\} more to activate\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex OfColorType();

    [GeneratedRegex(@"\AActivated abilities cost \{(?<n>\d{1,2})\} more to activate unless they're mana abilities\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AllNonMana();

    internal static bool IsLine(string line) =>
        OfColorType().IsMatch(line.Trim()) || AllNonMana().IsMatch(line.Trim());

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(IsLine);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        pool.SpellEntryOf(definition.Id) is ActivatedAbility { Effects.Count: 0 }
        && pool.GetAbilities(definition).Count == 0;

    [GeneratedRegex(@"\A[A-Za-z]+ spells cost \{\d{1,2}\} more to cast\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SpellTaxLine();

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$').Where(field => field.Trim().Length > 0)
            .All(field => IsLine(field) || SpellTaxLine().IsMatch(field.Trim()))
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    // The cast itself does nothing on resolution (the taxes are standing statics read live from
    // the definition), like WinterOrbStatics.ReadSpell.
    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    /// <summary>The generic mana this activation costs more, from every face-up tax permanent.</summary>
    internal static int For(MatchState state, CardInstance source, ActivatedAbility ability)
    {
        var total = 0;
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown) continue;
            if (!state.TryGetPlayer(permanent.Controller, out var controller) || controller.HasLost) continue;
            var definition = state.Cards.GetDefinition(permanent.Id);
            foreach (var line in definition.OracleText.Split('$'))
            {
                var trimmed = line.Trim();
                if (OfColorType().Match(trimmed) is { Success: true } match)
                {
                    if (MagicRules.HasCurrentType(state, source.Id, MagicCardTypes.Enchantment)
                        && MagicRules.HasCurrentColor(state, source.Id, match.Groups["color"].Value)
                        && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                        total += amount;
                }
                else if (AllNonMana().Match(trimmed) is { Success: true } all
                    && !ability.IsManaAbility
                    && int.TryParse(all.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var allAmount))
                    total += allAmount;
            }
        }
        return total;
    }

    /// <summary>The cost with the tax added to its generic part.</summary>
    internal static MagicMana.ManaCost Increased(MatchState state, CardInstance source, ActivatedAbility ability, MagicMana.ManaCost cost)
    {
        var tax = For(state, source, ability);
        return tax <= 0 ? cost : new MagicMana.ManaCost(cost.Value + tax, cost.Colors, cost.Snow);
    }
}
