// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    private static bool AcceptPacificationAura(MagicCardPool pool, CardDefinition definition)
    {
        const string text = "Enchant creature$Enchanted creature can't attack or block.";
        var ordinary = definition.Types.SequenceEqual(new[] { MagicCardTypes.Enchantment, "Aura" }, StringComparer.OrdinalIgnoreCase);
        var rebel = definition.Types.SequenceEqual(new[] { MagicCardTypes.Tribal, MagicCardTypes.Enchantment, "Rebel Aura" }, StringComparer.OrdinalIgnoreCase);
        if ((!ordinary && !rebel) || rebel && definition.PrintedManaCost != "{2}{W}"
            || !TextEquals(definition, text) || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.GetAbilities(definition).Count != 0 || pool.AbilitiesEntryOf(definition.Id).Count != 0
            || definition.PrintedManaCost is not ("{1}{W}" or "{2}{W}")) return false;
        if (pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Activation.Count != 0 || spell.Text != definition.OracleText
            || spell.Effects is not [AttachAuraEffect]
            || spell.Targets is not [var target] || !ReferenceEquals(target, MagicTargets.Creature)
            || pool.TargetsEntryOf(definition.Id) is not [var registeredTarget] || !ReferenceEquals(registeredTarget, MagicTargets.Creature)
            || pool.GetTargetSpecs(definition) is not [var liveTarget] || !ReferenceEquals(liveTarget, MagicTargets.Creature)
            || MagicCardPool.StaticEffectsOf(definition) is not [AttackProhibitionEffect
                { Scope: AttackProhibitionScope.Nobody, AlsoBlocks: true }]) return false;
        return TryReadOrdinaryPrintedPrice(definition.PrintedManaCost, out var value, out var colors)
            && definition.ManaValue == value && definition.ManaColors.SequenceEqual(colors.Select(color => color.ToString()))
            && definition.Costs is [MagicManaCost cost] && cost.Cost.Value == value - colors.Length
            && cost.Cost.Colors.SequenceEqual(colors) && PriceMatches(pool, definition, spell, value, colors);
    }
}
