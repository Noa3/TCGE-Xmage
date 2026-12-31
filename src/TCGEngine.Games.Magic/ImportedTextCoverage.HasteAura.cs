// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    [GeneratedRegex(@"\AEnchanted creature gets (?<power>[+-][0-9]+)/(?<toughness>[+-][0-9]+) and has haste\.(?:\s+(?:\(It can attack and \{tap\} no matter when it came under its controller's control\.\)|<i>\(It can attack and \{tap\} no matter when it came under its controller's control\.\)</i>))?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WholeHasteAuraGrantText();

    private static bool AcceptHasteAura(MagicCardPool pool, CardDefinition definition)
    {
        if (!definition.Types.SequenceEqual(new[] { MagicCardTypes.Enchantment, "Aura" }, StringComparer.OrdinalIgnoreCase)
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.GetAbilities(definition).Count != 0 || pool.AbilitiesEntryOf(definition.Id).Count != 0
            || !TextEquals(definition, definition.OracleText.Trim())) return false;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 2 || !WholeCreatureEnchantText().IsMatch(fields[0])) return false;
        var grant = WholeHasteAuraGrantText().Match(fields[1]);
        if (!grant.Success
            || !int.TryParse(grant.Groups["power"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var power)
            || !int.TryParse(grant.Groups["toughness"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var toughness)) return false;
        if (AuraAttachment.ReadHaste(definition) is not { } live || live.Power != power || live.Toughness != toughness
            || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Activation.Count != 0 || spell.Text != definition.OracleText
            || spell.Targets is not [var spellTarget] || !ReferenceEquals(spellTarget, MagicTargets.Creature)
            || pool.TargetsEntryOf(definition.Id) is not [var registeredTarget] || !ReferenceEquals(registeredTarget, MagicTargets.Creature)
            || pool.GetTargetSpecs(definition) is not [var liveTarget] || !ReferenceEquals(liveTarget, MagicTargets.Creature)
            || !FlyingAuraEffectsMatch(spell.Effects, power, toughness)
            || !FlyingAuraEffectsMatch(MagicCardPool.StaticEffectsOf(definition), power, toughness)) return false;
        if (!TryReadOrdinaryPrintedPrice(definition.PrintedManaCost, out var generic, out var colors)
            || definition.ManaValue != generic || !definition.ManaColors.SequenceEqual(colors.Select(c => c.ToString()))
            || definition.Costs is not [MagicManaCost definitionCost]
            || definitionCost.Cost.Value != Math.Max(0, generic - colors.Length)
            || !definitionCost.Cost.Colors.SequenceEqual(colors)
            || !PriceMatches(pool, definition, spell, generic, colors)) return false;
        return (power, toughness, definition.PrintedManaCost) is (2, 2, "{1}{R}") or (3, 3, "{3}{R}{G}");
    }
}
