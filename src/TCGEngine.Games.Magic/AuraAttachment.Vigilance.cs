// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class AuraAttachment
{
    public sealed record VigilanceRules(int Power, int Toughness, bool GrantsFlying);

    /// <summary>Whole creature Aura text granting vigilance, optionally flying and constant P/T.</summary>
    public static VigilanceRules? ReadVigilance(CardDefinition definition)
    {
        if (definition.HasType(MagicCardTypes.Creature) || CreatureEnchantTarget(definition) is null)
            return null;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 2) return null;
        var grant = fields.Select(field => EnchantedVigilance().Match(field)).FirstOrDefault(match => match.Success);
        if (grant is null) return null;
        var power = 0;
        var toughness = 0;
        if (grant.Groups["power"].Success
            && (!int.TryParse(grant.Groups["power"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out power)
                || !int.TryParse(grant.Groups["toughness"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out toughness)))
            return null;
        return new VigilanceRules(power, toughness, grant.Groups["flying"].Success);
    }

    // The observed reminder is nonfunctional; additional abilities and escape clauses remain refused.
    [GeneratedRegex(@"^Enchanted creature (?:gets (?<power>[+-]\d+)/(?<toughness>[+-]\d+) and has|has) (?:(?<flying>flying) and )?vigilance\.(?:\s+(?:\(Attacking doesn't cause it to tap\.\)|<i>\(Attacking doesn't cause it to tap\.\)</i>))?$", RegexOptions.IgnoreCase)]
    private static partial Regex EnchantedVigilance();

    public static ICardAbility? ReadVigilanceSpell(CardDefinition definition, MagicMana.ManaCost? cost = null)
    {
        if (ReadVigilance(definition) is not { } rules) return null;
        return new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new(definition.ManaValue, Array.Empty<MagicColors>())) },
            new ITargetSpec[] { MagicTargets.Creature },
            new IEffect[] { new AttachAuraEffect(), new AuraStatBonus(rules.Power, rules.Toughness) }, definition.OracleText);
    }

    /// <summary>CR 611.3 / 702.20: derive the grant from the current legal face-up Aura.</summary>
    public static bool GrantsVigilance(MatchState state, CardInstanceId host) =>
        state.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield }
        && state.Battlefields.Any(aura => !aura.IsFaceDown && aura.AttachedTo == host && aura.Id != host
            && GrantsVigilance(state.Cards.GetDefinition(aura.Id)) && HasLegalHost(state, aura));

    private static bool GrantsVigilance(CardDefinition definition) => ReadVigilance(definition) is not null
        || CountedAuraRecipe.ReadModifier(definition)?.Keyword == MagicKeywords.Vigilance;
}
