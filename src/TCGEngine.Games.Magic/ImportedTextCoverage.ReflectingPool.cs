// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    private static bool AcceptReflectingPool(MagicCardPool pool, CardDefinition definition) =>
        ReflectingPoolMana.CompleteText(definition.OracleText) && TextEquals(definition, definition.OracleText.Trim())
        && definition.Types.SequenceEqual(new[] { MagicCardTypes.Land }, StringComparer.Ordinal)
        && definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.ManaColors.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && definition.Abilities.Count == 0 && definition.Costs.Count == 0
        && pool.TargetsEntryOf(definition.Id).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.GetAbilities(definition) is [ActivatedAbility mana]
        && mana.Id == definition.Id + ":tap_controlled_land_type" && mana.CanActivateOnSelf && mana.IsManaAbility
        && mana.Costs is [TapCost] && mana.Targets.Count == 0 && mana.Activation.Count == 0
        && mana.Effects is [AddControlledLandManaTypeEffect] && mana.Text == definition.OracleText;
}
