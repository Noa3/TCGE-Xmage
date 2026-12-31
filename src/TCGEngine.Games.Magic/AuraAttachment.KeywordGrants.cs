// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class AuraAttachment
{
    /// <summary>What one "Enchanted creature … has &lt;keywords&gt;" sentence gives its host.</summary>
    public sealed record KeywordGrantRules(int Power, int Toughness, IReadOnlyList<string> Keywords, string? WardCost = null)
    {
        public bool Grants(string keyword) => Keywords.Contains(keyword, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// "Enchanted creature has trample and lifelink." / "gets +2/+2 and has flying and first strike."
    /// </summary>
    /// <remarks>
    /// An optional parenthetical is allowed only when it restates a granted keyword, on the same rule
    /// the Equipment reading applies - see <see cref="KeywordGrants.ReminderIsKnown"/>.
    /// </remarks>
    [GeneratedRegex(
        @"^Enchanted creature (?:gets (?<power>[+-]\d+)/(?<toughness>[+-]\d+) and )?has (?<keywords>[A-Za-z0-9{}, and]+)\.(?:\s+(?:<i>)?\((?<reminder>[^()]*)\)(?:</i>)?)?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex EnchantedKeywordGrant();

    /// <summary>
    /// Reads an Aura's keyword-list grant, or null when this Aura is not that shape.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It deliberately leaves the single-keyword sentences to the readers that were written for them
    /// (flying, vigilance, haste, reach). Those readers produce their own effects and their own
    /// keyword queries, and moving a card that already runs onto a new path would change what a saved
    /// match replays for no gain in cards.
    /// </para>
    /// <para>
    /// The enchant restriction must be one this slice can perform - exactly "Enchant creature" - so an
    /// Aura that would attach to the wrong kind of permanent never joins this family.
    /// </para>
    /// </remarks>
    public static KeywordGrantRules? ReadKeywordGrant(CardDefinition definition)
    {
        if (!IsAura(definition) || definition.HasType(MagicCardTypes.Creature)) return null;
        if (CreatureEnchantTarget(definition) is null) return null;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        if (fields.Length != 2) return null;

        if (fields.Select(field => EnchantedKeywordGrant().Match(field)).FirstOrDefault(match => match.Success)
                is not { Success: true } grant
            || fields.All(field => !CreatureEnchantField().IsMatch(field)))
            return null;

        if (!Ward.TrySplitKeywordList(grant.Groups["keywords"].Value, out var keywordList, out var wardCost)) return null;
        var keywords = string.IsNullOrWhiteSpace(keywordList) ? (IReadOnlyList<string>)[] : KeywordGrants.Parse(keywordList);
        if (keywords is null || !KeywordGrants.ReminderIsKnown(grant.Groups["reminder"].Value, keywords))
            return null;
        if (keywords.Count == 0 && wardCost is null) return null;
        if (keywords.Count == 1 && keywords[0] is MagicKeywords.Flying or MagicKeywords.Vigilance
            or MagicKeywords.Haste or MagicKeywords.Reach)
            return null;

        var power = 0;
        var toughness = 0;
        if (grant.Groups["power"].Success
            && (!int.TryParse(grant.Groups["power"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out power)
                || !int.TryParse(grant.Groups["toughness"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out toughness)))
            return null;

        return new KeywordGrantRules(power, toughness, keywords, wardCost);
    }

    /// <summary>Paid attachment and static stats for complete combat-keyword grants.</summary>
    internal static ICardAbility? ReadCombatKeywordSpell(CardDefinition definition, MagicMana.ManaCost? cost, bool staticMetadata = false)
    {
        // Every keyword in the list is one the rules ask an attachment about (KeywordGrants.Consumed); the lone flying,
        // vigilance, haste and reach Auras keep their own readers.
        if (ReadKeywordGrant(definition) is not { } grant
            || (!staticMetadata && cost is null)
            || (staticMetadata && grant.Power == 0 && grant.Toughness == 0))
            return null;
        var price = cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>());
        return new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(price) }, new ITargetSpec[] { MagicTargets.Creature },
            new IEffect[] { new AttachAuraEffect(), new AuraStatBonus(grant.Power, grant.Toughness) }, definition.OracleText);
    }

    /// <summary>
    /// Whether a keyword the rules ask about comes from an Aura currently enchanted onto this
    /// permanent. CR 611.3: asked of the live attachment, never stamped onto the host.
    /// </summary>
    public static bool GrantsKeyword(MatchState state, CardInstanceId host, string keyword) =>
        (keyword is MagicKeywords.Mountainwalk or MagicKeywords.Fear or MagicKeywords.Indestructible || KeywordGrants.IsConsumed(keyword)
            || GenericAura.Evasion.Contains(keyword))
        && state.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield } hostCard
        && state.Battlefields.Any(aura => !aura.IsFaceDown && aura.AttachedTo == host && aura.Id != host
            && !LoseSourceKeywordEffect.PrecedesLoss(aura, keyword)
            && (GrantsKeyword(state.Cards.GetDefinition(aura.Id), keyword)
                // A bestowed Aura's "Enchanted creature gets +1/+1 and has lifelink." (BestowRecipe).
                || MagicRules.ActiveBestowAttachment(state, aura)?.HostKeywords.Contains(keyword, StringComparer.OrdinalIgnoreCase) == true
                // Conditional "has ... as long as ..." grants (Predator's Gambit, the Runemarks).
                || (GenericAura.Of(state.Cards.GetDefinition(aura.Id))?.ConditionalGrants.Any(grant =>
                        grant.Keywords.Contains(keyword, StringComparer.OrdinalIgnoreCase)
                        && GenericAura.ConditionHolds(state, hostCard, aura, grant.Condition)) == true))
            && HasLegalHost(state, aura));

    private static bool GrantsKeyword(CardDefinition definition, string keyword) =>
        (keyword == MagicKeywords.Mountainwalk
            ? BurrowingRecipe.Matches(definition) // Do not opt unrelated Auras or Equipment into mountainwalk parsing.
            : keyword == MagicKeywords.Fear ? FearAuraRecipe.Matches(definition)
            : (ReadKeywordGrant(definition) is { } rules && rules.Grants(keyword))
                || CountedAuraRecipe.ReadModifier(definition)?.Keyword == keyword)
        || GenericAura.Of(definition)?.Keywords.Contains(keyword, StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>The whole field that is a readable keyword grant, for taking it out of the spell walk.</summary>
    public static bool IsKeywordGrantField(string field) =>
        EnchantedKeywordGrant().IsMatch(field.Trim());
}
