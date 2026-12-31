// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    private static readonly IReadOnlyDictionary<string, string> EquipmentKeywords =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["flying"] = MagicKeywords.Flying, ["reach"] = MagicKeywords.Reach,
            ["vigilance"] = MagicKeywords.Vigilance, ["haste"] = MagicKeywords.Haste,
            ["shroud"] = MagicKeywords.Shroud, ["hexproof"] = MagicKeywords.Hexproof,
            ["trample"] = MagicKeywords.Trample, ["deathtouch"] = MagicKeywords.Deathtouch,
            ["lifelink"] = MagicKeywords.Lifelink, ["first strike"] = MagicKeywords.FirstStrike,
            ["double strike"] = MagicKeywords.DoubleStrike, ["menace"] = MagicKeywords.Menace
        };

    [GeneratedRegex(@"\AEquipped creature (?:gets (?<power>[+-][0-9]+)/(?<toughness>[+-][0-9]+)(?: and has (?<keywords>[A-Za-z ,]+)| and (?<loses>loses flying)| and (?<every>is every creature type))?|has (?<keywords>[A-Za-z ,]+))\.(?:\s+(?<reminder>(?:<i>)?\([^()]*\)(?:</i>)?))?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WholeEquipmentGrantText();

    [GeneratedRegex(@"\AEquip \{(?<cost>[0-9]+)\}(?:\s+(?<reminder>(?:<i>)?\([^()]*\)(?:</i>)?))?\.?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WholeGenericEquipText();

    [GeneratedRegex(@"\A(?<keyword>flying|reach|vigilance|haste|shroud|hexproof|trample|deathtouch|lifelink|first strike|double strike|menace)(?:(?:, and | and |, )(?<keyword>flying|reach|vigilance|haste|shroud|hexproof|trample|deathtouch|lifelink|first strike|double strike|menace))*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WholeEquipmentKeywords();

    private static bool AcceptEquipment(MagicCardPool pool, CardDefinition definition)
    {
        if (!definition.Types.SequenceEqual(new[] { MagicCardTypes.Artifact, "Equipment" }, StringComparer.OrdinalIgnoreCase)
            || definition.Keywords.Count != 0
            || !TextEquals(definition, definition.OracleText.Trim()))
            return false;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 2) return false;
        var equipIndex = WholeGenericEquipText().IsMatch(fields[0]) ? 0 : 1;
        var equipText = WholeGenericEquipText().Match(fields[equipIndex]);
        var grant = WholeEquipmentGrantText().Match(fields[1 - equipIndex]);
        if (!equipText.Success || !grant.Success
            || !int.TryParse(equipText.Groups["cost"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var equipCost)
            || !KnownEquipReminder(equipText.Groups["reminder"].Value, equipText.Groups["cost"].Value))
            return false;
        var power = 0;
        var toughness = 0;
        if (grant.Groups["power"].Success
            && (!int.TryParse(grant.Groups["power"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out power)
                || !int.TryParse(grant.Groups["toughness"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out toughness)))
            return false;
        var keywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (grant.Groups["keywords"].Success)
        {
            var sequence = WholeEquipmentKeywords().Match(grant.Groups["keywords"].Value);
            if (!sequence.Success) return false;
            foreach (Capture capture in sequence.Groups["keyword"].Captures)
                if (!EquipmentKeywords.TryGetValue(capture.Value, out var keyword) || !keywords.Add(keyword)) return false;
        }
        if (!KnownEquipmentGrantReminder(grant.Groups["reminder"].Value, keywords)) return false;

        // Inspect both real programs and their consumer metadata; the reader's
        // success is a compatibility check, never proof that all text was read.
        if (pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Activation.Count != 0 || spell.Targets.Count != 0
            || pool.TargetsEntryOf(definition.Id).Count != 0 || pool.GetTargetSpecs(definition).Count != 0
            || spell.Effects is not [AuraStatBonus castBonus] || castBonus.Power != power || castBonus.Toughness != toughness
            || MagicCardPool.StaticEffectsOf(definition) is not [AuraStatBonus staticBonus]
            || staticBonus.Power != power || staticBonus.Toughness != toughness
            || pool.GetAbilities(definition) is not [ActivatedAbility equip]
            || equip.Id != definition.Id + ":equip" || equip.IsManaAbility || equip.CanActivateOnSelf
            || equip.Activation.Count != 0 || equip.Effects is not [EquipEffect]
            || equip.Targets is not [var target] || !ReferenceEquals(target, MagicTargets.Creature)
            || !ExactGenericPrice(equip.Costs, equipCost)
            || EquipmentAttachment.Read(definition) is not { } consumer
            || consumer.EquipCost != equipCost || consumer.Power != power || consumer.Toughness != toughness)
            return false;
        // LoadInto adds the registered Equip program to the registry projection.
        // Accept exactly that same inspected program, never an additional ability.
        if (definition.Abilities.Count != 0
            && (definition.Abilities is not [var projected] || !ReferenceEquals(projected, equip))) return false;
        var actualEquipPrice = MagicCardPool.AbilityManaCost(equip);
        if (actualEquipPrice.Value != equipCost || actualEquipPrice.Colors.Count != 0) return false;
        foreach (var keyword in EquipmentKeywords.Values)
            if (consumer.Grants(keyword) != keywords.Contains(keyword)
                || keywords.Contains(keyword) && !EquipmentAttachment.ConsumedKeywordGrants.Contains(keyword, StringComparer.OrdinalIgnoreCase))
                return false;
        if (consumer.GrantedKeywords.Any(keyword => !keywords.Contains(keyword))
            || consumer.GrantedKeywords.Distinct(StringComparer.OrdinalIgnoreCase).Count() != consumer.GrantedKeywords.Count)
            return false;
        // The "loses flying" / "is every creature type" tails, when printed, are read into exactly these flags.
        if (consumer.LosesFlying != grant.Groups["loses"].Success
            || consumer.EveryCreatureType != grant.Groups["every"].Success)
            return false;
        return EquipmentCastPriceMatches(pool, definition, spell);
    }

    /// <summary>
    /// Whether an Equipment's registered spell and Equip ability are exactly what its printed Equip and grant fields say.
    /// A two-field Equipment keeps the strict whole-card check above; one with more fields (its other fields are read as
    /// abilities of the permanent by the shared reader) is checked against <see cref="EquipmentAttachment.Read"/>.
    /// </summary>
    internal static bool AcceptEquipmentProgram(MagicCardPool pool, CardDefinition definition)
    {
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).Where(field => field.Length > 0).ToArray();
        if (fields.Length <= 2 && AcceptEquipment(pool, definition)) return true;
        if (EquipmentAttachment.Read(definition) is not { } consumer || EquipmentAttachment.EquipField(definition) is not { } equipField
            || !KnownEquipReminder(equipField.Reminder, equipField.Cost[1..^1])
            // Flash is honoured by casting timing for every permanent; any other printed keyword is not this program's.
            // Indestructible, hexproof and shroud on the Equipment itself are honoured for every permanent (destruction and
            // targeting read the intrinsic keyword).
            || definition.Keywords.Any(keyword => !(keyword.Equals(MagicKeywords.Flash, StringComparison.OrdinalIgnoreCase)
                || keyword.Equals(MagicKeywords.Indestructible, StringComparison.OrdinalIgnoreCase)
                || keyword.Equals(MagicKeywords.Hexproof, StringComparison.OrdinalIgnoreCase)
                || keyword.Equals(MagicKeywords.Shroud, StringComparison.OrdinalIgnoreCase)))
            || consumer.GrantedKeywords.Any(keyword => !EquipmentAttachment.ConsumedKeywordGrants.Contains(keyword, StringComparer.OrdinalIgnoreCase))
            || MagicCardPool.StaticEffectsOf(definition).OfType<AuraStatBonus>().ToArray() is var bonuses
                && (bonuses.Length > 1 || bonuses.Any(bonus => bonus.Power != consumer.Power || bonus.Toughness != consumer.Toughness)))
            return false;
        // A two-field Equipment has nothing but its Equip ability; more fields add the abilities the shared reader read.
        // (An own triggered ability is admitted on its own by the automatic-trigger gate.)
        if (fields.Length <= 2 && (pool.GetAbilities(definition).Count(ability => ability is not TriggeredAbility) != 1
                || definition.Abilities.Count > 1))
            return false;
        if (pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Activation.Count != 0 || spell.Targets.Count != 0
            || pool.TargetsEntryOf(definition.Id).Count != 0 || pool.GetTargetSpecs(definition).Count != 0
            || spell.Effects is not [AuraStatBonus castBonus] || castBonus.Power != consumer.Power || castBonus.Toughness != consumer.Toughness)
            return false;
        // The Equip ability; an own trigger that attaches it ("When ~ enters, attach it to target creature you control") is not one.
        // A printed "{G}{G}: Attach ~ to target creature you control." is a second, instant-speed attach the generic reader read.
        // "Equip legendary creature {3}" (CR 702.6c): one qualified ability per printed qualified field, checked below.
        var qualified = EquipmentAttachment.ReadQualifiedAbilities(definition);
        var printedQualified = fields.Count(EquipmentAttachment.IsQualifiedEquipLine);
        if (qualified.Count != printedQualified
            || qualified.Any(expected => pool.GetAbilities(definition).OfType<ActivatedAbility>().SingleOrDefault(ability => ability.Id == expected.Id)
                is not { Effects: [EquipEffect { Quality: not null }], Targets: [var qualifiedTarget], Costs: [MagicManaCost qualifiedPrice] }
                || !ReferenceEquals(qualifiedTarget, MagicTargets.Creature)
                || expected.Costs is not [MagicManaCost expectedPrice] || qualifiedPrice.Cost.Value != expectedPrice.Cost.Value
                || !qualifiedPrice.Cost.Colors.SequenceEqual(expectedPrice.Cost.Colors)))
            return false;
        var equips = pool.GetAbilities(definition).OfType<ActivatedAbility>()
            .Where(ability => ability.Effects.Any(effect => effect is EquipEffect))
            .Where(ability => qualified.All(expected => expected.Id != ability.Id))
            .Where(ability => !(MagicActivationCardCosts.IsGenericReadActivation(definition, ability) && ability.Effects is [EquipEffect]
                && ability.Targets is [EntryPermanentTargetSpec { Subject: "creature you control" }]))
            .ToArray();
        if (equips is not [ActivatedAbility equip] || equip.Id != definition.Id + ":equip" || equip.IsManaAbility || equip.CanActivateOnSelf
            || equip.Activation.Count != 0 || equip.Effects is not [EquipEffect]
            || equip.Targets is not [var target] || !ReferenceEquals(target, MagicTargets.Creature)
            || equip.Costs is not [MagicManaCost equipPrice] || equipPrice.Cost.Value != consumer.EquipCost
            || !equipPrice.Cost.Colors.SequenceEqual(consumer.EquipColors))
            return false;
        if (!TryReadOrdinaryPrintedPrice(definition.PrintedManaCost, out var generic, out var colors)
            || spell.Costs is not [MagicManaCost castPrice] || castPrice.Cost.Value != generic || !castPrice.Cost.Colors.SequenceEqual(colors))
            return false;
        var live = pool.GetManaCost(definition);
        if (live.Value != generic || !live.Colors.SequenceEqual(colors)) return false;
        var stored = pool.CostsEntryOf(definition.Id);
        // The importer's stored entry keeps a legacy generic part one lower for colored costs; the colors must match exactly.
        return generic == 0 && colors.Length == 0 ? stored.Count == 0
            : stored is [MagicManaCost storedPrice] && storedPrice.Cost.Colors.SequenceEqual(colors)
                && (storedPrice.Cost.Value == generic || colors.Length > 0 && storedPrice.Cost.Value == Math.Max(0, generic - 1));
    }

    private static bool EquipmentCastPriceMatches(MagicCardPool pool, CardDefinition definition, ActivatedAbility spell)
    {
        if (!TryReadOrdinaryPrintedPrice(definition.PrintedManaCost, out var generic, out var colors)
            || colors.Length != 0 || definition.ManaValue != generic || !ExactGenericPrice(spell.Costs, generic))
            return false;
        var live = pool.GetManaCost(definition);
        if (live.Value != generic || live.Colors.Count != 0) return false;
        var stored = pool.CostsEntryOf(definition.Id);
        // The importer represents a genuinely zero-cost definition with no
        // metadata costs, while the actual cast still has its zero mana cost.
        return generic == 0 ? stored.Count == 0 && definition.Costs.Count == 0
            : ExactGenericPrice(stored, generic) && ExactGenericPrice(definition.Costs, generic);
    }

    private static bool ExactGenericPrice(IReadOnlyList<ICost> costs, int amount) =>
        costs is [MagicManaCost price] && price.Cost.Value == amount && price.Cost.Colors.Count == 0;

    private static bool KnownEquipReminder(string raw, string printedCost)
    {
        if (!ReadReminder(raw, out var text)) return false;
        if (text.Length == 0) return true;
        var prefix = "{" + printedCost + "}: Attach to target creature you control. Equip only as a ";
        return string.Equals(text, prefix + "sorcery.", StringComparison.OrdinalIgnoreCase)
            // Preserve the exact observed nonfunctional catalogue typo, not arbitrary reminders.
            || string.Equals(text, prefix + "srocery.", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, prefix + "sorcery. This card enters the battlefield unattached and stays on the battlefield if the creature leaves.", StringComparison.OrdinalIgnoreCase);
    }

    private static bool KnownEquipmentGrantReminder(string raw, IReadOnlySet<string> granted)
    {
        if (!ReadReminder(raw, out var text)) return false;
        if (text.Length == 0) return true;
        return granted.Contains(MagicKeywords.Reach) && string.Equals(text, "It can block creatures with flying.", StringComparison.OrdinalIgnoreCase)
            || granted.Contains(MagicKeywords.Shroud) && string.Equals(text, "It can't be the target of spells or abilities.", StringComparison.OrdinalIgnoreCase)
            || granted.Contains(MagicKeywords.Hexproof) && string.Equals(text, "It can't be the target of spells or abilities your opponents control.", StringComparison.OrdinalIgnoreCase)
            || granted.Contains(MagicKeywords.Vigilance) && (string.Equals(text, "Attacking doesn't cause it to tap.", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "Attacking doesn't cause this creature to tap.", StringComparison.OrdinalIgnoreCase))
            || granted.Contains(MagicKeywords.DoubleStrike)
                && string.Equals(text, "It deals both first-strike and regular combat damage.", StringComparison.OrdinalIgnoreCase)
            || granted.Contains(MagicKeywords.Trample) && granted.Contains(MagicKeywords.Lifelink)
                && string.Equals(text, "If the creature would assign enough damage to its blockers to destroy them, you may have it assign the rest of its damage to defending player or planeswalker. Damage dealt by the creature also causes its controller to gain that much life.", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ReadReminder(string raw, out string text)
    {
        text = "";
        if (raw.Length == 0) return true;
        var opens = raw.StartsWith("<i>", StringComparison.OrdinalIgnoreCase);
        if (opens != raw.EndsWith("</i>", StringComparison.OrdinalIgnoreCase)) return false;
        if (opens) raw = raw[3..^4];
        if (raw.Length < 2 || raw[0] != '(' || raw[^1] != ')') return false;
        text = raw[1..^1];
        return true;
    }
}
