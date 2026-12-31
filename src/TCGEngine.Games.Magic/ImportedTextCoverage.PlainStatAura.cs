// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    [GeneratedRegex(@"\AEnchanted creature gets (?<power>[+-][0-9]+)/(?<toughness>[+-][0-9]+)\.\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WholePlainStatAuraText();

    private static bool AcceptPlainStatAura(MagicCardPool pool, CardDefinition definition)
    {
        if (!definition.Types.SequenceEqual(new[] { MagicCardTypes.Enchantment, "Aura" }, StringComparer.OrdinalIgnoreCase)
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.GetAbilities(definition).Count != 0 || !TextEquals(definition, definition.OracleText.Trim()))
            return false;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 2) return false;
        var enchantIndex = WholeCreatureEnchantText().IsMatch(fields[0]) ? 0
            : WholeCreatureEnchantText().IsMatch(fields[1]) ? 1 : -1;
        if (enchantIndex < 0) return false;
        var grant = WholePlainStatAuraText().Match(fields[1 - enchantIndex]);
        if (!grant.Success
            || !int.TryParse(grant.Groups["power"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var power)
            || !int.TryParse(grant.Groups["toughness"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var toughness))
            return false;
        // This generic cast builds its static bonus before its final attach effect;
        // its partial read contains only the bonus, unlike the dedicated Flying path.
        if (pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Activation.Count != 0
            || spell.Targets is not [var target] || !ReferenceEquals(target, MagicTargets.Creature)
            || pool.TargetsEntryOf(definition.Id) is not [var registeredTarget] || !ReferenceEquals(registeredTarget, MagicTargets.Creature)
            || pool.GetTargetSpecs(definition) is not [var liveTarget] || !ReferenceEquals(liveTarget, MagicTargets.Creature)
            || spell.Effects is not [AuraStatBonus castBonus, AttachAuraEffect]
            || castBonus.Power != power || castBonus.Toughness != toughness
            || MagicCardPool.StaticEffectsOf(definition) is not [AuraStatBonus staticBonus]
            || staticBonus.Power != power || staticBonus.Toughness != toughness)
            return false;
        return TryReadOrdinaryPrintedPrice(definition.PrintedManaCost, out var generic, out var colors)
            && definition.ManaValue == generic && PriceMatches(pool, definition, spell, generic, colors);
    }
}
