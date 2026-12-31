// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    private const string AllLandsForest = "Each land is a Forest in addition to its other land types.";
    private const string AllLandsSwamp = "Each land is a Swamp in addition to its other land types.";

    private static bool MentionsAdditiveLandRule(CardDefinition definition) =>
        definition.OracleText.Contains(AllLandsForest, StringComparison.OrdinalIgnoreCase)
        || definition.OracleText.Contains(AllLandsSwamp, StringComparison.OrdinalIgnoreCase)
        || definition.RulesText.Contains(AllLandsForest, StringComparison.OrdinalIgnoreCase)
        || definition.RulesText.Contains(AllLandsSwamp, StringComparison.OrdinalIgnoreCase);

    private static bool AcceptAdditiveLand(MagicCardPool pool, CardDefinition definition)
    {
        var color = TextEquals(definition, AllLandsForest) ? MagicColors.Green
            : TextEquals(definition, AllLandsSwamp) ? MagicColors.Black : (MagicColors?)null;
        if (color is null
            || !definition.Types.SequenceEqual(new[] { "Legendary", MagicCardTypes.Land }, StringComparer.OrdinalIgnoreCase)
            || definition.PrintedManaCost != string.Empty || definition.ManaValue != 0
            || definition.ManaColors.Count != 0 || definition.Costs.Count != 0
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.GetAbilities(definition).Count != 0 || pool.AbilitiesEntryOf(definition.Id).Count != 0
            || pool.CostsEntryOf(definition.Id).Count != 0 || pool.TargetsEntryOf(definition.Id).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0
            || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Activation.Count != 0 || spell.Targets.Count != 0
            || spell.Text != definition.OracleText
            || spell.Costs is not [MagicManaCost price] || price.Cost.Value != 0 || price.Cost.Colors.Count != 0
            || spell.Effects is not [AddLandTypeEffect registered] || registered.Colour != color
            || MagicCardPool.StaticEffectsOf(definition) is not [AddLandTypeEffect live] || live.Colour != color)
            return false;
        var mana = pool.GetManaCost(definition);
        return mana.Value == 0 && mana.Colors.Count == 0;
    }
}
