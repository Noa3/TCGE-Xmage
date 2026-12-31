// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    // Complete normal-layout references: docs/research/SINGLE_BLOCKER_CREATURE_REFERENCES.json.
    // A local creature face with an empty price is not independently certified by this roster.
    private sealed record SingleBlockerRecipe(string Price, int Power, int Toughness, IReadOnlyList<string> Types);
    private static readonly IReadOnlyDictionary<string, SingleBlockerRecipe> SingleBlockerCreatures =
        new Dictionary<string, SingleBlockerRecipe>(StringComparer.Ordinal)
        {
            ["Bristling Boar"] = new("{3}{G}", 4, 3, new[] { "Creature", "Boar" }),
            ["Charging Rhino"] = new("{3}{G}{G}", 4, 4, new[] { "Creature", "Rhino" }),
            ["Huang Zhong, Shu General"] = new("{2}{W}{W}", 2, 3, new[] { "Legendary", "Creature", "Human Soldier" }),
            ["Ironhoof Ox"] = new("{3}{G}{G}", 4, 4, new[] { "Creature", "Ox" }),
            ["Norwood Riders"] = new("{3}{G}", 3, 3, new[] { "Creature", "Elf" }),
            ["Stalking Tiger"] = new("{3}{G}", 3, 3, new[] { "Creature", "Cat" }),
        };

    private static bool AcceptSingleBlockerCreature(MagicCardPool pool, CardDefinition definition)
    {
        if (!SingleBlockerCreatures.TryGetValue(definition.Name, out var recipe)
            || definition.PrintedManaCost != recipe.Price || definition.Stats.Power != recipe.Power
            || definition.Stats.Toughness != recipe.Toughness || definition.Stats.Extra.Count != 0
            || !definition.Types.SequenceEqual(recipe.Types, StringComparer.Ordinal)
            || !TextEquals(definition, definition.OracleText.Trim()) || definition.OracleText.Contains('$')
            || PrintedRestrictions.CannotBlockByMoreThanOne(definition.OracleText, definition.Name) != 1
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.GetAbilities(definition).Count != 0 || pool.AbilitiesEntryOf(definition.Id).Count != 0
            || pool.TargetsEntryOf(definition.Id).Count != 0 || pool.GetTargetSpecs(definition).Count != 0
            || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Activation.Count != 0 || spell.Targets.Count != 0 || spell.Text != definition.OracleText
            || spell.Effects is not [CannotBlockByMoreThanOneEffect { MaxBlockers: 1 }]
            || MagicCardPool.StaticEffectsOf(definition) is not [CannotBlockByMoreThanOneEffect { MaxBlockers: 1 }]) return false;
        return TryReadOrdinaryPrintedPrice(recipe.Price, out var generic, out var colors)
            && definition.ManaValue == generic && definition.ManaColors.SequenceEqual(colors.Select(color => color.ToString()))
            && definition.Costs is [MagicManaCost cost] && cost.Cost.Value == Math.Max(0, generic - colors.Length)
            && cost.Cost.Colors.SequenceEqual(colors) && PriceMatches(pool, definition, spell, generic, colors);
    }
}
