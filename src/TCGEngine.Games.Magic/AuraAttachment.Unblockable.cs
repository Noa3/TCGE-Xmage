// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class AuraAttachment
{
    public sealed record UnblockableRules(int Power, int Toughness);

    /// <summary>Whole creature Aura text with unconditional blocking prohibition and optional constant P/T.</summary>
    public static UnblockableRules? ReadUnblockable(CardDefinition definition)
    {
        if (definition.HasType(MagicCardTypes.Creature) || CreatureEnchantTarget(definition) is null)
            return null;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 2) return null;
        var grant = fields.Select(field => EnchantedUnblockable().Match(field)).FirstOrDefault(match => match.Success);
        if (grant is null) return null;
        var power = 0;
        var toughness = 0;
        if (grant.Groups["power"].Success
            && (!int.TryParse(grant.Groups["power"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out power)
                || !int.TryParse(grant.Groups["toughness"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out toughness)))
            return null;
        return new UnblockableRules(power, toughness);
    }

    [GeneratedRegex(@"^Enchanted creature (?:gets (?<power>[+-]\d+)/(?<toughness>[+-]\d+) and )?(?:can't be blocked|is unblockable)\.$", RegexOptions.IgnoreCase)]
    private static partial Regex EnchantedUnblockable();

    public static ICardAbility? ReadUnblockableSpell(CardDefinition definition, MagicMana.ManaCost? cost = null, bool staticMetadata = false)
    {
        if (ReadUnblockable(definition) is not { } rules) return null;
        // Blocking prohibition is live static metadata read by the blocker validator, not a resolution instruction.
        // Keep the partial metadata path intact while this full spell attaches and records its stat bonus.
        IEffect[] effects = staticMetadata
            ? new IEffect[] { new AuraStatBonus(rules.Power, rules.Toughness),
                BlockProhibitionEffect.Read(definition.OracleText.Split('$').Single(field => EnchantedUnblockable().IsMatch(field.Trim())))! }
            : new IEffect[] { new AttachAuraEffect(), new AuraStatBonus(rules.Power, rules.Toughness) };
        return new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new(definition.ManaValue, Array.Empty<MagicColors>())) },
            new ITargetSpec[] { MagicTargets.Creature },
            effects, definition.OracleText);
    }
}
