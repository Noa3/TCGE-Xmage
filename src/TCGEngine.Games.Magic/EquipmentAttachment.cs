// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole-text reader for constant P/T or bounded keyword grants with a generic equip cost.</summary>
public static partial class EquipmentAttachment
{
    internal enum EquippedConditionKind { HostSubtype, HostSupertype, YourTurn }

    internal sealed record EquippedCondition(EquippedConditionKind Kind, IReadOnlyList<string> Words)
    {
        internal bool Holds(MatchState state, CardInstance host)
        {
            var definition = state.Cards.GetDefinition(host.Id);
            bool PrintedType(string word) => definition.Types.Any(type => type
                .Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(word, StringComparer.OrdinalIgnoreCase));
            return Kind switch
            {
                EquippedConditionKind.HostSubtype => Words.Any(PrintedType),
                EquippedConditionKind.HostSupertype => Words.Any(PrintedType),
                EquippedConditionKind.YourTurn => state.ActivePlayer == host.Controller,
                _ => false,
            };
        }
    }

    internal sealed record ConditionalGrant(int Power, int Toughness, IReadOnlyList<string> Keywords, EquippedCondition Condition)
    {
        internal bool Holds(MatchState state, CardInstance host) => Condition.Holds(state, host);
    }

    public sealed record Rules(int EquipCost, int Power, int Toughness)
    {
        internal IReadOnlyList<ConditionalGrant> Conditional { get; init; } = Array.Empty<ConditionalGrant>();
        /// <summary>The colored symbols of the Equip cost; <see cref="EquipCost"/> is its generic part.</summary>
        public IReadOnlyList<MagicColors> EquipColors { get; init; } = [];

        public bool GrantsFlying { get; init; }
        public bool GrantsReach { get; init; }
        public bool GrantsVigilance { get; init; }
        public bool GrantsHaste { get; init; }

        /// <summary>
        /// Every keyword the printed sentence grants, in the spelling the rules use.
        /// </summary>
        /// <remarks>
        /// Empty on the single-keyword readings, which set the four flags above instead. A card is
        /// only ever read into one of the two shapes, so <see cref="Grants"/> asks both.
        /// </remarks>
        public IReadOnlyList<string> GrantedKeywords { get; init; } = Array.Empty<string>();

        /// <summary>"has protection from red and from blue": color protection keywords (MagicRules.ProtectionKeywordsOf).</summary>
        public IReadOnlyList<string> ProtectionKeywords { get; init; } = Array.Empty<string>();

        /// <summary>"gets +1/+0 for each artifact you control": the per-count bonus and its count (AttachedAuraBonus).</summary>
        public (int Power, int Toughness, ForEachCount.Count Count)? Counted { get; init; }

        /// <summary>"has ward {2}": the granted mana Ward cost read by the targeting check (CR 702.21).</summary>
        public string? WardCost { get; init; }

        /// <summary>"can block an additional creature each combat" (CR 509.1a, AdditionalBlocks).</summary>
        public int ExtraBlocks { get; init; }

        /// <summary>"has "<activated ability>"": granted to the equipped creature (GrantedAbilities).</summary>
        public bool GrantsActivatedAbility { get; init; }

        /// <summary>"can't block" / "can't attack" (GenericAura.Restricts, which asks attached Equipment too).</summary>
        public bool CantBlock { get; init; }
        /// <summary>"and is goaded" (GoadingEquipment, read by GenericAura.GoadingAuras).</summary>
        public bool Goaded { get; init; }
        public bool CantAttack { get; init; }

        /// <summary>"doesn't untap during its controller's untap step" (GenericAura.KeepsTapped).</summary>
        public bool KeepsTapped { get; init; }

        /// <summary>"can't be blocked" / "is unblockable" (MagicRules block validation, <see cref="MakesUnblockable"/>).</summary>
        public bool Unblockable { get; init; }

        /// <summary>"can't be blocked by creatures with flying" / "except by Walls" (SelfEvasion; MagicRules.EvasionBlockRestriction).</summary>
        internal IReadOnlyList<SelfEvasion.Restriction> Evasion { get; init; } = [];

        /// <summary>"loses flying" (Colossus Hammer): CR 613.1f removal in MagicRules.HasBlockingKeyword.</summary>
        public bool LosesFlying { get; init; }

        /// <summary>"is every creature type" (Amorphous Axe, Runed Stalactite): read by MagicRules.CurrentSubtypeSymbols.</summary>
        public bool EveryCreatureType { get; init; }

        /// <summary>Whether this equipment's printed text grants the keyword right now.</summary>
        public bool Grants(string keyword) =>
            GrantedKeywords.Contains(keyword, StringComparer.OrdinalIgnoreCase)
            || keyword switch
            {
                MagicKeywords.Flying => GrantsFlying,
                MagicKeywords.Reach => GrantsReach,
                MagicKeywords.Vigilance => GrantsVigilance,
                MagicKeywords.Haste => GrantsHaste,
                _ => false,
            };
    }

    /// <summary>
    /// The keywords an attached Equipment can actually be asked about by the rules module.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A grant the rules never consult is not a smaller effect, it is a missing rule, and an
    /// Equipment that prints "has trample" and does not grant it is a card that beats a creature it
    /// should not beat. Every entry here is therefore named together with the site that reads it:
    /// flying, reach, vigilance and menace through <c>MagicRules.HasBlockingKeyword</c>, first strike
    /// and double strike through <c>HasCombatStrike</c> (the same function), haste through the
    /// sickness rule, shroud and hexproof through the targeting permission, and trample, deathtouch
    /// and lifelink through <c>SourceHasDamageKeyword</c>, which every damage decision for a source
    /// already asks.
    /// </para>
    /// <para>
    /// <b>Defender is deliberately absent.</b> Its two sites read the printed definition directly
    /// (<c>CanAttack</c> and the blocking permission) and do not ask an attachment, so a card printing
    /// "has defender" stays refused until those sites are converted. Adding the word to this list
    /// without them would be exactly the lie the list exists to prevent.
    /// </para>
    /// </remarks>
    // CR 702.12b: destruction asks attachments for indestructible too (MagicRules.HasBlockingKeyword).
    // Fear, intimidate, skulk, shadow and horsemanship are asked of the attacker through MagicRules.HasBlockingKeyword, which asks
    // attached Equipment (CanBlockFear, CanBlockIntimidate, EvasionBlockRestriction).
    public static readonly IReadOnlyList<string> ConsumedKeywordGrants = [.. KeywordGrants.Consumed, MagicKeywords.Indestructible,
        MagicKeywords.Fear, MagicKeywords.Intimidate, MagicKeywords.Skulk, MagicKeywords.Shadow, MagicKeywords.Horsemanship];

    public static bool IsEquipment(CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Artifact) && IsEquipmentType(definition.Types);

    /// <summary>"Equipment" among the subtypes, also inside a kept-whole subtype phrase ("Clue Equipment").</summary>
    internal static bool IsEquipmentType(IEnumerable<string> types) =>
        types.Any(type => type.Split(' ').Contains("Equipment", StringComparer.OrdinalIgnoreCase));

    // The C16 export misspells the grant. Correct only its exact catalogue row, not other Equipment text.
    internal static string? CorrectImportedText(XmageCard card) => card is
    {
        Id: "loxodon-warhammer|commander-2016", Name: "Loxodon Warhammer", SetName: "Commander 2016",
        CollectorNumber: "261", Rarity: "U", ManaCost: "{3}", Types: [MagicCardTypes.Artifact, "Equipment"],
        Power: "", Toughness: "", Loyalty: null,
        OracleText: "Equipped creatures gets +3/+0 and haste trampe and lifelink.$Equip {3}",
    } ? "Equipped creature gets +3/+0 and has trample and lifelink.$Equip {3}" : null;

    /// <summary>
    /// Reads an Equipment's equip cost and what it grants the creature it is attached to.
    /// </summary>
    /// <remarks>
    /// Two readings, in this order. <see cref="ReadObservedShapes"/> is the original closed set of
    /// single-keyword sentences and stays untouched, so every Equipment already running keeps the
    /// exact rules object it had. <see cref="ReadKeywordList"/> then reads a printed <i>list</i> -
    /// "has haste and shroud", "gets +1/+1 and has vigilance and reach" - because that is how the
    /// protective Equipment print what they do.
    /// </remarks>
    public static Rules? Read(CardDefinition definition) => Cache.GetOrAdd(definition, static definition =>
        HasConditionalGrants(definition) ? ReadClauses(definition)
        : ReadObservedShapes(definition) ?? ReadKeywordList(definition) ?? ReadEquipOnly(definition) ?? ReadClauses(definition));

    private static bool HasConditionalGrants(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => ReadConditionalGrant(field.Trim(), definition.Name) is not null);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CardDefinition, Rules?> CacheTable = new();
    private static class Cache
    {
        internal static Rules? GetOrAdd(CardDefinition definition, Func<CardDefinition, Rules?> read) =>
            CacheTable.TryGetValue(definition, out var cached) ? cached : Store(definition, read(definition));
        private static Rules? Store(CardDefinition definition, Rules? rules)
        {
            CacheTable.AddOrUpdate(definition, rules);
            return rules;
        }
    }

    // "Equipped creature gets +2/+2 and has protection from red and from blue." / "gets +1/+0 for each artifact you control":
    // one grant sentence of clauses (stats, a counted bonus, consumed keywords, color protection). Read last.
    [GeneratedRegex(@"\s*(?:<i>)?\([^()]*\)(?:</i>)?", RegexOptions.CultureInvariant)]
    private static partial Regex Reminder();

    [GeneratedRegex(@"\AAs long as equipped creature is (?<what>a Human or an Angel|a Human|an Angel|legendary), it (?<rest>.+)\.(?:\s+(?:<i>)?\([^()]+\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex EquippedHostConditional();

    [GeneratedRegex(@"\AAs long as it's your turn, equipped creature (?<rest>.+)\.(?:\s+(?:<i>)?\([^()]+\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex EquippedTurnConditional();

    private static ConditionalGrant? ReadConditionalGrant(string sentence, string name)
    {
        var text = Reminder().Replace(sentence, "").Trim();
        EquippedCondition condition;
        string rest;
        if (EquippedHostConditional().Match(text) is { Success: true } host)
        {
            var what = host.Groups["what"].Value;
            condition = what == "legendary"
                ? new EquippedCondition(EquippedConditionKind.HostSupertype, ["Legendary"])
                : new EquippedCondition(EquippedConditionKind.HostSubtype,
                    what == "a Human or an Angel" ? ["Human", "Angel"] : [what.StartsWith("a ", StringComparison.Ordinal) ? what[2..] : what[3..]]);
            rest = host.Groups["rest"].Value;
        }
        else if (EquippedTurnConditional().Match(text) is { Success: true } turn)
        {
            condition = new EquippedCondition(EquippedConditionKind.YourTurn, []);
            rest = turn.Groups["rest"].Value;
        }
        else return null;
        rest = rest.Replace("gets an additional ", "gets ", StringComparison.Ordinal);
        if (ReadGrantSentence("Equipped creature " + rest + ".", name) is not { } delta
            || delta.CantBlock || delta.CantAttack || delta.KeepsTapped || delta.Unblockable || delta.LosesFlying
            || delta.EveryCreatureType || delta.Evasion.Count > 0 || delta.ProtectionKeywords.Count > 0
            || delta.Counted is not null || delta.GrantsActivatedAbility || delta.WardCost is not null) return null;
        return new ConditionalGrant(delta.Power, delta.Toughness, delta.GrantedKeywords, condition);
    }

    [GeneratedRegex(@"(?:, and |, | and )(?=gets? [+-]|has |can't |can block |is unblockable|doesn't untap|is an? |loses |is every )", RegexOptions.CultureInvariant)]
    private static partial Regex ClauseBoundary();

    [GeneratedRegex(@"\Agets? (?<p>[+-]\d{1,2})/(?<t>[+-]\d{1,2})(?: for each (?<each>.+))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex GetsClause();

    [GeneratedRegex(@"protection from (?<c>white|blue|black|red|green)(?:,? and from (?<c>white|blue|black|red|green))*", RegexOptions.CultureInvariant)]
    private static partial Regex ProtectionList();

    internal static Rules? ReadGrantSentence(string sentence, string name)
    {
        // "Equipped creature [gets +P/+T and] has "<activated ability>"": the stats are this program's, the ability is
        // GrantedAbilities' (offered on the equipped creature).
        if (GrantedAbilities.IsAttachedGrant(sentence, "Equipped"))
            return GrantedAbilities.AttachedGrantStats(sentence) is { } stats
                ? ReadGrantSentence(stats, name) is { } statRules ? statRules with { GrantsActivatedAbility = true } : null
                : new Rules(0, 0, 0) { GrantsActivatedAbility = true };
        const string head = "Equipped creature ";
        // Reminder text is not rules text (CR 207.2), but it may only restate a granted keyword (checked below).
        var reminders = Reminder().Matches(sentence).Select(match => match.Value.Trim().Trim('(', ')')).ToArray();
        var text = Reminder().Replace(sentence, "").Trim();
        if (!text.StartsWith(head, StringComparison.Ordinal) || !text.EndsWith('.') || text.Contains('"') || text.Contains('(')) return null;
        int power = 0, toughness = 0;
        (int, int, ForEachCount.Count)? counted = null;
        var keywords = new List<string>();
        var protection = new List<string>();
        bool cantBlock = false, cantAttack = false, keepsTapped = false, unblockable = false;
        bool losesFlying = false, everyCreatureType = false;
        var extraBlocks = 0;
        string? wardCost = null;
        var evasion = new List<SelfEvasion.Restriction>();
        foreach (var clause in ClauseBoundary().Split(text[head.Length..^1]).Select(part => part.Trim()))
        {
            // "is a Knight in addition to its other types" (Job select equipment): the type addition
            // is read live from the definition by the type projection (EquipmentTypeGrants).
            if ((clause.StartsWith("is a ", StringComparison.Ordinal) || clause.StartsWith("is an ", StringComparison.Ordinal))
                && clause.EndsWith(" in addition to its other types", StringComparison.Ordinal)) continue;
            switch (clause)
            {
                case "can't block": cantBlock = true; continue;
                case "can't attack": cantAttack = true; continue;
                case "can't attack or block": cantAttack = cantBlock = true; continue;
                case "can't be blocked" or "is unblockable": unblockable = true; continue;
                case "doesn't untap during its controller's untap step": keepsTapped = true; continue;
                // "can't be blocked by more than one creature" (Wolfrider's Saddle): the ceiling is
                // enforced where blockers are declared (MagicRules.MaxBlockersFor over attached Equipment).
                case "can't be blocked by more than one creature": continue;
                case "can block an additional creature each combat": extraBlocks++; continue;
                // "loses flying" (Colossus Hammer) / "is every creature type" (Amorphous Axe, Runed Stalactite).
                case "loses flying": losesFlying = true; continue;
                case "is every creature type": everyCreatureType = true; continue;
                case "is indestructible": keywords.Add(MagicKeywords.Indestructible); continue;
            }
            if (clause.StartsWith("can't be blocked ", StringComparison.Ordinal))
            {
                if (SelfEvasion.Read("", $"This creature {clause}.") is not { } restriction) return null;
                evasion.Add(restriction);
                continue;
            }
            if (GetsClause().Match(clause) is { Success: true } gets)
            {
                var p = int.Parse(gets.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                var t = int.Parse(gets.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                if (!gets.Groups["each"].Success) { power += p; toughness += t; continue; }
                if (counted is not null || ForEachCount.Read(gets.Groups["each"].Value, name) is not { } count) return null;
                counted = (p, t, count);
                continue;
            }
            if (!clause.StartsWith("has ", StringComparison.Ordinal)) return null;
            var list = clause["has ".Length..];
            if (ProtectionList().Match(list) is { Success: true } colors)
            {
                protection.AddRange(colors.Groups["c"].Captures.Select(capture => MagicKeywords.ProtectionColors.From(capture.Value)));
                list = (list[..colors.Index] + list[(colors.Index + colors.Length)..]).Trim().Trim(',').Trim();
                if (list.StartsWith("and ", StringComparison.Ordinal)) list = list[4..];
                if (list.EndsWith(" and", StringComparison.Ordinal)) list = list[..^4];
                list = list.Trim().Trim(',').Trim();
                if (list.Length == 0) continue;
            }
            if (!Ward.TrySplitKeywordList(list, out var remainingList, out var cost)) return null;
            if (cost is not null)
            {
                if (wardCost is not null) return null;
                wardCost = cost;
            }
            if (string.IsNullOrWhiteSpace(remainingList)) continue;
            if (KeywordGrants.Parse(remainingList, ConsumedKeywordGrants) is not { Count: > 0 } read
                || read.Any(keyword => !ConsumedKeywordGrants.Contains(keyword, StringComparer.OrdinalIgnoreCase))) return null;
            keywords.AddRange(read);
        }
        if (keywords.Count == 0 && protection.Count == 0 && counted is null && power == 0 && toughness == 0
            && !cantBlock && !cantAttack && !keepsTapped && !unblockable && evasion.Count == 0
            && !losesFlying && !everyCreatureType && extraBlocks == 0 && wardCost is null) return null;
        if (reminders.Any(reminder => !KeywordGrants.ReminderIsKnown(reminder.Replace("<i>", "").Replace("</i>", "").Trim().Trim('(', ')'), keywords)))
            return null;
        return new Rules(0, power, toughness)
        {
            GrantedKeywords = keywords.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            ProtectionKeywords = protection.Distinct().ToArray(),
            Counted = counted,
            CantBlock = cantBlock,
            CantAttack = cantAttack,
            KeepsTapped = keepsTapped,
            Unblockable = unblockable,
            Evasion = evasion,
            LosesFlying = losesFlying,
            EveryCreatureType = everyCreatureType,
            WardCost = wardCost,
            ExtraBlocks = extraBlocks,
        };
    }

    private static Rules? ReadClauses(CardDefinition definition)
    {
        if (!IsEquipment(definition) || definition.HasType(MagicCardTypes.Creature) || AuraAttachment.IsAura(definition)
            || Fields(definition) is not { } fields
            || fields.Select(field => EquipCost().Match(field)).FirstOrDefault(match => match.Success) is not { Success: true } equip
            || !TryEquipPrice(equip, out var cost, out var equipColors))
            return null;
        var conditionals = new List<ConditionalGrant>();
        foreach (var field in fields)
        {
            var trimmed = field.Trim();
            if (!trimmed.StartsWith("As long as equipped creature", StringComparison.Ordinal)
                && !trimmed.StartsWith("As long as it's your turn, equipped creature", StringComparison.Ordinal)) continue;
            if (ReadConditionalGrant(trimmed, definition.Name) is not { } conditional)
            {
                if (CombatDamageStatics.IsLine(trimmed, definition.Name)) continue;
                return null;
            }
            conditionals.Add(conditional);
        }
        var grantField = fields.FirstOrDefault(field => field.StartsWith("Equipped ", StringComparison.Ordinal));
        Rules rules;
        if (grantField is not null)
        {
            if (ReadGrantSentence(grantField, definition.Name) is not { } read) return null;
            rules = read;
        }
        else if (conditionals.Count > 0) rules = new Rules(0, 0, 0);
        else return null;
        return rules with { EquipCost = cost, EquipColors = equipColors, Conditional = conditionals };
    }

    /// <summary>The face-up Equipment attached to this creature, with conditional grants evaluated for it.</summary>
    internal static IEnumerable<Rules> AttachedRules(MatchState state, CardInstanceId host) => AttachedEquipmentRules(state, host);

    private static Rules[] AttachedEquipmentRules(MatchState state, CardInstanceId host)
    {
        if (state.Cards.TryGet(host) is not { } hostCard) return [];
        var active = new List<Rules>();
        foreach (var equipment in state.Battlefields)
        {
            if (equipment.IsFaceDown || equipment.AttachedTo != host || equipment.Id == host) continue;
            var definition = state.Cards.GetDefinition(equipment.Id);
            if (!IsEquipment(definition) || (Read(definition) ?? GoadingEquipment.RulesOf(definition)) is not { } rules) continue;
            active.Add(ApplyConditionals(rules, state, hostCard));
        }
        return active.ToArray();
    }

    private static Rules ApplyConditionals(Rules rules, MatchState state, CardInstance host)
    {
        if (rules.Conditional.Count == 0) return rules;
        var power = rules.Power;
        var toughness = rules.Toughness;
        var keywords = rules.GrantedKeywords.ToList();
        foreach (var conditional in rules.Conditional)
        {
            if (!conditional.Holds(state, host)) continue;
            power += conditional.Power;
            toughness += conditional.Toughness;
            keywords.AddRange(conditional.Keywords);
        }
        return rules with
        {
            Power = power, Toughness = toughness,
            GrantedKeywords = keywords.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            Conditional = [],
        };
    }

    internal static Rules? ActiveRules(MatchState state, CardInstance equipment, CardInstanceId host)
    {
        if (state.Cards.TryGet(equipment.Id) is null || !IsEquipment(state.Cards.GetDefinition(equipment.Id))
            || Read(state.Cards.GetDefinition(equipment.Id)) is not { } rules
            || state.Cards.TryGet(host) is not { } hostCard) return null;
        return ApplyConditionals(rules, state, hostCard);
    }

    /// <summary>"Equipped creature can't be blocked." (CR 509.1b)</summary>
    internal static bool MakesUnblockable(MatchState state, CardInstanceId host) =>
        AttachedRules(state, host).Any(rules => rules.Unblockable);

    /// <summary>The ward costs attached Equipment grant this host right now (CR 702.21).</summary>
    internal static IEnumerable<(string Cost, CardInstanceId Source)> WardGrantsFor(MatchState state, CardInstanceId host)
    {
        if (state.Cards.TryGet(host) is not { Zone.Kind: ZoneKind.Battlefield } hostCard) yield break;
        foreach (var equipment in state.Battlefields)
        {
            if (equipment.IsFaceDown || equipment.AttachedTo != host || equipment.Id == host) continue;
            var definition = state.Cards.GetDefinition(equipment.Id);
            if (!IsEquipment(definition) || Read(definition) is not { } rules
                || ApplyConditionals(rules, state, hostCard).WardCost is not { } cost) continue;
            yield return (cost, equipment.Id);
        }
    }

    /// <summary>"loses flying" from attached Equipment (Colossus Hammer); CR 613.1f removal.</summary>
    internal static bool LosesFlyingAttached(MatchState state, CardInstanceId host) =>
        AttachedRules(state, host).Any(rules => rules.LosesFlying);

    /// <summary>"is every creature type" from attached Equipment (Amorphous Axe, Runed Stalactite).</summary>
    internal static bool MakesEveryCreatureType(MatchState state, CardInstanceId host) =>
        AttachedRules(state, host).Any(rules => rules.EveryCreatureType);

    /// <summary>The color protection the face-up Equipment attached to this permanent grant it.</summary>
    internal static IEnumerable<string> ProtectionGrants(MatchState state, CardInstanceId host) =>
        AttachedRules(state, host).SelectMany(rules => rules.ProtectionKeywords);

    /// <summary>
    /// The fields of an Equipment with exactly one "Equip {N}" field and at most one "Equipped creature ..." grant field.
    /// Every other field is an ability of the permanent and must be read by the shared reader (OracleInterpreter skips only
    /// <see cref="IsProgramLine"/>), so an unread rider still keeps the card unsupported.
    /// </summary>
    private static string[]? Fields(CardDefinition definition)
    {
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).Where(field => field.Length > 0).ToArray();
        if (fields.Length < 2 || fields.Count(field => EquipCost().IsMatch(field)) != 1
            || fields.Count(field => field.StartsWith("Equipped ", StringComparison.OrdinalIgnoreCase)) > 1)
            return null;
        return fields;
    }

    /// <summary>"Equip {N}" plus abilities of the Equipment itself, and no grant to the equipped creature.</summary>
    private static Rules? ReadEquipOnly(CardDefinition definition)
    {
        if (!IsEquipment(definition) || definition.HasType(MagicCardTypes.Creature) || AuraAttachment.IsAura(definition)
            || Fields(definition) is not { } fields
            || fields.Any(field => field.StartsWith("Equipped ", StringComparison.OrdinalIgnoreCase)
                || field.TrimStart().StartsWith("As long as equipped creature", StringComparison.Ordinal)
                || field.TrimStart().StartsWith("As long as it's your turn, equipped creature", StringComparison.Ordinal))
            || fields.Select(field => EquipCost().Match(field)).FirstOrDefault(match => match.Success) is not { Success: true } equip
            || !TryEquipPrice(equip, out var cost, out var equipColors))
            return null;
        return new Rules(cost, 0, 0) { EquipColors = equipColors };
    }

    /// <summary>The printed Equip cost ("{1}{W}") and its reminder of the one Equip field, for the classifier's exact check.</summary>
    internal static (string Cost, string Reminder)? EquipField(CardDefinition definition) =>
        Fields(definition)?.Select(field => EquipCost().Match(field)).FirstOrDefault(match => match.Success) is { Success: true } equip
            ? (equip.Groups["cost"].Value.StartsWith('{') ? equip.Groups["cost"].Value : "{" + equip.Groups["cost"].Value + "}", equip.Value[(equip.Groups["cost"].Index + equip.Groups["cost"].Length)..].Trim().TrimEnd('.').Trim())
            : null;

    /// <summary>The Equip cost and the grant field, which EquipmentAttachment reads instead of the shared ability reader.</summary>
    internal static bool IsProgramLine(string line, string name = "")
    {
        var text = line.Trim();
        return EquipCost().IsMatch(text) || IsQualifiedEquipLine(text) || GoadingEquipment.IsLine(text) || EquippedStats().IsMatch(text) || EquippedKeyword().IsMatch(text)
            || ReadConditionalGrant(text, name) is not null
            || ReadGrantSentence(text, name) is not null
            || EquippedGrantList().Match(text) is { Success: true } grant && KeywordGrants.Parse(grant.Groups["keywords"].Value) is { Count: > 0 } keywords
                && KeywordGrants.ReminderIsKnown(grant.Groups["reminder"].Value, keywords);
    }

    private static Rules? ReadObservedShapes(CardDefinition definition)
    {
        if (!IsEquipment(definition) || definition.HasType(MagicCardTypes.Creature)
            || AuraAttachment.IsAura(definition))
            return null;
        if (Fields(definition) is not { } fields)
            return null;
        var stats = fields.Select(field => EquippedStats().Match(field)).FirstOrDefault(match => match.Success);
        var equip = fields.Select(field => EquipCost().Match(field)).FirstOrDefault(match => match.Success);
        var keywordOnly = fields.Select(field => EquippedKeyword().Match(field)).FirstOrDefault(match => match.Success);
        var power = 0;
        var toughness = 0;
        if ((stats is null && keywordOnly is null) || equip is null
            || (stats is not null && (!int.TryParse(stats.Groups["power"].Value, NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out power)
                || !int.TryParse(stats.Groups["toughness"].Value, NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out toughness)))
            || !TryEquipPrice(equip, out var cost, out var equipColors))
            return null;
        var grant = stats ?? keywordOnly!;
        var keyword = grant.Groups["keyword"].Value;
        // The only compound grant here is the whole observed keyword-only Flying/Haste sentence.
        var flyingHaste = grant.Groups["flyingHaste"].Success;
        if (flyingHaste && !string.Equals(keyword, MagicKeywords.Flying, StringComparison.OrdinalIgnoreCase))
            return null;
        // Only the observed reach reminder is accepted; it never supplies the executable keyword.
        if (grant.Groups["reminder"].Success && !string.Equals(keyword, MagicKeywords.Reach, StringComparison.OrdinalIgnoreCase))
            return null;
        return new Rules(cost, power, toughness)
        {
            EquipColors = equipColors,
            GrantsFlying = string.Equals(keyword, MagicKeywords.Flying, StringComparison.OrdinalIgnoreCase),
            GrantsReach = string.Equals(keyword, MagicKeywords.Reach, StringComparison.OrdinalIgnoreCase),
            GrantsVigilance = string.Equals(keyword, MagicKeywords.Vigilance, StringComparison.OrdinalIgnoreCase),
            GrantsHaste = flyingHaste || string.Equals(keyword, MagicKeywords.Haste, StringComparison.OrdinalIgnoreCase),
        };
    }

    // "creatures?" for the Commander 2016 Sunforger typo printing ("Equipped creatures gets +4/+0.").
    [GeneratedRegex(@"^Equipped creatures? gets? (?<power>[+-]\d+)/(?<toughness>[+-]\d+)(?: and has (?<keyword>flying|reach|vigilance|haste))?\.(?:\s+(?:<i>)?\((?<reminder>It can block creatures with flying\.)\)(?:</i>)?)?$", RegexOptions.IgnoreCase)]
    private static partial Regex EquippedStats();

    [GeneratedRegex(@"^Equipped creature has (?<keyword>flying|reach|vigilance|haste)(?<flyingHaste> and haste)?\.(?:\s+(?:<i>)?\((?<reminder>It can block creatures with flying\.)\)(?:</i>)?)?$", RegexOptions.IgnoreCase)]
    private static partial Regex EquippedKeyword();

    // Reminder text is optional, but executable tails, restrictions and alternative costs are not.
    // A named form ("Gae Bolg -- Equip {4}", Job select equipment) prices the same equip ability.
    [GeneratedRegex(@"^(?:(?<name>.+?) -- )?Equip (?<cost>(?:\{(?:\d+|[WUBRG])\})+|\d{1,2})(?:\s+(?:<i>)?\([^()]*\)(?:</i>)?)?\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex EquipCost();

    /// <summary>"{2}", "{1}{W}", "{W}{W}": the generic part and the colored symbols of an Equip cost.</summary>
    private static bool TryEquipPrice(Match equip, out int generic, out MagicColors[] colors)
    {
        generic = 0;
        colors = [];
        var list = new List<MagicColors>();
        // Early printings: "Equip 4".
        if (!equip.Groups["cost"].Value.StartsWith('{'))
            return int.TryParse(equip.Groups["cost"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out generic);
        foreach (Match symbol in Regex.Matches(equip.Groups["cost"].Value, @"\{([^}]+)\}"))
        {
            var text = symbol.Groups[1].Value;
            if (char.IsDigit(text[0]))
            {
                if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)) return false;
                try { generic = checked(generic + amount); }
                catch (OverflowException) { return false; }
                continue;
            }
            MagicColors? color = text.ToUpperInvariant() switch
            {
                "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black, "R" => MagicColors.Red,
                "G" => MagicColors.Green, _ => null,
            };
            if (color is null) return false;
            list.Add(color.Value);
        }
        colors = list.ToArray();
        return true;
    }

    /// <summary>"Equipped creature has A and B." / "Equipped creature gets +1/+1 and has A, B, and C."</summary>
    /// <remarks>
    /// No reminder clause here on purpose: the one this engine has seen is the reach reminder, and it
    /// belongs to the single-keyword reading above. A list with a parenthesis next to it is a sentence
    /// this reader has not observed and therefore does not guess.
    /// </remarks>
    [GeneratedRegex(
        @"^Equipped creature (?:gets? (?<power>[+-]\d+)/(?<toughness>[+-]\d+) and )?has (?<keywords>[A-Za-z, and]+)\.(?:\s+(?:<i>)?\((?<reminder>[^()]*)\)(?:</i>)?)?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex EquippedGrantList();

    /// <summary>
    /// The functional reminder text each consumed keyword is known to print, across the wordings the
    /// catalogue actually contains.
    /// </summary>
    /// <remarks>
    /// A reminder is not a rule, so the only thing it may do here is confirm a keyword the sentence
    /// already granted. Every clause of the parenthesis must be one of these and name a granted
    /// keyword; anything else - a trample reminder, an "as though" note, a restriction - refuses the
    /// Equipment. That keeps the parenthesis from becoming a place where unread text hides inside a
    /// card that then counts as supported.
    /// </remarks>

    /// <summary>
    /// Reads a printed keyword list, refusing the Equipment when any item is not a keyword the rules
    /// module consults on an attached permanent.
    /// </summary>
    private static Rules? ReadKeywordList(CardDefinition definition)
    {
        if (!IsEquipment(definition) || definition.HasType(MagicCardTypes.Creature)
            || AuraAttachment.IsAura(definition))
            return null;
        if (Fields(definition) is not { } fields)
            return null;
        // FirstOrDefault over Match is nullable in fact even where the type says otherwise: no field
        // matching at all yields null, and a failed match has no named groups to read.
        if (fields.Select(field => EquipCost().Match(field)).FirstOrDefault(match => match.Success)
                is not { Success: true } equip
            || fields.Select(field => EquippedGrantList().Match(field)).FirstOrDefault(match => match.Success)
                is not { Success: true } grant)
            return null;
        if (!TryEquipPrice(equip, out var cost, out var equipColors))
            return null;

        var power = 0;
        var toughness = 0;
        if (grant.Groups["power"].Success
            && (!int.TryParse(grant.Groups["power"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out power)
                || !int.TryParse(grant.Groups["toughness"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out toughness)))
            return null;

        IReadOnlyList<string>? keywords = KeywordGrants.Parse(grant.Groups["keywords"].Value);
        if (keywords is null) return null;

        if (keywords.Count == 0)
            return null;
        // A one-word sentence still reaches here when its keyword is outside the old closed set -
        // "Equipped creature gets +3/+0 and has trample." - and the old reading runs first, so a card
        // both readings could describe is always read by the original one.

        if (!KeywordGrants.ReminderIsKnown(grant.Groups["reminder"].Value, keywords))
            return null;

        return new Rules(cost, power, toughness)
        {
            EquipColors = equipColors,
            GrantedKeywords = keywords,
            GrantsFlying = keywords.Contains(MagicKeywords.Flying, StringComparer.OrdinalIgnoreCase),
            GrantsReach = keywords.Contains(MagicKeywords.Reach, StringComparer.OrdinalIgnoreCase),
            GrantsVigilance = keywords.Contains(MagicKeywords.Vigilance, StringComparer.OrdinalIgnoreCase),
            GrantsHaste = keywords.Contains(MagicKeywords.Haste, StringComparer.OrdinalIgnoreCase),
        };
    }

    public static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost = null)
    {
        if ((Read(definition) ?? GoadingEquipment.RulesOf(definition)) is not { } rules)
            return null;
        return new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new AuraStatBonus(rules.Power, rules.Toughness) },
            definition.OracleText);
    }

    public static ActivatedAbility? ReadAbility(CardDefinition definition)
    {
        if (Read(definition) is not { } rules)
            return null;
        return new ActivatedAbility($"{definition.Id}:equip", "Equip",
            new ICost[] { new MagicManaCost(new(rules.EquipCost, rules.EquipColors.ToArray())) },
            new ITargetSpec[] { MagicTargets.Creature }, new IEffect[] { new EquipEffect() },
            definition.OracleText, canActivateOnSelf: false);
    }

    /// <summary>
    /// "Equip legendary creature {3}", "Equip Knight {1}", "Equip Shaman, Warlock, or Wizard {1}", "Equip creature token {1}"
    /// (CR 702.6c): a further equip ability that may target only a creature you control with that quality. It is an equip
    /// ability (CR 702.6d: equip cost changes apply), any of several may be activated (CR 702.6e), and the quality restricts
    /// only the target, not what the Equipment may be attached to. Registered only beside an Equipment whose plain fields
    /// <see cref="Read"/> reads, in printed order, with ids "...:equip-q1", "...:equip-q2".
    /// </summary>
    public static IReadOnlyList<ActivatedAbility> ReadQualifiedAbilities(CardDefinition definition)
    {
        if (Read(definition) is null) return [];
        var list = new List<ActivatedAbility>();
        foreach (var field in definition.OracleText.Split('$').Select(field => field.Trim()))
        {
            if (QualifiedEquipCost().Match(field) is not { Success: true } match || ReadQuality(match.Groups["quality"].Value) is not { } quality
                || !TryEquipPrice(match, out var cost, out var colors))
                continue;
            list.Add(new ActivatedAbility($"{definition.Id}:equip-q{list.Count + 1}", "Equip " + quality.Text,
                new ICost[] { new MagicManaCost(new(cost, colors)) },
                new ITargetSpec[] { MagicTargets.Creature }, new IEffect[] { new EquipEffect(quality) },
                definition.OracleText, canActivateOnSelf: false));
        }
        return list;
    }

    /// <summary>The quality of a qualified equip ability: "legendary creature", "creature token" or creature types.</summary>
    internal static EquipQuality? ReadQuality(string quality)
    {
        if (quality == "legendary creature")
            return new(quality, (state, id) => MagicRules.HasCurrentSupertype(state, id, "Legendary"));
        if (quality == "creature token")
            return new(quality, (state, id) => state.Cards.TryGet(id) is { IsToken: true });
        var types = quality.Replace(", or ", ", ", StringComparison.Ordinal).Replace(" or ", ", ", StringComparison.Ordinal)
            .Split(", ", StringSplitOptions.RemoveEmptyEntries);
        var canonical = new List<string>();
        foreach (var type in types)
        {
            if (!CreatureTypes.Canonical.TryGetValue(CreatureTypes.Normalize(type), out var known)) return null;
            canonical.Add(known);
        }
        return canonical.Count == 0 ? null
            : new(quality, (state, id) => canonical.Any(type => MagicRules.HasCurrentSubtype(state, id, type)));
    }

    internal static bool IsQualifiedEquipLine(string line) =>
        QualifiedEquipCost().Match(line.Trim()) is { Success: true } match && ReadQuality(match.Groups["quality"].Value) is not null;

    [GeneratedRegex(@"^Equip (?<quality>legendary creature|creature token|[A-Z][a-z]+(?:(?:, [A-Z][a-z]+)*,? or [A-Z][a-z]+)?) (?<cost>(?:\{(?:\d+|[WUBRG])\})+)(?:\s+(?:<i>)?\([^()]*\)(?:</i>)?)?\.?$")]
    private static partial Regex QualifiedEquipCost();

    /// <summary>CR 611.3: derive the grant from live face-up attachments, never stamp it on the host.</summary>
    public static bool GrantsFlying(MatchState state, CardInstanceId host) =>
        GrantsKeyword(state, host, MagicKeywords.Flying);

    public static bool GrantsKeyword(MatchState state, CardInstanceId host, string keyword) =>
        ConsumedKeywordGrants.Contains(keyword, StringComparer.OrdinalIgnoreCase)
        && state.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield } hostCard
        && (state.Battlefields.Any(equipment => !equipment.IsFaceDown && equipment.AttachedTo == host
            && equipment.Id != host && Read(state.Cards.GetDefinition(equipment.Id)) is { } rules
            && !LoseSourceKeywordEffect.PrecedesLoss(equipment, keyword) && ApplyConditionals(rules, state, hostCard).Grants(keyword))
            // "During your turn, equipped creature has flying." (Dragoon's Lance): a conditional grant
            // on the Equipment's own line, held only on the equipped creature's controller's turn.
            || state.Battlefields.Any(equipment => !equipment.IsFaceDown && equipment.AttachedTo == host && equipment.Id != host
                && state.ActivePlayer == state.Cards.Get(host).Controller
                && state.Cards.GetDefinition(equipment.Id).OracleText.Split('$')
                    .Any(line => line.Trim().TrimEnd('.').Equals($"During your turn, equipped creature has {keyword}", StringComparison.OrdinalIgnoreCase))));

    /// <summary>
    /// An effect attaches this Equipment to a creature it names without targeting it ("attach ~ to it"): only a permanent
    /// Equipment that is not a creature, onto another creature on the battlefield (CR 301.5c); otherwise nothing changes.
    /// </summary>
    internal static void AttachByEffect(MatchState state, CardInstanceId equipmentId, CardInstanceId host)
    {
        if (state.Cards.TryGet(equipmentId) is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } equipment || host == equipmentId
            || state.Cards.TryGet(host) is not { Zone.Kind: ZoneKind.Battlefield } || !IsEquipment(state.Cards.GetDefinition(equipmentId))
            || MagicRules.HasCurrentType(state, equipmentId, MagicCardTypes.Creature) || !MagicRules.HasCurrentType(state, host, MagicCardTypes.Creature))
            return;
        if (equipment.AttachedTo != host) LoseSourceKeywordEffect.OnAttachmentChanged(equipment);
        equipment.AttachedTo = host;
    }

    public static bool CanTargetHost(MatchState state, PlayerId controller, CardInstanceId host,
        CardInstance equipment) => host != equipment.Id
        && state.Cards.TryGet(host)?.Controller == controller
        && AuraAttachment.CanTargetHost(state, controller, host, state.Cards.GetDefinition(equipment.Id));
}

/// <summary>The quality an "Equip [quality]" ability asks of its target (CR 702.6c).</summary>
internal sealed record EquipQuality(string Text, Func<MatchState, CardInstanceId, bool> Admits);

/// <summary>Equip moves the existing relationship only when its paid activation resolves.</summary>
public sealed class EquipEffect : EffectComponent
{
    public EquipEffect() { }

    internal EquipEffect(EquipQuality quality) => Quality = quality;

    /// <summary>"Equip legendary creature {3}" (CR 702.6c): the target must have this quality, on activation and on resolution.</summary>
    internal EquipQuality? Quality { get; }

    /// <summary>Whether this equip ability may target the creature: always for plain Equip, only with the quality otherwise.</summary>
    internal bool Admits(MatchState state, CardInstanceId target) => Quality is null || Quality.Admits(state, target);

    // (AttachByEffect below is the same attachment for an effect that names its creature without targeting it.)
    public override string Id => Quality is null ? "equipment:attach" : "equipment:attach:" + Quality.Text;
    public override string Describe() => Quality is null ? "attach this Equipment to target creature you control"
        : $"attach this Equipment to target {Quality.Text} you control";

    public override void Resolve(EffectContext context)
    {
        var source = context.State.Cards.TryGet(context.Resolution.Source);
        if (source is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false }
            || context.Targets.Count != 1)
            return;
        var definition = context.State.Cards.GetDefinition(source.Id);
        if (!EquipmentAttachment.IsEquipment(definition)
            || MagicRules.HasCurrentType(context.State, source.Id, MagicCardTypes.Creature)
            || !EquipmentAttachment.CanTargetHost(context.State, context.Controller, context.Targets[0], source)
            || !Admits(context.State, context.Targets[0]))
            return;
        if (source.AttachedTo != context.Targets[0]) LoseSourceKeywordEffect.OnAttachmentChanged(source);
        source.AttachedTo = context.Targets[0];
    }
}

/// <summary>
/// "you may attach ~ to it" under an entry watcher (Hero's Blade, Sai of the Shinobi): this Equipment becomes attached to the
/// arriving creature, the trigger's event object (an effect's attachment, not the equip ability, CR 301.5c).
/// </summary>
internal sealed class AttachSourceToEventObjectEffect : EffectComponent
{
    public override string Id => "equipment:attach-event-object";
    public override string Describe() => "attach this Equipment to that creature";

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.EventController is not { Object: var id }) return;
        EquipmentAttachment.AttachByEffect(context.State, context.Resolution.Source, id);
    }
}

/// <summary>
/// "create a 1/1 white Soldier creature token, then attach ~ to it." (Ancestral Blade): the token is created and this Equipment
/// becomes attached to it.
/// </summary>
internal sealed class CreateTokenThenAttachSourceEffect(string tokenDefinitionId) : EffectComponent, IDeclaresCardDependency
{
    internal string TokenDefinitionId { get; } = tokenDefinitionId;
    public IEnumerable<string> DefinitionIds { get { yield return TokenDefinitionId; } }
    public override string Id => $"token-attach:{TokenDefinitionId}";
    public override string Describe() => $"create a {TokenDefinitionId} token, then attach this Equipment to it";

    public override void Resolve(EffectContext context)
    {
        var token = context.Runtime.CreateToken(TokenDefinitionId, context.Controller, ZoneId.Battlefield);
        context.Log($"Create a {context.State.Cards.GetDefinition(token.Id).Name} token.");
        EquipmentAttachment.AttachByEffect(context.State, context.Resolution.Source, token.Id);
    }
}
