// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptPrintedCannotBlockCreature(MagicCardPool pool, CardDefinition definition)
    {
        if (PrintedCannotBlockCreatures.Read(definition) is not { } recipe
            || !TextEquals(definition, definition.OracleText.Trim()) || definition.Stats.Extra.Count != 0
            || definition.Abilities.Count != 0 || pool.GetAbilities(definition).Count != 0
            || pool.AbilitiesEntryOf(definition.Id).Count != 0
            || (recipe.Keyword is { } keyword
                ? definition.Keywords is not [var actual] || actual != keyword
                : definition.Keywords.Count != 0)
            || pool.TargetsEntryOf(definition.Id).Count != 0 || pool.GetTargetSpecs(definition).Count != 0
            || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Activation.Count != 0 || spell.Targets.Count != 0 || spell.Text != definition.OracleText
            || spell.Effects is not [CannotBlockEffect]
            || MagicCardPool.StaticEffectsOf(definition) is not [CannotBlockEffect]) return false;
        return TryReadOrdinaryPrintedPrice(recipe.Cost, out var value, out var colors)
            && definition.ManaValue == value && definition.ManaColors.SequenceEqual(colors.Select(color => color.ToString()))
            && definition.Costs is [MagicManaCost cost] && cost.Cost.Value == Math.Max(0, value - colors.Length)
            && cost.Cost.Colors.SequenceEqual(colors) && PriceMatches(pool, definition, spell, value, colors);
    }
}
