// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ImportedTextCoverage
{
    [GeneratedRegex(@"\AEnchanted creature (?:gets (?<power>[+-][0-9]+)/(?<toughness>[+-][0-9]+) and )?has (?<keyword>first strike|double strike|lifelink|trample and lifelink)\.(?:\s+\((?<reminder>[^()]*)\))?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WholeCombatKeywordAuraText();

    private static bool AcceptCombatKeywordAura(MagicCardPool pool, CardDefinition definition)
    {
        if (!definition.Types.SequenceEqual(new[] { MagicCardTypes.Enchantment, "Aura" }, StringComparer.OrdinalIgnoreCase)
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.GetAbilities(definition).Count != 0 || pool.AbilitiesEntryOf(definition.Id).Count != 0
            || !TextEquals(definition, definition.OracleText.Trim())) return false;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 2 || !WholeCreatureEnchantText().IsMatch(fields[0])) return false;
        var grant = WholeCombatKeywordAuraText().Match(fields[1]);
        if (!grant.Success) return false;
        var power = 0;
        var toughness = 0;
        if (grant.Groups["power"].Success
            && (!int.TryParse(grant.Groups["power"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out power)
                || !int.TryParse(grant.Groups["toughness"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out toughness))) return false;
        var keyword = grant.Groups["keyword"].Value.ToLowerInvariant();
        var keywords = keyword switch
        {
            MagicKeywords.FirstStrike => new[] { MagicKeywords.FirstStrike },
            MagicKeywords.DoubleStrike => new[] { MagicKeywords.DoubleStrike },
            MagicKeywords.Lifelink => new[] { MagicKeywords.Lifelink },
            _ => new[] { MagicKeywords.Trample, MagicKeywords.Lifelink },
        };
        var reminder = grant.Groups["reminder"];
        var expectedReminder = keyword switch
        {
            MagicKeywords.FirstStrike => "It deals combat damage before creatures without first strike.",
            MagicKeywords.DoubleStrike => "It deals both first-strike and regular combat damage.",
            MagicKeywords.Lifelink => "Damage dealt by the creature also causes its controller to gain that much life.",
            _ => null,
        };
        if (keyword == MagicKeywords.DoubleStrike && grant.Groups["power"].Success) return false;
        var hasReminder = keyword == MagicKeywords.DoubleStrike ? reminder.Success : reminder.Length > 0;
        if (hasReminder && !string.Equals(reminder.Value, expectedReminder, StringComparison.OrdinalIgnoreCase)) return false;
        if ((power, toughness, keyword, definition.PrintedManaCost) is not
            ((0, 0, MagicKeywords.FirstStrike, "{W}" or "{R}") or (0, 0, MagicKeywords.Lifelink, "{W}")
                or (0, 0, MagicKeywords.DoubleStrike, "{2}{W}")
                or (3, 0, MagicKeywords.FirstStrike, "{2}{R}") or (2, 2, MagicKeywords.Lifelink, "{3}{B}")
                or (2, 2, "trample and lifelink", "{1}{G}{W}"))) return false;
        if (AuraAttachment.ReadKeywordGrant(definition) is not { } live || live.Power != power || live.Toughness != toughness
            || !live.Keywords.SequenceEqual(keywords)
            || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Activation.Count != 0 || spell.Text != definition.OracleText
            || spell.Targets is not [var spellTarget] || !ReferenceEquals(spellTarget, MagicTargets.Creature)
            || pool.TargetsEntryOf(definition.Id) is not [var registeredTarget] || !ReferenceEquals(registeredTarget, MagicTargets.Creature)
            || pool.GetTargetSpecs(definition) is not [var liveTarget] || !ReferenceEquals(liveTarget, MagicTargets.Creature)
            || !FlyingAuraEffectsMatch(spell.Effects, power, toughness)) return false;
        var metadata = MagicCardPool.StaticEffectsOf(definition);
        if (power == 0 && toughness == 0 ? metadata.Count != 0 : !FlyingAuraEffectsMatch(metadata, power, toughness)) return false;
        // This program attaches normally; the existing live keyword consumers own the continuous grant.
        return TryReadOrdinaryPrintedPrice(definition.PrintedManaCost, out var generic, out var colors)
            && definition.ManaValue == generic && definition.ManaColors.SequenceEqual(colors.Select(c => c.ToString()))
            && definition.Costs is [MagicManaCost cost] && cost.Cost.Value == Math.Max(0, generic - colors.Length)
            && cost.Cost.Colors.SequenceEqual(colors) && PriceMatches(pool, definition, spell, generic, colors);
    }

    /// <summary>
    /// Any "Enchant creature" Aura whose second field is an "Enchanted creature [gets +P/+T and] has &lt;keywords&gt;." grant that
    /// AuraAttachment.ReadKeywordGrant reads whole (every keyword one the rules ask an attachment about). The same executable
    /// checks as the exact combat-keyword printings, without their fixed price and keyword list.
    /// </summary>
    private static bool AcceptKeywordGrantAura(MagicCardPool pool, CardDefinition definition)
    {
        if (!definition.Types.SequenceEqual(new[] { MagicCardTypes.Enchantment, "Aura" }, StringComparer.OrdinalIgnoreCase)
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.GetAbilities(definition).Count != 0 || pool.AbilitiesEntryOf(definition.Id).Count != 0
            || !TextEquals(definition, definition.OracleText.Trim())) return false;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 2 || !WholeCreatureEnchantText().IsMatch(fields[0])) return false;
        // An empty reminder "()" is not one printed on any card.
        if (Regex.IsMatch(fields[1], @"\(\s*\)")) return false;
        if (AuraAttachment.ReadKeywordGrant(definition) is not { } live
            || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Activation.Count != 0 || spell.Text != definition.OracleText
            || spell.Targets is not [var spellTarget] || !ReferenceEquals(spellTarget, MagicTargets.Creature)
            || pool.TargetsEntryOf(definition.Id) is not [var registeredTarget] || !ReferenceEquals(registeredTarget, MagicTargets.Creature)
            || pool.GetTargetSpecs(definition) is not [var liveTarget] || !ReferenceEquals(liveTarget, MagicTargets.Creature)
            || !FlyingAuraEffectsMatch(spell.Effects, live.Power, live.Toughness)) return false;
        var metadata = MagicCardPool.StaticEffectsOf(definition);
        if (live.Power == 0 && live.Toughness == 0 ? metadata.Count != 0 : !FlyingAuraEffectsMatch(metadata, live.Power, live.Toughness)) return false;
        return TryReadOrdinaryPrintedPrice(definition.PrintedManaCost, out var generic, out var colors)
            && definition.ManaValue == generic && definition.ManaColors.SequenceEqual(colors.Select(c => c.ToString()))
            && definition.Costs is [MagicManaCost cost] && cost.Cost.Value == Math.Max(0, generic - colors.Length)
            && cost.Cost.Colors.SequenceEqual(colors) && PriceMatches(pool, definition, spell, generic, colors);
    }

    /// <summary>
    /// "Enchanted creature can't attack you or planeswalkers you control." with "Enchanted creature can't block creatures you
    /// control." (Spectral Grasp): the spell attaches, both restrictions are live static metadata the combat rules ask.
    /// </summary>
    private static bool AcceptControllerRestrictionAura(MagicCardPool pool, CardDefinition definition) =>
        definition.Types.SequenceEqual(new[] { MagicCardTypes.Enchantment, "Aura" }, StringComparer.OrdinalIgnoreCase)
        && definition.Keywords.Count == 0 && definition.Abilities.Count == 0 && pool.GetAbilities(definition).Count == 0
        && AuraAttachment.ReadControllerRestrictionsSpell(definition) is not null
        && MagicCardPool.StaticEffectsOf(definition) is [AttackProhibitionEffect, AuraControllerBlockRestriction]
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Effects: [AttachAuraEffect], Targets: [var target],
        } spell
        && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && ReferenceEquals(target, MagicTargets.Creature)
        && pool.GetTargetSpecs(definition) is [var live] && ReferenceEquals(live, target)
        && MagicPrintedManaCost.IsSupported(definition);

    // GenericAura: every other field was read as an ability (unreadable lines are zero), and the registered spell is exactly
    // "attach to target creature" with the summed static bonus.
    private static bool AcceptGenericAura(MagicCardPool pool, CardDefinition definition, GenericAura.Program aura) =>
        pool.SpellEntryOf(definition.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Effects: [AttachAuraEffect, AuraStatBonus bonus], Targets: [var target],
        } spell
        && spell.Id == definition.Id + ":spell"
        && ReferenceEquals(target, AuraAttachment.SupportedEnchantTarget(definition) ?? (aura.YouControl ? MagicTargets.CreatureYouControl : MagicTargets.Creature))
        && bonus.Power == aura.Power && bonus.Toughness == aura.Toughness
        && TryReadOrdinaryPrintedPrice(definition.PrintedManaCost, out var generic, out var colors)
        && definition.ManaValue == generic && PriceMatches(pool, definition, spell, generic, colors)
        && pool.GetTargetSpecs(definition) is [var live] && ReferenceEquals(live, target)
        && MagicPrintedManaCost.IsSupported(definition);
}
