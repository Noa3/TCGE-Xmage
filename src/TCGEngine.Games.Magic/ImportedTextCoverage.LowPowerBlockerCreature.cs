// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    private static bool AcceptLowPowerBlockerCreature(MagicCardPool pool, CardDefinition definition) =>
        LowPowerBlockerCreatureRecipe.VerifiedPrice(definition) is { } price
        && pool.GetAbilities(definition).Count == 0 && pool.AbilitiesEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && spell.Targets.Count == 0 && spell.Activation.Count == 0
        && !spell.IsManaAbility && spell.CanActivateOnSelf && spell.Effects is [LowPowerBlockerRestriction]
        && MagicCardPool.StaticEffectsOf(definition) is [LowPowerBlockerRestriction]
        && PriceMatches(pool, definition, spell, price.Value, price.Colors);
}
