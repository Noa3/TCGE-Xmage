// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete fixed-source single-card searches with an explicit destination.</summary>
internal static class EntryLibrarySearchRecipe
{
    private const string Guard = "Recruiter of the Guard";
    private const string Surveyor = "Skittering Surveyor";
    private const string GuardTriggerSuffix = ":trigger0";
    private const string GuardEntry = "When Recruiter of the Guard enters the battlefield, you may search your library for a creature card with toughness 2 or less, reveal it, put it into your hand, then shuffle";
    private sealed record Program(string Cost, string Subtypes, int Power, int Toughness, string Subject,
        bool Artifact = false, bool Flying = false, bool OptionalSearch = true, bool ToBattlefield = false, bool TapOnArrival = false);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Civic Wayfinder"] = new("{2}{G}", "Elf Warrior Druid", 2, 2, "basic land"),
        ["Environmental Scientist"] = new("{1}{G}", "Human Druid", 2, 2, "basic land"),
        ["Pilgrim's Eye"] = new("{3}", "Thopter", 1, 1, "basic land", Artifact: true, Flying: true),
        [Surveyor] = new("{3}", "Construct", 1, 2, "basic land", Artifact: true),
        ["Heliod's Pilgrim"] = new("{2}{W}", "Human Cleric", 1, 2, "Aura"),
        ["Fierce Empath"] = new("{2}{G}", "Elf", 1, 1, "creature with mana value 6 or greater"),
        ["Myr Kinsmith"] = new("{4}", "Myr", 3, 1, "Myr", Artifact: true),
        ["Transit Mage"] = new("{2}{U}", "Human Wizard", 2, 2, "artifact with mana value 4 or 5"),
        [Guard] = new("{2}{W}", "Human Soldier", 1, 1, "creature with toughness 2 or less"),
        ["Imperial Recruiter"] = new("{2}{R}", "Human Advisor", 1, 1, "creature with power 2 or less", OptionalSearch: false),
        ["Trinket Mage"] = new("{2}{U}", "Human Wizard", 2, 2, "artifact with mana value 1 or less"),
        ["Tribute Mage"] = new("{2}{U}", "Human Wizard", 2, 2, "artifact with mana value 2"),
        ["Trophy Mage"] = new("{2}{U}", "Human Wizard", 2, 2, "artifact with mana value 3"),
        ["Treasure Mage"] = new("{2}{U}", "Human Wizard", 2, 2, "artifact with mana value 6 or greater"),
        ["Farhaven Elf"] = new("{2}{G}", "Elf Druid", 1, 1, "basic land", ToBattlefield: true, TapOnArrival: true),
        ["Wood Elves"] = new("{2}{G}", "Elf Scout", 1, 1, "Forest", OptionalSearch: false, ToBattlefield: true),
        ["Kor Cartographer"] = new("{3}{W}", "Kor Scout", 2, 2, "Plains", ToBattlefield: true, TapOnArrival: true),
        ["Ondu Giant"] = new("{3}{G}", "Giant Druid", 2, 4, "basic land", ToBattlefield: true, TapOnArrival: true),
        ["Quirion Trailblazer"] = new("{3}{G}", "Elf Scout", 1, 2, "basic land", ToBattlefield: true, TapOnArrival: true),
    };
    internal static bool Knows(string name, string? edition) => Programs.ContainsKey(name)
        && (name != Surveyor || edition == "Dominaria");
    private static bool MatchesSurveyorPrinting(string id, string? edition, string? number, string? rarity) =>
        (id, edition, number, rarity) is ("skittering-surveyor|dominaria", "Dominaria", "230", "C");
    private static string TriggerSuffix(string name) => name == Guard ? GuardTriggerSuffix : ":event0";
    private static bool MatchesGuardPrinting(string id, string edition, string collector, string rarity, string oracle) =>
        (id, edition, collector, rarity, oracle) is
            ("recruiter-of-the-guard|conspiracy-take-the-crown", "Conspiracy: Take the Crown", "22", "R", GuardEntry + " your library.")
            or ("recruiter-of-the-guard|modern-horizons-3", "Modern Horizons 3", "266", "M", GuardEntry + ".");
    internal static string? GuardSource(ICardAbility? ability) => ability is TriggeredAbility
        { Effects: [EntryLibrarySearchEffect { UsesLibraryToughness: true }] }
        && ability.Id.EndsWith(GuardTriggerSuffix, StringComparison.Ordinal) ? ability.Id[..^GuardTriggerSuffix.Length] : null;
    private static string[] Types(Program program) => program.Artifact
        ? [MagicCardTypes.Artifact, MagicCardTypes.Creature, program.Subtypes] : [MagicCardTypes.Creature, program.Subtypes];
    private static string[] Keywords(Program program) => program.Flying ? [MagicKeywords.Flying] : [];
    private static bool MatchesTypes(IReadOnlyList<string> types, Program program) => types.SequenceEqual(Types(program))
        // The observed Recruiter Judge Promo omits the dash, so the parser splits Human/Advisor.
        // Accept only those same ordered functional tokens, not arbitrary added or missing types.
        || program.Subtypes == "Human Advisor" && !program.Artifact
            && types.SequenceEqual(new[] { MagicCardTypes.Creature, "Human", "Advisor" });
    private static bool MatchesText(string name, string text, Program program, out string entry)
    {
        var fields = text.Split('$', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        entry = string.Empty;
        if (fields.Length != (program.Flying ? 2 : 1) || program.Flying && fields[0] != "Flying") return false;
        entry = fields[^1];
        if (name == Guard) return entry is GuardEntry + "." or GuardEntry + " your library.";
        var subject = EntryLibrarySearchEffect.DescriptionOf(program.Subject);
        foreach (var header in new[] { $"When {name} enters the battlefield, ", $"When {name} enters, ", "When this creature enters, " })
        {
            if (!entry.StartsWith(header, StringComparison.Ordinal)) continue;
            var body = entry[header.Length..];
            if (program.ToBattlefield)
            {
                var searchLand = (program.OptionalSearch ? "you may search" : "search") + " your library for " + subject;
                var putLand = "put " + (name is "Wood Elves" or "Quirion Trailblazer" ? "that card" : "it")
                    + " onto the battlefield" + (program.TapOnArrival ? " tapped" : string.Empty);
                return body == searchLand + ", " + putLand + ", then shuffle."
                    || body == searchLand + ", " + putLand + ", then shuffle your library."
                    || program.OptionalSearch && body == searchLand + " and " + putLand + ". If you do, shuffle your library."
                    || !program.OptionalSearch && body == searchLand + " and " + putLand + ". Then shuffle your library.";
            }
            if (name is "Trinket Mage" or "Tribute Mage" or "Trophy Mage" or "Treasure Mage")
            {
                // Preserve only the complete parent and native historical wordings for each program.
                if (header != "When this creature enters, " && header != $"When {name} enters the battlefield, ") return false;
                if ((header == "When this creature enters, ") != body.Contains("mana value", StringComparison.Ordinal)) return false;
                return name switch
                {
                    "Trinket Mage" => body is "you may search your library for an artifact card with mana value 1 or less, reveal that card, put it into your hand, then shuffle."
                        or "you may search your library for an artifact card with converted mana cost 1 or less, reveal that card, and put it into your hand. If you do, shuffle your library.",
                    "Tribute Mage" => body is "you may search your library for an artifact card with mana value 2, reveal that card, put it into your hand, then shuffle."
                        or "you may search your library for an artifact card with converted mana cost 2, reveal that card, put it into your hand, then shuffle your library.",
                    "Trophy Mage" => body is "you may search your library for an artifact card with mana value 3, reveal it, put it into your hand, then shuffle."
                        or "you may search your library for an artifact card with converted mana cost 3, reveal it, put it into your hand, then shuffle your library.",
                    "Treasure Mage" => body is "you may search your library for an artifact card with mana value 6 or greater, reveal it, put it into your hand, then shuffle."
                        or "you may search your library for an artifact card with converted mana cost 6 or greater, reveal that card, and put it into your hand. If you do, shuffle your library."
                        or "you may search your library for an artifact card with converted mana cost 6 or greater, reveal it, put it into your hand, then shuffle your library.",
                    _ => false,
                };
            }
            // CR glossary: converted mana cost is the obsolete term for mana value. This exact
            // observed clause is the same complete Empath program, not a generic text cleanup.
            if (program.Subject == "creature with mana value 6 or greater")
                body = body.Replace("creature card with converted mana cost 6 or greater",
                    "creature card with mana value 6 or greater", StringComparison.Ordinal);
            var search = (program.OptionalSearch ? "you may search" : "search") + " your library for " + subject + ", reveal it, ";
            return body == search + "put it into your hand, then shuffle."
                || body == search + "put it into your hand, then shuffle your library."
                || !program.OptionalSearch && body == search + "and put it into your hand. Then shuffle your library."
                || program.OptionalSearch && body == search + "and put it into your hand. If you do, shuffle your library.";
        }
        return false;
    }
    private static bool Matches(CardDefinition definition, out Program program, out string entry)
    {
        entry = string.Empty;
        return Programs.TryGetValue(definition.Name, out program!) && definition.PrintedManaCost == program.Cost
            && (definition.Name != Guard || MatchesGuardPrinting(definition.Id, definition.SetCode,
                definition.CollectorNumber, definition.Rarity, definition.OracleText))
            && (definition.Name != Surveyor || MatchesSurveyorPrinting(definition.Id, definition.SetCode,
                definition.CollectorNumber, definition.Rarity))
            && MatchesTypes(definition.Types, program) && definition.Stats.Power == program.Power
            && definition.Stats.Toughness == program.Toughness && definition.Stats.Extra.Count == 0
            && definition.Keywords.SequenceEqual(Keywords(program)) && MatchesText(definition.Name, definition.OracleText, program, out entry);
    }
    internal static MagicMana.ManaCost PriceOf(string name)
    {
        var generic = 0; var colors = new List<MagicColors>();
        foreach (var symbol in Programs[name].Cost.Split(['{', '}'], StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(symbol, out var amount)) generic += amount;
            else colors.Add(symbol switch { "W" => MagicColors.White, "G" => MagicColors.Green, "U" => MagicColors.Blue, "R" => MagicColors.Red,
                _ => throw new InvalidOperationException("Invalid fixed entry-search price.") });
        return new MagicMana.ManaCost(generic, colors);
    }
    internal static OracleInterpreter.Result? Read(XmageCard card, string text)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.ManaCost != program.Cost
            || card.Name == Guard && !MatchesGuardPrinting(card.Id, card.SetName, card.CollectorNumber, card.Rarity, text)
            || card.Name == Surveyor && (!MatchesSurveyorPrinting(card.Id, card.SetName, card.CollectorNumber, card.Rarity)
                || card.Variant != "" || card.Loyalty is not null)
            || !MatchesTypes(XmageLegacyOracleCorrections.ReadTypes(card, card.Types), program)
            || card.Power != program.Power.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || !MatchesText(card.Name, text, program, out var entry)) return null;
        var ability = new TriggeredAbility(card.Id + TriggerSuffix(card.Name), entry[..entry.IndexOf(',')], TriggerType.OnEnterBattlefield,
            Array.Empty<ICost>(), Array.Empty<ITargetSpec>(),
            [new EntryLibrarySearchEffect(program.Subject, program.OptionalSearch, program.ToBattlefield, program.TapOnArrival)], entry);
        return new OracleInterpreter.Result([ability], Array.Empty<string>(), Keywords(program));
    }
    internal static bool IsGuard(CardDefinition definition) => definition.Name == Guard && Matches(definition, out _, out _);

    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition, out _, out _)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(price ?? PriceOf(definition.Name))], Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(), definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => OmenEnchantmentRecipe.SupportsSearchEntry(definition, ability)
        || !Knows(definition.Name, definition.SetCode) && LibrarySearchClause.SupportsTrigger(definition, ability)
        || SolemnSimulacrumRecipe.SupportsSearch(definition, ability)
        || VileEntomberRecipe.Supports(definition, ability)
        || DisciplesOfGixRecipe.Supports(definition, ability)
        || LibrarySearchDestinationRecipe.SupportsCleric(definition, ability)
        || Matches(definition, out var program, out var entry)
        && ability.Id == definition.Id + TriggerSuffix(definition.Name) && ability.Text == entry && ability.Trigger == TriggerType.OnEnterBattlefield
        && ability.NeedsOnBattlefield && ability.Step.Length == 0 && ability.Conditions.Count == 0
        && ability.Costs.Count == 0 && ability.Targets.Count == 0
        && ability.Effects is [EntryLibrarySearchEffect { Subject: var subject, OptionalSearch: var optional, ForSpell: false, ForActivation: false, MaximumCards: 1, SplitToHand: false, RevealSelected: true, ToLibraryTop: false, ExileTargetController: false,
            ToBattlefield: var battlefield, TapOnArrival: var tapped }]
        && subject == program.Subject && optional == program.OptionalSearch
        && battlefield == program.ToBattlefield && tapped == program.TapOnArrival;
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptEntryLibrarySearch(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [TriggeredAbility trigger] && EntryLibrarySearchRecipe.Supports(definition, trigger)
        && pool.GetTargetSpecs(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.Targets.Count == 0
        && spell.Effects.Count == 0 && spell.Activation.Count == 0
        && PriceMatches(pool, definition, spell, EntryLibrarySearchRecipe.PriceOf(definition.Name).Value,
            EntryLibrarySearchRecipe.PriceOf(definition.Name).Colors);
}
