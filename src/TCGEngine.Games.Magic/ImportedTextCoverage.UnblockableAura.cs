// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    /// <summary>
    /// "Enchant creature$Enchanted creature [gets +N/+M and] can't be blocked / is unblockable." (AuraAttachment.ReadUnblockable):
    /// the spell attaches with its bonus, and the blocker validator reads the prohibition from the Aura's static effects.
    /// </summary>
    private static bool AcceptUnblockableAura(MagicCardPool pool, CardDefinition definition)
    {
        if (AuraAttachment.ReadUnblockable(definition) is not { } rules
            || !definition.Types.SequenceEqual(new[] { MagicCardTypes.Enchantment, "Aura" }, StringComparer.OrdinalIgnoreCase)
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0 || pool.GetAbilities(definition).Count != 0)
            return false;
        if (pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf || spell.Activation.Count != 0
            || spell.Targets is not [var target] || !ReferenceEquals(target, MagicTargets.Creature)
            || pool.GetTargetSpecs(definition) is not [var liveTarget] || !ReferenceEquals(liveTarget, MagicTargets.Creature)
            || spell.Effects is not [AttachAuraEffect, AuraStatBonus castBonus]
            || castBonus.Power != rules.Power || castBonus.Toughness != rules.Toughness
            || MagicCardPool.StaticEffectsOf(definition) is not [AuraStatBonus staticBonus, BlockProhibitionEffect]
            || staticBonus.Power != rules.Power || staticBonus.Toughness != rules.Toughness)
            return false;
        return TryReadOrdinaryPrintedPrice(definition.PrintedManaCost, out var generic, out var colors)
            && definition.ManaValue == generic && PriceMatches(pool, definition, spell, generic, colors);
    }
}
