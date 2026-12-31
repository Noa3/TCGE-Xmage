// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class AuraAttachment
{
    public sealed record AttackOnlyRules(int Power, int Toughness);

    /// <summary>Whole creature Aura text with constant P/T and an unconditional attack-only restriction.</summary>
    public static AttackOnlyRules? ReadAttackOnly(CardDefinition definition)
    {
        if (definition.HasType(MagicCardTypes.Creature) || CreatureEnchantTarget(definition) is null) return null;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 2) return null;
        var grant = fields.Select(field => EnchantedAttackOnly().Match(field)).FirstOrDefault(match => match.Success);
        if (grant is null
            || !int.TryParse(grant.Groups["power"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var power)
            || !int.TryParse(grant.Groups["toughness"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var toughness))
            return null;
        return new AttackOnlyRules(power, toughness);
    }

    [GeneratedRegex(@"^Enchanted creature gets (?<power>[+-]\d+)/(?<toughness>[+-]\d+) and can't attack\.$", RegexOptions.IgnoreCase)]
    private static partial Regex EnchantedAttackOnly();

    public static ICardAbility? ReadAttackOnlySpell(CardDefinition definition, MagicMana.ManaCost? cost = null, bool staticMetadata = false)
    {
        if (ReadAttackOnly(definition) is not { } rules) return null;
        IEffect[] effects = staticMetadata
            ? new IEffect[] { new AuraStatBonus(rules.Power, rules.Toughness), AttackProhibitionEffect.ForbidAllAttacks() }
            : new IEffect[] { new AttachAuraEffect(), new AuraStatBonus(rules.Power, rules.Toughness) };
        return new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new(definition.ManaValue, Array.Empty<MagicColors>())) },
            new ITargetSpec[] { MagicTargets.Creature }, effects, definition.OracleText);
    }
}
