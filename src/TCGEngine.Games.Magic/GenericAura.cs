// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// An "Enchant creature" Aura whose static text is one or more "Enchanted creature [gets +P/+T] [and] [has &lt;keywords&gt;]."
/// fields and whose remaining fields are ordinary permanent abilities (Griffin Guide's death trigger, Knightly Valor's entry
/// token, Flash).
/// </summary>
/// <remarks>
/// The spell attaches the Aura to its target (CR 303.4f); the bonus and the keywords are read from the board through
/// AttachedAuraBonus and AuraAttachment.GrantsKeyword while the Aura is attached to a legal host. The other fields are read by
/// the ordinary ability readers, and the Aura is only admitted when every one of them was read (DeckAuditor via
/// ImportedTextCoverage).
/// </remarks>
internal static partial class GenericAura
{
    [GeneratedRegex(@"\AEnchant (?<what>artifact, creature, or planeswalker|artifact or non-Aura enchantment|artifact or creature|artifact or enchantment|artifact creature|artifact or land|creature or Vehicle|creature|artifact|land|permanent|enchantment)(?<ctrl> an opponent controls| you control)?\.?(?:\s+(?:<i>)?\([^()]+\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex EnchantCreature();

    [GeneratedRegex(@"\AEnchanted creature (?:gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3})(?: and has (?<kw>[a-z0-9{}, ]+))?|has (?<kw2>[a-z0-9{}, ]+))\.(?:\s+(?:<i>)?\([^()]+\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex StaticField();

    // "Enchanted permanent gets +1/+1 and has lifelink." on an "Enchant creature or Vehicle" Aura (Roadside Assistance).
    [GeneratedRegex(@"\AEnchanted permanent (?:gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3})(?: and has (?<kw>[a-z0-9{}, ]+))?|has (?<kw2>[a-z0-9{}, ]+))\.(?:\s+(?:<i>)?\([^()]+\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex PermanentStaticField();

    // "Enchanted land has shroud." / "Enchanted artifact gets +1/+1.": the host-noun static form.
    [GeneratedRegex(@"\AEnchanted (?<subj>creature|land|artifact|enchantment|permanent) (?:gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3})(?: and has (?<kw>[a-z0-9{}, ]+))?|has (?<kw2>[a-z0-9{}, ]+))\.(?:\s+(?:<i>)?\([^()]+\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex HostStaticField();

    [GeneratedRegex(@"\AEnchanted creature (?:can't be blocked|is unblockable)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex UnblockableField();

    [GeneratedRegex(@"\AEnchanted creature (?<rest>can't be blocked except by .+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex EvasionField();

    [GeneratedRegex(@"\AEnchanted creature can't be blocked by more than one creature\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex MaxOneBlockerField();

    [GeneratedRegex(@"\AEnchanted creature can't be the target of spells or abilities your opponents control\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HexproofField();

    [GeneratedRegex(@"\AEnchanted creature can't be the target of spells or abilities\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ShroudField();

    [GeneratedRegex(@"\AEnchanted creature can block only creatures with flying\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex BlocksOnlyFlyingField();

    [GeneratedRegex(@"\AEnchanted creature loses flying\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LosesFlyingField();

    // "Enchanted permanent can't attack or block, and its activated abilities can't be activated." (Petrify).
    [GeneratedRegex(@"\AEnchanted permanent (?:gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3}) and )?(?<r>can't attack or block|can't block|can't attack)(?<act>, and its activated abilities can't be activated(?: unless they're mana abilities)?)?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PermanentRestrictionField();

    /// <summary>Whether an "Enchanted &lt;subject&gt;" field can speak of this host: "permanent" always can,
    /// otherwise the subject must be one of the host's nouns ("artifact or creature" takes creature).</summary>
    internal static bool HostAcceptsSubject(string host, string subject)
    {
        if (subject == "permanent") return true;
        var baseHost = host.EndsWith(" an opponent controls", StringComparison.Ordinal) ? host[..^" an opponent controls".Length]
            : host.EndsWith(" you control", StringComparison.Ordinal) ? host[..^" you control".Length] : host;
        return baseHost.Split([" or ", ", "], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Any(noun => noun.Equals(subject, StringComparison.OrdinalIgnoreCase));
    }

    internal sealed record Program(int Power, int Toughness, IReadOnlyList<string> Keywords)
    {
        /// <summary>"Enchanted creature doesn't untap during its controller's untap step." (MagicRules.UntapAll)</summary>
        internal bool KeepsTapped { get; init; }

        /// <summary>"Enchant creature you control": the host must be controlled by the Aura's controller (CR 303.4d).</summary>
        internal bool YouControl { get; init; }

        /// <summary>"You control enchanted creature." (AuraControl)</summary>
        internal bool TakesControl { get; init; }

        /// <summary>"Enchanted creature can't attack[ or block]." (MagicRules.ValidateAttack)</summary>
        internal bool CantAttack { get; init; }

        /// <summary>"Enchanted creature can't block." / "can't attack or block." (MagicRules.CanBlock)</summary>
        internal bool CantBlock { get; init; }

        /// <summary>"... and its activated abilities can't be activated." (MagicRules.GetCurrentActivatedAbilities)</summary>
        internal bool NoActivatedAbilities { get; init; }

        /// <summary>"Enchanted permanent's activated abilities can't be activated unless they're mana abilities." (Faith's Fetters)</summary>
        internal bool NoActivatedUnlessMana { get; init; }

        /// <summary>"This effect doesn't remove ~." (CR 702.16n): its own protection grant never detaches this Aura.</summary>
        internal bool KeepsItself { get; init; }

        /// <summary>"Enchanted creature can't attack you or a planeswalker you control." (MagicRules.ValidateAttack, CR 508.1c)</summary>
        internal bool CantAttackController { get; init; }

        /// <summary>The enchant restriction's noun: "creature" (default), "artifact", "land", "permanent" or "enchantment".</summary>
        internal string Host { get; init; } = "creature";

        /// <summary>"... as long as ..." grants (Predator's Gambit, the Runemarks): evaluated live
        /// against the board by <see cref="ConditionHolds"/>.</summary>
        internal IReadOnlyList<ConditionalGrant> ConditionalGrants { get; init; } = [];

        /// <summary>"Enchanted creature is goaded." (the Impetus cycle): its goad combat requirement
        /// applies through Goad.RequiresAttack/Goad.Goaders and is validated with the other
        /// "attacks each combat if able" requirements. Goad does not restrict blocking (CR 701.15b).</summary>
        internal bool Goaded { get; init; }

        /// <summary>"Enchanted creature must be blocked if able." (Predatory Impetus; LureRequirement).</summary>
        internal bool MustBeBlocked { get; init; }

        /// <summary>"Enchanted creature can't be blocked." / "is unblockable." (MagicRules.EvasionBlockRestriction).</summary>
        internal bool Unblockable { get; init; }

        /// <summary>"Enchanted creature can't be blocked except by ..." (MagicRules.EvasionBlockRestriction).</summary>
        internal IReadOnlyList<SelfEvasion.Restriction> Evasion { get; init; } = [];

        /// <summary>"Enchanted creature can block only creatures with flying." (MagicRules.EvasionBlockRestriction).</summary>
        internal bool CanBlockOnlyFlying { get; init; }

        /// <summary>"Enchanted creature has ward {2}." (MagicRules.CollectBecameTargetTriggers / GrantedAbilities).</summary>
        internal string? WardCost { get; init; }

        /// <summary>"Enchanted creature loses flying." (CR 613.1f, MagicRules.HasBlockingKeyword).</summary>
        internal bool LosesFlying { get; init; }

        /// <summary>"Enchanted creature can't be blocked by more than one creature." (MagicRules.MaxBlockersFor).</summary>
        internal bool MaxOneBlocker { get; init; }
    }

    internal enum AuraConditionKind { OnlyCreatureControlled, ControlColorPermanent, GraveyardSeven, HostUntapped, HostColor, BlockingAndSnowLand, AnotherCreatureControlled, HostIsCreature, HostSubtype, HostLegendary, AnotherAuraAttached, EnteredThisTurn, HandEmpty, GraveyardCardTypesFour }

    internal sealed record AuraCondition(AuraConditionKind Kind, IReadOnlyList<string> Words);

    internal sealed record ConditionalGrant(int Power, int Toughness, IReadOnlyList<string> Keywords, AuraCondition Condition);

    private static AuraCondition? ParseCondition(string text)
    {
        var t = text.Trim();
        if (t == "its controller controls no other creatures") return new(AuraConditionKind.OnlyCreatureControlled, []);
        if (t == "its controller controls another creature") return new(AuraConditionKind.AnotherCreatureControlled, []);
        if (t == "seven or more cards are in your graveyard") return new(AuraConditionKind.GraveyardSeven, []);
        if (t == "you have no cards in hand") return new(AuraConditionKind.HandEmpty, []);
        if (t == "there are four or more card types among cards in your graveyard") return new(AuraConditionKind.GraveyardCardTypesFour, []);
        if (t == "it's untapped") return new(AuraConditionKind.HostUntapped, []);
        if (t == "it's blocking and you control a snow land") return new(AuraConditionKind.BlockingAndSnowLand, []);
        var color = Regex.Match(t, @"\Ait's (?<c>white|blue|black|red|green|colorless)\z", RegexOptions.CultureInvariant);
        if (color.Success) return new(AuraConditionKind.HostColor, [color.Groups["c"].Value]);
        var control = Regex.Match(t, @"\Ayou control an? (?<c1>[a-z]+)(?: or (?<c2>[a-z]+))? permanent\z", RegexOptions.CultureInvariant);
        if (control.Success && IsColorWord(control.Groups["c1"].Value)
            && (!control.Groups["c2"].Success || IsColorWord(control.Groups["c2"].Value)))
            return new(AuraConditionKind.ControlColorPermanent,
                control.Groups["c2"].Success ? [control.Groups["c1"].Value, control.Groups["c2"].Value] : [control.Groups["c1"].Value]);
        return null;

        static bool IsColorWord(string word) => word is "white" or "blue" or "black" or "red" or "green" or "colorless";
    }

    /// <summary>Whether a conditional grant's "as long as" clause currently holds for this host/aura pair.</summary>
    internal static bool ConditionHolds(MatchState state, CardInstance host, CardInstance aura, AuraCondition condition) => condition.Kind switch
    {
        AuraConditionKind.OnlyCreatureControlled =>
            MagicRules.HasCurrentType(state, host.Id, MagicCardTypes.Creature)
            && state.Battlefields.Count(card => card.Controller == host.Controller
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)) == 1,
        AuraConditionKind.ControlColorPermanent =>
            state.Battlefields.Any(card => card.Controller == aura.Controller
                && condition.Words.Any(word => MagicRules.HasCurrentColor(state, card.Id, word))),
        AuraConditionKind.GraveyardSeven =>
            state.Zone(ZoneId.Of(ZoneKind.Graveyard, aura.Controller)).Order.Count >= 7,
        AuraConditionKind.HandEmpty =>
            state.Zone(ZoneId.Of(ZoneKind.Hand, aura.Controller)).Order.Count == 0,
        AuraConditionKind.GraveyardCardTypesFour =>
            state.Zone(ZoneId.Of(ZoneKind.Graveyard, aura.Controller)).Order
                .SelectMany(id => state.Cards.GetDefinition(id).Types)
                .Where(type => type is MagicCardTypes.Artifact or MagicCardTypes.Creature or MagicCardTypes.Enchantment
                    or MagicCardTypes.Instant or MagicCardTypes.Land or MagicCardTypes.Planeswalker or MagicCardTypes.Sorcery
                    or "Battle" or "Kindred" or "Tribal").Distinct().Count() >= 4,
        AuraConditionKind.HostUntapped => !host.IsTapped,
        AuraConditionKind.HostColor => condition.Words[0] == "colorless"
            ? MagicRules.CurrentColorSymbols(state, host.Id).Count == 0
            : MagicRules.HasCurrentColor(state, host.Id, condition.Words[0]),
        AuraConditionKind.BlockingAndSnowLand =>
            state.Battlefields.Any(card => card.BlockedBy.Contains(host.Id))
            && state.Battlefields.Any(card => card.Controller == aura.Controller
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land)
                && state.Cards.GetDefinition(card.Id).Types.Contains("Snow", StringComparer.Ordinal)),
        AuraConditionKind.AnotherCreatureControlled =>
            state.Battlefields.Any(card => card.Id != host.Id && card.Controller == host.Controller
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)),
        AuraConditionKind.HostIsCreature => state.Cards.GetDefinition(host.Id).HasType(MagicCardTypes.Creature),
        AuraConditionKind.HostSubtype => condition.Words.Any(word => state.Cards.GetDefinition(host.Id).Types.Any(type =>
            type.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(word, StringComparer.OrdinalIgnoreCase))),
        AuraConditionKind.HostLegendary => state.Cards.GetDefinition(host.Id).Types.Any(type =>
            type.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("Legendary", StringComparer.OrdinalIgnoreCase)),
        AuraConditionKind.AnotherAuraAttached => state.Battlefields.Any(other => other.Id != aura.Id && other.AttachedTo == host.Id
            && !other.IsFaceDown && MagicRules.HasCurrentType(state, other.Id, "Aura")),
        AuraConditionKind.EnteredThisTurn => aura.TurnEnteredPlay == state.TurnNumber,
        _ => false,
    };

    [GeneratedRegex(@"\s*(?:<i>)?\([^()]*\)(?:</i>)?", RegexOptions.CultureInvariant)]
    private static partial Regex ReminderText();

    [GeneratedRegex(@"\AAs long as (?<cond>[^,]+), (?:it|enchanted creature|enchanted permanent) (?<rest>.+)\.(?:\s+(?:<i>)?\([^()]+\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingConditionalField();

    private static AuraCondition? ParseLeadingCondition(string text)
    {
        var t = text.Trim();
        if (t == "enchanted permanent is a creature") return new(AuraConditionKind.HostIsCreature, []);
        if (t == "enchanted creature is legendary") return new(AuraConditionKind.HostLegendary, []);
        if (t == "another Aura is attached to enchanted creature") return new(AuraConditionKind.AnotherAuraAttached, []);
        if (t == "this Aura entered this turn") return new(AuraConditionKind.EnteredThisTurn, []);
        var subtype = Regex.Match(t, @"\Aenchanted creature is a (?<what>[A-Z][A-Za-z]+)\z", RegexOptions.CultureInvariant);
        return subtype.Success ? new(AuraConditionKind.HostSubtype, [subtype.Groups["what"].Value]) : null;
    }

    private static ConditionalGrant? ReadLeadingConditionalGrant(string field, string host)
    {
        var text = ReminderText().Replace(field, "").Trim();
        if (LeadingConditionalField().Match(text) is not { Success: true } leading
            || ParseLeadingCondition(leading.Groups["cond"].Value) is not { } condition) return null;
        var fake = "Enchanted creature " + leading.Groups["rest"].Value + ".";
        var match = StaticField().Match(fake);
        if (!match.Success && host == "creature or Vehicle") match = PermanentStaticField().Match(fake);
        if (!match.Success && HostStaticField().Match(fake) is { Success: true } hostMatch
            && HostAcceptsSubject(host, hostMatch.Groups["subj"].Value)) match = hostMatch;
        if (!match.Success) return null;
        var power = match.Groups["p"].Success ? int.Parse(match.Groups["p"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        var toughness = match.Groups["t"].Success ? int.Parse(match.Groups["t"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        var list = match.Groups["kw"].Success ? match.Groups["kw"].Value : match.Groups["kw2"].Success ? match.Groups["kw2"].Value : null;
        IReadOnlyList<string> keywords = [];
        if (list is not null && (KeywordGrants.Parse(list) ?? ParseWithEvasion(list)) is { } parsed)
            keywords = parsed;
        else if (list is not null) return null;
        // Conditional protection is not applied by the protection paths; refuse honestly.
        if (keywords.Any(keyword => MagicKeywords.ProtectionColors.ColorOf(keyword) is not null || ProtectionQuality.IsKeyword(keyword))) return null;
        return new ConditionalGrant(power, toughness, keywords, condition);
    }

    [GeneratedRegex(@"\AEnchanted creature (?:gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3}) and )?(?<r>can't attack or block|can't block|can't attack)(?<act>, and its activated abilities can't be activated)?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex RestrictionField();

    [GeneratedRegex(@"\AEnchanted creature's activated abilities can't be activated\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex NoActivationField();

    // "Enchanted permanent's activated abilities can't be activated unless they're mana abilities." (Faith's Fetters).
    [GeneratedRegex(@"\AEnchanted permanent's activated abilities can't be activated unless they're mana abilities\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex NoActivationUnlessManaField();

    // "If enchanted permanent is a creature, it can't attack or block." (Faith's Fetters).
    [GeneratedRegex(@"\AIf enchanted permanent is a creature, it can't attack or block\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CreatureOnlyRestrictionField();

    // "Enchanted creature has intimidate as long as its controller controls no other creatures."
    // (Predator's Gambit) and the Runemarks' "as long as you control a black or green permanent";
    // Threshold forms print the ability word first.
    [GeneratedRegex(@"\A(?:Threshold\s*[—–-]\s*)?Enchanted creature has (?<kw>[a-z ,]+?) as long as (?<cond>.+)\.(?:\s+(?:<i>)?\([^()]+\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ConditionalKeywordField();

    [GeneratedRegex(@"\A(?:Threshold\s*[—–-]\s*)?Enchanted creature gets (?:an additional )?(?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3}) as long as (?<cond>.+)\.(?:\s+(?:<i>)?\([^()]+\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ConditionalStatsField();

    [GeneratedRegex(@"\AEnchanted (?<what>creature|artifact|land|permanent|enchantment) doesn't untap during its controller's untap step\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex NoUntapField();

    [GeneratedRegex(@"\AYou control enchanted (?<what>creature|artifact|land|permanent|enchantment)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlField();

    [GeneratedRegex(@"\AEnchanted creature can't attack you or (?:a )?planeswalkers? you control\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CantAttackYouField();

    // "Enchanted creature is goaded." / "Enchanted creature must be blocked if able." (Impetus cycle).
    [GeneratedRegex(@"\AEnchanted creature is goaded\.(?:\s+(?:<i>)?\([^()]+\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex GoadedField();

    [GeneratedRegex(@"\AEnchanted creature must be blocked if able\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex MustBeBlockedField();

    // "Enchanted creature gets +1/+1, has vigilance, and can't attack you or a planeswalker you control.": the clauses of one
    // sentence about the host, each read as its own field.
    [GeneratedRegex(@"(?:, and |, | and )(?=gets [+-]|has |can't |can block |loses |is goaded|must be blocked)", RegexOptions.CultureInvariant)]
    private static partial Regex ClauseBoundary();

    private static IEnumerable<string> Clauses(string field)
    {
        // Faith's Fetters packs its two static sentences into one field.
        const string creatureMarker = ". If enchanted permanent is a creature, it can't attack or block.";
        if (field.Contains(creatureMarker, StringComparison.Ordinal))
        {
            var at = field.IndexOf(creatureMarker, StringComparison.Ordinal);
            return [field[..(at + 1)], field[(at + 2)..]];
        }
        const string head = "Enchanted creature ";
        // "Enchanted creature gets +1/+1 and has "<activated ability>"": the stat part here, the ability as its own grant line.
        if (GrantedAbilities.IsAttachedGrant(field, "Enchanted") && GrantedAbilities.AttachedGrantStats(field) is { } stats
            && GrantedAbilities.AttachedGrantAbilityLine(field) is { } grant)
            return [stats, grant];
        if (!field.StartsWith(head, StringComparison.Ordinal) || !field.EndsWith('.')
            || (StaticField().IsMatch(field) && !field.Contains(" and is goaded", StringComparison.Ordinal))
            || RestrictionField().IsMatch(field) || field.Contains('"')) return [field];
        var parts = ClauseBoundary().Split(field[head.Length..^1]);
        return parts.Length < 2 ? [field] : parts.Select(part => head + part.Trim() + ".");
    }

    [GeneratedRegex(@"(?<=\.) This effect doesn't remove [^.]+\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeepsItselfSentence();

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Program?> Cache = new(StringComparer.Ordinal);

    internal static Program? Of(CardDefinition definition) =>
        !AuraAttachment.IsAura(definition) || definition.HasType(MagicCardTypes.Creature) ? null : Read(definition.OracleText);

    internal static Program? Of(XmageCard card) =>
        !AuraAttachment.IsAura(card.Types) || card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
            ? null : Read(card.OracleText);

    private static Program? Read(string oracleText) => Cache.GetOrAdd(oracleText, text =>
    {
        var fields = text.Split('$').Select(field => AbilityWords.Strip(field.Trim())).Where(field => field.Length > 0).SelectMany(Clauses).ToArray();
        if (fields.Count(field => field.StartsWith("Enchant ", StringComparison.Ordinal)) != 1
            || fields.Count(field => EnchantCreature().IsMatch(field)) != 1) return null;
        var enchantMatch = fields.Select(field => EnchantCreature().Match(field)).First(enchant => enchant.Success);
        var youControl = enchantMatch.Groups["ctrl"].Value == " you control";
        var baseHost = enchantMatch.Groups["what"].Value;
        var host = baseHost + enchantMatch.Groups["ctrl"].Value;
        // Fields naming the host must use a noun this host accepts ("Enchanted permanent ..." always can).
        static string? EnchantedSubjectOf(string field)
        {
            var rest = field["Enchanted ".Length..];
            var word = rest[..rest.IndexOf(' ')];
            return word.EndsWith("'s", StringComparison.Ordinal) ? word[..^2] : word;
        }
        if (fields.Any(field => field.StartsWith("Enchanted ", StringComparison.Ordinal)
            && EnchantedSubjectOf(field) is { } subject && !HostAcceptsSubject(host, subject)
            && !GrantedAbilities.IsAuraLine(field) && !GrantedAbilities.IsAttachedGrant(field, "Enchanted"))) return null;
        int power = 0, toughness = 0, statics = 0, sliceStatics = 0;
        var keepsTapped = false;
        var takesControl = false;
        bool cantAttack = false, cantBlock = false, noActivated = false, cantAttackController = false, noActivatedUnlessMana = false;
        var keywords = new List<string>();
        var conditionalGrants = new List<ConditionalGrant>();
        var evasion = new List<SelfEvasion.Restriction>();
        var goaded = false;
        var mustBeBlocked = false;
        bool unblockable = false, canBlockOnlyFlying = false, losesFlying = false, maxOneBlocker = false;
        string? wardCost = null;
        var keepsItself = false;
        for (var at = 0; at < fields.Length; at++)
            if (KeepsItselfSentence().Match(fields[at]) is { Success: true } keeps && fields[at].StartsWith("Enchanted creature has protection from ", StringComparison.Ordinal))
            {
                fields[at] = fields[at][..keeps.Index];
                keepsItself = true;
            }
        foreach (var field in fields)
        {
            if (ControlField().Match(field) is { Success: true } control && control.Groups["what"].Value == baseHost)
            {
                statics++;
                takesControl = true;
                continue;
            }
            if (NoUntapField().Match(field) is { Success: true } untap && untap.Groups["what"].Value == baseHost)
            {
                statics++;
                keepsTapped = true;
                continue;
            }
            if (CantAttackYouField().IsMatch(field))
            {
                statics++;
                cantAttackController = true;
                continue;
            }
            if (NoActivationField().IsMatch(field))
            {
                statics++;
                noActivated = true;
                continue;
            }
            if (NoActivationUnlessManaField().IsMatch(field))
            {
                statics++;
                noActivatedUnlessMana = true;
                continue;
            }
            if (CreatureOnlyRestrictionField().IsMatch(field))
            {
                statics++;
                cantAttack = true;
                cantBlock = true;
                continue;
            }
            var restrictionMatch = RestrictionField().Match(field);
            if (!restrictionMatch.Success) restrictionMatch = PermanentRestrictionField().Match(field);
            if (restrictionMatch is { Success: true } restriction)
            {
                statics++;
                if (restriction.Groups["p"].Success)
                {
                    power += int.Parse(restriction.Groups["p"].Value, System.Globalization.CultureInfo.InvariantCulture);
                    toughness += int.Parse(restriction.Groups["t"].Value, System.Globalization.CultureInfo.InvariantCulture);
                }
                var forbidden = restriction.Groups["r"].Value;
                cantAttack |= forbidden != "can't block";
                cantBlock |= forbidden != "can't attack";
                if (restriction.Groups["act"].Success
                    && restriction.Groups["act"].Value.Contains("unless they're mana abilities", StringComparison.Ordinal))
                    noActivatedUnlessMana = true;
                else
                    noActivated |= restriction.Groups["act"].Success;
                // The plain two-field pacification Aura keeps its exact slice.
                if (field == "Enchanted creature can't attack or block.") sliceStatics++;
                continue;
            }
            if (HostAcceptsSubject(host, "creature"))
            {
                if (UnblockableField().IsMatch(field))
                {
                    statics++;
                    unblockable = true;
                    continue;
                }
                if (MaxOneBlockerField().IsMatch(field))
                {
                    statics++;
                    maxOneBlocker = true;
                    continue;
                }
                if (EvasionField().Match(field) is { Success: true } evade
                    && SelfEvasion.Read("This creature", $"This creature {evade.Groups["rest"].Value}.") is { } evasionRule)
                {
                    statics++;
                    evasion.Add(evasionRule);
                    continue;
                }
                if (HexproofField().IsMatch(field))
                {
                    statics++;
                    keywords.Add(MagicKeywords.Hexproof);
                    continue;
                }
                if (ShroudField().IsMatch(field))
                {
                    statics++;
                    keywords.Add(MagicKeywords.Shroud);
                    continue;
                }
                if (BlocksOnlyFlyingField().IsMatch(field))
                {
                    statics++;
                    canBlockOnlyFlying = true;
                    continue;
                }
                if (LosesFlyingField().IsMatch(field))
                {
                    statics++;
                    losesFlying = true;
                    continue;
                }
            }
            // "Enchanted land is a Swamp." / "... is the chosen type.": the land layer adds the type (EnchantedLandType).
            if (EnchantedLandType.IsField(field) && HostAcceptsSubject(host, "land"))
            {
                statics++;
                continue;
            }
            // Leading conditional grants: "As long as enchanted permanent is a creature, it gets +1/+1."
            if (field.StartsWith("As long as ", StringComparison.Ordinal)
                && LeadingConditionalField().IsMatch(ReminderText().Replace(field, "").Trim()))
            {
                if (ReadLeadingConditionalGrant(field, host) is not { } leadingGrant) return null;
                statics++;
                conditionalGrants.Add(leadingGrant);
                continue;
            }
            // Conditional grants: "Enchanted creature has <kw> as long as <cond>." / "gets +P/+T as long as <cond>."
            var conditionalKeyword = ConditionalKeywordField().Match(field);
            var conditionalStats = ConditionalStatsField().Match(field);
            if ((conditionalKeyword.Success || conditionalStats.Success) && HostAcceptsSubject(host, "creature"))
            {
                var matched = conditionalKeyword.Success ? conditionalKeyword : conditionalStats;
                if (ParseCondition(matched.Groups["cond"].Value) is not { } condition) return null;
                IReadOnlyList<string> grantedKeywords = [];
                if (conditionalKeyword.Success)
                {
                    if ((KeywordGrants.Parse(matched.Groups["kw"].Value) ?? ParseWithEvasion(matched.Groups["kw"].Value)) is not { } parsed) return null;
                    // Conditional protection is not applied by the protection paths; refuse honestly.
                    if (parsed.Any(keyword => MagicKeywords.ProtectionColors.ColorOf(keyword) is not null || ProtectionQuality.IsKeyword(keyword))) return null;
                    grantedKeywords = parsed;
                }
                var power2 = conditionalStats.Success
                    ? int.Parse(matched.Groups["p"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
                var toughness2 = conditionalStats.Success
                    ? int.Parse(matched.Groups["t"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
                statics++;
                conditionalGrants.Add(new ConditionalGrant(power2, toughness2, grantedKeywords.Distinct().ToArray(), condition));
                continue;
            }
            // "Enchanted creature is goaded." / "... must be blocked if able." (the Impetus cycle).
            if (GoadedField().IsMatch(field) && HostAcceptsSubject(host, "creature"))
            {
                statics++;
                goaded = true;
                continue;
            }
            if (MustBeBlockedField().IsMatch(field) && HostAcceptsSubject(host, "creature"))
            {
                statics++;
                mustBeBlocked = true;
                continue;
            }
            // Only a field an exact two-field slice reads (stats, consumed keywords) keeps a two-field Aura on that slice.
            if (StaticField().Match(field) is { Success: true } slice
                && (slice.Groups["kw"].Success ? slice.Groups["kw"].Value : slice.Groups["kw2"].Success ? slice.Groups["kw2"].Value : null) is var sliceKeywords
                && (sliceKeywords is null || KeywordGrants.Parse(sliceKeywords) is not null)) sliceStatics++;
            var staticMatch = StaticField().Match(field);
            if (!staticMatch.Success && host == "creature or Vehicle")
                staticMatch = PermanentStaticField().Match(field);
            if (!staticMatch.Success && HostStaticField().Match(field) is { Success: true } hostStatic
                && HostAcceptsSubject(host, hostStatic.Groups["subj"].Value))
                staticMatch = hostStatic;
            if (staticMatch is not { Success: true } match)
            {
                // Every "Enchanted creature ..." field must be one this program performs; anything else about the host (can't
                // block, is goaded, loses abilities) belongs to a slice that knows it, and this program must not stand in.
                if (field.StartsWith("Enchanted ", StringComparison.Ordinal) && !GrantedAbilities.IsAuraLine(field)
                    && !GrantedAbilities.IsAttachedGrant(field, "Enchanted")) return null;
                continue;
            }
            statics++;
            if (match.Groups["p"].Success)
            {
                power += int.Parse(match.Groups["p"].Value, System.Globalization.CultureInfo.InvariantCulture);
                toughness += int.Parse(match.Groups["t"].Value, System.Globalization.CultureInfo.InvariantCulture);
            }
            var list = match.Groups["kw"].Success ? match.Groups["kw"].Value : match.Groups["kw2"].Success ? match.Groups["kw2"].Value : null;
            if (list is null) continue;
            if (!Ward.TrySplitKeywordList(list, out var remainingList, out var cost)) return null;
            if (cost is not null)
            {
                if (wardCost is not null) return null;
                wardCost = cost;
            }
            if (string.IsNullOrWhiteSpace(remainingList)) continue;
            if ((KeywordGrants.Parse(remainingList) ?? ParseWithEvasion(remainingList)) is not { } read) return null;
            keywords.AddRange(read);
        }
        // Two-field Auras keep their exact slices (flying, vigilance, haste, reach, combat keywords, plain stats).
        // Two-field "Enchant creature" Auras keep their exact slices; "Enchant creature you control" has none. An Aura with
        // no static field at all is still a program: it attaches, and its other fields are its abilities.
        // Two-field Auras whose static field is a bonus or keyword grant keep their exact slices.
        // An enchant field with its reminder text is not one of the exact two-field slices.
        var exactEnchant = fields.Any(field => field is "Enchant creature" or "Enchant creature you control");
        return fields.Length < 2 || fields.Length < 3 && !youControl && sliceStatics > 0 && exactEnchant ? null
            : new Program(power, toughness, keywords.Distinct().ToArray())
            {
                KeepsTapped = keepsTapped, YouControl = youControl, TakesControl = takesControl, Host = host,
                CantAttack = cantAttack, CantBlock = cantBlock, NoActivatedAbilities = noActivated, KeepsItself = keepsItself,
                CantAttackController = cantAttackController, NoActivatedUnlessMana = noActivatedUnlessMana,
                ConditionalGrants = conditionalGrants,
                Goaded = goaded, MustBeBlocked = mustBeBlocked,
                Unblockable = unblockable, Evasion = evasion, CanBlockOnlyFlying = canBlockOnlyFlying, WardCost = wardCost,
                LosesFlying = losesFlying, MaxOneBlocker = maxOneBlocker,
            };
    });

    /// <summary>Evasion keywords the blocking rules ask an attached Aura about (HasBlockingKeyword).</summary>
    internal static readonly HashSet<string> Evasion = new(StringComparer.OrdinalIgnoreCase)
    {
        MagicKeywords.Fear, MagicKeywords.Intimidate, MagicKeywords.Shadow, MagicKeywords.Horsemanship, MagicKeywords.Skulk,
        MagicKeywords.Plainswalk, MagicKeywords.Islandwalk, MagicKeywords.Swampwalk, MagicKeywords.Mountainwalk, MagicKeywords.Forestwalk,
    };

    private static readonly string[] ProtectionColorNames = ["white", "blue", "black", "red", "green"];

    // "swampwalk", "trample and fear", "protection from green and from blue", "indestructible": consumed keywords plus the
    // evasion keywords, indestructible and color protection, each exactly once.
    private static IReadOnlyList<string>? ParseWithEvasion(string list)
    {
        var keywords = new List<string>();
        foreach (var part in list.Split(','))
            foreach (var piece in part.Split(" and ", StringSplitOptions.RemoveEmptyEntries))
            {
                var word = piece.Trim().TrimEnd('.').Trim();
                if (word.StartsWith("and ", StringComparison.Ordinal)) word = word["and ".Length..].Trim();
                if (word.Length == 0) continue;
                // "protection from green and from blue": each color is its own protection keyword (CR 702.16).
                if (word.StartsWith("protection from ", StringComparison.Ordinal))
                {
                    var color = word["protection from ".Length..];
                    if (ProtectionColorNames.Contains(color))
                    {
                        var protection = MagicKeywords.ProtectionColors.From(color);
                        if (keywords.Contains(protection)) return null;
                        keywords.Add(protection);
                        continue;
                    }
                    if (ProtectionQuality.KeywordsOfLine(word) is { Count: > 0 } protectedKeywords)
                    {
                        foreach (var protectedKeyword in protectedKeywords)
                        {
                            if (keywords.Contains(protectedKeyword, StringComparer.OrdinalIgnoreCase)) return null;
                            keywords.Add(protectedKeyword);
                        }
                        continue;
                    }
                    return null;
                }
                if (word.StartsWith("from ", StringComparison.Ordinal)
                    && keywords.Any(known => MagicKeywords.ProtectionColors.ColorOf(known) is not null))
                {
                    var color = word["from ".Length..];
                    if (!ProtectionColorNames.Contains(color)) return null;
                    var protection = MagicKeywords.ProtectionColors.From(color);
                    if (keywords.Contains(protection)) return null;
                    keywords.Add(protection);
                    continue;
                }
                if (word == "indestructible" && !keywords.Contains(MagicKeywords.Indestructible))
                {
                    keywords.Add(MagicKeywords.Indestructible);
                    continue;
                }
                if (OracleInterpreter.ReadKeywords.KeywordFor(word) is not { } keyword
                    || !KeywordGrants.IsConsumed(keyword) && !Evasion.Contains(keyword)
                    || keywords.Contains(keyword, StringComparer.OrdinalIgnoreCase)) return null;
                keywords.Add(keyword);
            }
        return keywords.Count > 0 ? keywords : null;
    }

    /// <summary>Whether this field is read by this program (the enchant restriction or a static field).</summary>
    internal static bool IsProgramField(string field)
    {
        field = AbilityWords.Strip(field.Trim());
        return Clauses(field) is var clauses && clauses.Skip(1).Any() ? clauses.All(IsProgramField) :
        CantAttackYouField().IsMatch(field) ||
        EnchantCreature().IsMatch(field) || StaticField().IsMatch(field) || PermanentStaticField().IsMatch(field)
        || HostStaticField().IsMatch(field) || PermanentRestrictionField().IsMatch(field) || NoUntapField().IsMatch(field)
        || UnblockableField().IsMatch(field) || EvasionField().IsMatch(field) || HexproofField().IsMatch(field)
        || ShroudField().IsMatch(field) || BlocksOnlyFlyingField().IsMatch(field) || LosesFlyingField().IsMatch(field)
        || MaxOneBlockerField().IsMatch(field)
        || EnchantedLandType.IsField(field) || NoActivationUnlessManaField().IsMatch(field)
        || ConditionalKeywordField().IsMatch(field) || ConditionalStatsField().IsMatch(field)
        || field.StartsWith("As long as ", StringComparison.Ordinal)
            && LeadingConditionalField().IsMatch(ReminderText().Replace(field, "").Trim())
            && ParseLeadingCondition(LeadingConditionalField().Match(ReminderText().Replace(field, "").Trim()).Groups["cond"].Value) is not null
        || GoadedField().IsMatch(field) || MustBeBlockedField().IsMatch(field)
        || CreatureOnlyRestrictionField().IsMatch(field)
        || GrantedAbilities.IsAuraLine(field)
        || field.StartsWith("Enchanted creature has protection from ", StringComparison.Ordinal)
            && KeepsItselfSentence().Match(field) is { Success: true } keeps && StaticField().IsMatch(field[..keeps.Index])
        || ControlField().IsMatch(field) || RestrictionField().IsMatch(field) || NoActivationField().IsMatch(field)
        // The "has "<ability>"" half of "Enchanted creature gets +1/+1 and has "..."": granted to the host (GrantedAbilities).
        || GrantedAbilities.IsAttachedGrant(field, "Enchanted")
        // "All creatures able to block enchanted creature do so.": a blocking requirement on the host (LureRequirement).
        || field == LureRequirement.AuraLine;
    }

    /// <summary>
    /// The color protection keywords GenericAuras attached to this permanent grant it (CR 702.16), except the one Aura whose
    /// own grant is ignored for itself. Host legality is deliberately not asked: it is the consumer of this grant.
    /// </summary>
    internal static IEnumerable<string> ProtectionGrants(MatchState state, CardInstanceId host, CardInstanceId? except) =>
        state.Battlefields.Where(aura => !aura.IsFaceDown && aura.AttachedTo == host && aura.Id != host && aura.Id != except)
            .SelectMany(aura => Of(state.Cards.GetDefinition(aura.Id))?.Keywords ?? [])
            .Where(keyword => MagicKeywords.ProtectionColors.ColorOf(keyword) is not null || ProtectionQuality.IsKeyword(keyword));

    /// <summary>Whether a GenericAura attached to this permanent (with a legal host) says so.</summary>
    internal static bool Restricts(MatchState state, CardInstance permanent, Func<Program, bool> says) => state.Battlefields.Any(aura =>
        !aura.IsFaceDown && aura.AttachedTo == permanent.Id && aura.Id != permanent.Id
        && Of(state.Cards.GetDefinition(aura.Id)) is { } program && says(program) && AuraAttachment.HasLegalHost(state, aura))
        || EquipmentPrograms(state, permanent).Any(says);

    internal static bool MakesUnblockable(MatchState state, CardInstance permanent) =>
        Restricts(state, permanent, program => program.Unblockable);

    internal static bool BlocksOnlyFlying(MatchState state, CardInstance permanent) =>
        Restricts(state, permanent, program => program.CanBlockOnlyFlying);

    internal static bool LosesFlyingAttached(MatchState state, CardInstanceId host) =>
        state.Cards.TryGet(host) is { } card && Restricts(state, card, program => program.LosesFlying);

    internal static IEnumerable<SelfEvasion.Restriction> EvasionOf(MatchState state, CardInstance permanent) =>
        state.Battlefields.Where(aura => !aura.IsFaceDown && aura.AttachedTo == permanent.Id && aura.Id != permanent.Id
            && Of(state.Cards.GetDefinition(aura.Id)) is { } program && program.Evasion.Count > 0 && AuraAttachment.HasLegalHost(state, aura))
            .SelectMany(aura => Of(state.Cards.GetDefinition(aura.Id))!.Evasion);

    /// <summary>The ward costs attached Auras grant this permanent right now (including two-field keyword-grant Auras).</summary>
    internal static IEnumerable<(string Cost, CardInstanceId Source)> WardGrantsFor(MatchState state, CardInstance permanent)
    {
        if (permanent.AttachedTo is not null && permanent.Id == permanent.AttachedTo) yield break;
        foreach (var aura in state.Battlefields)
        {
            if (aura.IsFaceDown || aura.AttachedTo != permanent.Id || aura.Id == permanent.Id) continue;
            var definition = state.Cards.GetDefinition(aura.Id);
            var cost = Of(definition)?.WardCost ?? AuraAttachment.ReadKeywordGrant(definition)?.WardCost;
            if (cost is not null && AuraAttachment.HasLegalHost(state, aura)) yield return (cost, aura.Id);
        }
    }

    /// <summary>The attached Auras whose text says "Enchanted creature is goaded." (Impetus cycle).</summary>
    internal static IEnumerable<CardInstance> GoadingAuras(MatchState state, CardInstance permanent) => state.Battlefields.Where(aura =>
        !aura.IsFaceDown && aura.AttachedTo == permanent.Id && aura.Id != permanent.Id
        && Of(state.Cards.GetDefinition(aura.Id)) is { Goaded: true } && AuraAttachment.HasLegalHost(state, aura))
        // An attached goading Equipment (Bloodthirsty Blade) goads the same way; its controller is the goading player.
        .Concat(MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature) ? GoadingEquipment.Attached(state, permanent) : []);

    // Equipment restrictions ("Equipped creature can't block.", "doesn't untap during ...") apply through the same program
    // questions while the Equipment is attached to a creature (CR 301.5c).
    private static IEnumerable<Program> EquipmentPrograms(MatchState state, CardInstance permanent) =>
        MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature)
            ? EquipmentAttachment.AttachedRules(state, permanent.Id).Where(rules => rules.CantBlock || rules.CantAttack || rules.KeepsTapped)
                .Select(rules => new Program(0, 0, []) { CantBlock = rules.CantBlock, CantAttack = rules.CantAttack, KeepsTapped = rules.KeepsTapped })
            : [];

    /// <summary>Whether an attached GenericAura forbids this creature to attack the Aura's controller or their planeswalkers.</summary>
    internal static bool ForbidsAttacking(MatchState state, CardInstance permanent, PlayerId defender) => state.Battlefields.Any(aura =>
        !aura.IsFaceDown && aura.AttachedTo == permanent.Id && aura.Id != permanent.Id && aura.Controller == defender
        && Of(state.Cards.GetDefinition(aura.Id)) is { CantAttackController: true } && AuraAttachment.HasLegalHost(state, aura));

    /// <summary>Whether an attached GenericAura keeps this permanent tapped during its controller's untap step.</summary>
    internal static bool KeepsTapped(MatchState state, CardInstance permanent) => state.Battlefields.Any(aura =>
        !aura.IsFaceDown && aura.AttachedTo == permanent.Id && aura.Id != permanent.Id
        && (Of(state.Cards.GetDefinition(aura.Id)) is { KeepsTapped: true } && AuraAttachment.HasLegalHost(state, aura)
            // Dance of the Dead enchants the creature it returned (its own enchant ability after the switch, CR 303.4k).
            || AnimateDeadRecipe.KeepsTapped(state.Cards.GetDefinition(aura.Id))))
        || EquipmentPrograms(state, permanent).Any(program => program.KeepsTapped);

    internal static ActivatedAbility Spell(CardDefinition definition, Program program, MagicMana.ManaCost cost) =>
        new($"{definition.Id}:spell", $"Cast {definition.Name}", [new MagicManaCost(cost)],
            [AuraAttachment.SupportedEnchantTarget(definition)
                ?? (program.YouControl ? MagicTargets.CreatureYouControl : MagicTargets.Creature)],
            [new AttachAuraEffect(), new AuraStatBonus(program.Power, program.Toughness)], definition.OracleText);
}
