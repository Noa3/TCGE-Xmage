// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    private static bool AcceptSpellbook(MagicCardPool pool, CardDefinition definition)
    {
        // The generic ability reader leaves this static sentence unread. Certify the whole
        // printed program and its live cleanup consumer, not a prefix or a missing cost.
        if (!TextEquals(definition, "You have no maximum hand size.")
            || !definition.Types.SequenceEqual(new[] { MagicCardTypes.Artifact }, StringComparer.Ordinal)
            || definition.PrintedManaCost != "{0}" || definition.ManaValue != 0
            || definition.ManaColors.Count != 0 || definition.Costs.Count != 0
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || definition.Stats.Power != 0 || definition.Stats.Toughness != 0 || definition.Stats.Extra.Count != 0
            || pool.GetAbilities(definition).Count != 0 || pool.TargetsEntryOf(definition.Id).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0 || pool.CostsEntryOf(definition.Id).Count != 0
            || MagicCardPool.StaticEffectsOf(definition) is not [NoMaximumHandSizeEffect]
            || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Targets.Count != 0 || spell.Activation.Count != 0 || spell.Text != definition.OracleText
            || spell.Effects is not [NoMaximumHandSizeEffect]
            || spell.Costs is not [MagicManaCost { Cost.Value: 0, Cost.Colors.Count: 0 }])
            return false;

        var price = pool.GetManaCost(definition);
        return price.Value == 0 && price.Colors.Count == 0;
    }
}
