// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    private static bool AcceptOpponentLandManaSource(MagicCardPool pool, CardDefinition definition)
    {
        var land = definition.Name == "Exotic Orchard";
        var creature = OpponentLandManaSources.IsCreature(definition.Name);
        var colors = creature ? new[] { MagicColors.Green } : Array.Empty<MagicColors>();
        var generic = creature ? 1 : 2;
        if (!OpponentLandManaSources.CompleteText(definition.OracleText)
            || !TextEquals(definition, definition.OracleText.Trim())
            || !definition.Types.SequenceEqual(OpponentLandManaSources.TypesFor(definition.Name), StringComparer.Ordinal)
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || definition.Stats.Power != (creature ? 1 : 0) || definition.Stats.Toughness != (creature ? 1 : 0) || definition.Stats.Extra.Count != 0
            || !definition.ManaColors.SequenceEqual(colors.Select(color => color.ToString())) || pool.TargetsEntryOf(definition.Id).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetAbilities(definition) is not [ActivatedAbility mana]
            || mana.Id != definition.Id + ":tap_opponent_land_mana" || !mana.IsManaAbility || !mana.CanActivateOnSelf
            || mana.Costs is not [TapCost] || mana.Targets.Count != 0 || mana.Activation.Count != 0
            || mana.Effects is not [AddOpponentLandManaEffect] || mana.Text != definition.OracleText) return false;
        if (land) return definition.PrintedManaCost == string.Empty && definition.ManaValue == 0
            && definition.Costs.Count == 0 && pool.CostsEntryOf(definition.Id).Count == 0
            && pool.SpellEntryOf(definition.Id) is null;
        return definition.PrintedManaCost == (creature ? "{1}{G}" : "{2}") && definition.ManaValue == generic
            // Preserve the importer's legacy definition-cost encoding; PriceMatches checks actual full payment.
            && definition.Costs is [MagicManaCost printed] && printed.Cost.Value == Math.Max(0, generic - colors.Length)
            && printed.Cost.Colors.SequenceEqual(colors)
            && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell
            && spell.Id == definition.Id + ":spell" && !spell.IsManaAbility && spell.CanActivateOnSelf
            && spell.Activation.Count == 0 && spell.Targets.Count == 0 && spell.Effects.Count == 0
            && spell.Text == definition.OracleText && PriceMatches(pool, definition, spell, generic, colors);
    }
}
