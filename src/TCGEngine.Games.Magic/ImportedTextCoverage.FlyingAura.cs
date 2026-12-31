// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    [GeneratedRegex(@"\AEnchant\s+creature\.?(?:\s+\(Target a creature as you cast this\. This card enters the battlefield attached to that creature\.\))?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WholeCreatureEnchantText();

    [GeneratedRegex(@"\AEnchanted creature (?:gets (?<power>[+-][0-9]+)/(?<toughness>[+-][0-9]+) and has|has) flying\.\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WholeFlyingAuraGrantText();

    private static bool AcceptFlyingAura(MagicCardPool pool, CardDefinition definition)
    {
        if (!definition.Types.SequenceEqual(new[] { MagicCardTypes.Enchantment, "Aura" }, StringComparer.OrdinalIgnoreCase)
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.GetAbilities(definition).Count != 0
            || !TextEquals(definition, definition.OracleText.Trim()))
            return false;

        // Match every printed field independently of the spell/grant producer. A
        // recognized grant, unread count, or successful second read is not coverage.
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 2) return false;
        var enchantIndex = WholeCreatureEnchantText().IsMatch(fields[0]) ? 0
            : WholeCreatureEnchantText().IsMatch(fields[1]) ? 1 : -1;
        if (enchantIndex < 0) return false;
        var grant = WholeFlyingAuraGrantText().Match(fields[1 - enchantIndex]);
        if (!grant.Success) return false;
        var power = 0;
        var toughness = 0;
        if (grant.Groups["power"].Success
            && (!int.TryParse(grant.Groups["power"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out power)
                || !int.TryParse(grant.Groups["toughness"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out toughness)))
            return false;

        if (pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Activation.Count != 0
            || spell.Targets is not [var spellTarget] || !ReferenceEquals(spellTarget, MagicTargets.Creature)
            || pool.TargetsEntryOf(definition.Id) is not [var registeredTarget]
            || !ReferenceEquals(registeredTarget, MagicTargets.Creature)
            || pool.GetTargetSpecs(definition) is not [var liveTarget] || !ReferenceEquals(liveTarget, MagicTargets.Creature)
            || !FlyingAuraEffectsMatch(spell.Effects, power, toughness)
            || !FlyingAuraEffectsMatch(MagicCardPool.StaticEffectsOf(definition), power, toughness))
            return false;

        return TryReadOrdinaryPrintedPrice(definition.PrintedManaCost, out var generic, out var colors)
            && definition.ManaValue == generic && PriceMatches(pool, definition, spell, generic, colors);
    }

    private static bool FlyingAuraEffectsMatch(IReadOnlyList<IEffect> effects, int power, int toughness)
    {
        if (effects.Count != 2) return false;
        AuraStatBonus? bonus = effects[0] is AuraStatBonus first && effects[1] is AttachAuraEffect ? first
            : effects[1] is AuraStatBonus second && effects[0] is AttachAuraEffect ? second : null;
        return bonus is not null && bonus.Power == power && bonus.Toughness == toughness;
    }

    /// <summary>Independent complete token check for ordinary generic/colored printed costs.</summary>
    private static bool TryReadOrdinaryPrintedPrice(string? printed, out int generic, out MagicColors[] colors)
    {
        generic = 0;
        colors = Array.Empty<MagicColors>();
        if (string.IsNullOrEmpty(printed)) return false;
        var required = new List<MagicColors>();
        var cursor = 0;
        while (cursor < printed.Length)
        {
            if (printed[cursor] != '{') return false;
            var end = printed.IndexOf('}', cursor + 1);
            if (end < 0) return false;
            var symbol = printed.AsSpan(cursor + 1, end - cursor - 1);
            if (cursor == 0 && int.TryParse(symbol, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                generic = amount;
            else
            {
                if (symbol.Length != 1) return false;
                MagicColors? color = char.ToUpperInvariant(symbol[0]) switch
                {
                    'W' => MagicColors.White,
                    'U' => MagicColors.Blue,
                    'B' => MagicColors.Black,
                    'R' => MagicColors.Red,
                    'G' => MagicColors.Green,
                    'C' => MagicColors.Colorless,
                    _ => null
                };
                if (color is null) return false;
                required.Add(color.Value);
            }
            cursor = end + 1;
        }
        if (generic > int.MaxValue - required.Count) return false;
        colors = required.ToArray();
        return true;
    }
}
