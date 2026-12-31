// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete normal-layout mandatory self-entry fixed-token programs.</summary>
internal static class FixedEntryTokenRecipe
{
    private const string Ixalan = "The Lost Caverns of Ixalan";
    private const string Knight = "a 2/2 white Knight creature token with vigilance";
    private const string Centaur = "a 3/3 green Centaur creature token";
    private const string Rhino = "a 4/4 green Rhino creature token with trample";
    private sealed record Program(string Cost, string TypeLine, int Power, int Toughness,
        string KeywordField, string TokenText, int Count, TokenDefinitionSpec? Predefined = null, string? IxalanNumber = null,
        (string Set, string Number)[]? Printings = null, IReadOnlyList<TokenDefinitionSpec>? MixedTokens = null,
        (string Set, string Cost)? PriceOverride = null, bool EnterTogether = false)
    {
        public TokenDefinitionSpec? Token { get; } = MixedTokens is not null ? null : Predefined ?? ReadToken(TokenText);

        public string CostFor(string set) => PriceOverride is { } alternate && set == alternate.Set ? alternate.Cost : Cost;

        public bool MatchesPrinting(string name, string set, string number, string id) => Printings is { } printings
            ? printings.Contains((set, number)) && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
            : IxalanNumber is null || set == Ixalan && number == IxalanNumber && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(Ixalan);
    }
    private static TokenDefinitionSpec ReadToken(string text) => TokenDefinitionReader.Read(text)
        ?? throw new InvalidOperationException("A fixed entry-token descriptor could not be read.");

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Ambassador Oak"] = new("{3}{G}", "Creature - Treefolk Warrior", 3, 3, "", "create a 1/1 green Elf Warrior creature token.", 1),
        ["Beetleback Chief"] = new("{2}{R}{R}", "Creature - Goblin Warrior", 2, 2, "", "create two 1/1 red Goblin creature tokens.", 2),
        ["Cartographer's Companion"] = new("{3}", "Artifact Creature - Gnome", 2, 1, "", "create a Map token.", 1, MapTokenRecipe.Token, "248"),
        ["Cha'DIch Investigator"] = new("{4}{B}", "Creature - Klingon Warrior", 4, 4, "", "create a 2/1 red Klingon Warrior creature token with haste.", 1),
        ["Coral Barrier"] = new("{2}{U}", "Creature - Wall", 1, 3, "Defender", "create a 1/1 blue Squid creature token with islandwalk.", 1),
        ["Dragon Trainer"] = new("{3}{R}{R}", "Creature - Human", 1, 1, "", "create a 4/4 red Dragon creature token with flying.", 1),
        ["Dragoon's Wyvern"] = new("{2}{U}", "Creature - Drake", 2, 1, "Flying", "create a 1/1 colorless Hero creature token.", 1),
        ["Eager Glyphmage"] = new("{3}{W}", "Creature - Cat Cleric", 3, 3, "", "create a 1/1 white and black Inkling creature token with flying.", 1),
        ["Elder Auntie"] = new("{2}{R}", "Creature - Goblin Warlock", 2, 2, "", "create a 1/1 black and red Goblin creature token.", 1),
        ["Experimental Aviator"] = new("{3}{U}{U}", "Creature - Human Artificer", 0, 3, "Flying", "create two 1/1 colorless Thopter artifact creature tokens with flying.", 2),
        ["Fierce Witchstalker"] = new("{2}{G}{G}", "Creature - Wolf", 4, 4, "Trample", "create a Food token.", 1, FoodTokenRecipe.Token,
            Printings: [("Throne of Eldraine", "154"), ("Jumpstart 2022", "661"), ("Foundations Jumpstart", "656")]),
        ["Flamekin Gildweaver"] = new("{3}{R}", "Creature - Elemental Sorcerer", 4, 3, "Trample", "create a Treasure token.", 1),
        ["Forecasting Fortune Teller"] = new("{1}{U}", "Creature - Human Advisor Ally", 1, 3, "", "create a Clue token.", 1),
        ["Galactic Wayfarer"] = new("{2}{G}", "Creature - Human Scout", 3, 3, "", "create a Lander token.", 1),
        ["Ghirapur Gearcrafter"] = new("{2}{R}", "Creature - Human Artificer", 2, 1, "", "create a 1/1 colorless Thopter artifact creature token with flying.", 1),
        ["Guarded Heir"] = new("{5}{W}", "Creature - Human Noble", 1, 1, "Lifelink", "create two 3/3 white Knight creature tokens.", 2),
        ["Hornet Queen"] = new("{4}{G}{G}{G}", "Creature - Insect", 2, 2, "Flying, deathtouch",
            "create four 1/1 green Insect creature tokens with flying and deathtouch.", 4, EnterTogether: true),
        ["Howling Giant"] = new("{5}{G}{G}", "Creature - Giant Druid", 5, 5, "Reach",
            "create two 2/2 green Wolf creature tokens.", 2, EnterTogether: true),
        ["Invasion Reinforcements"] = new("{1}{W}", "Creature - Human Warrior Ally", 1, 1, "Flash", "create a 1/1 white Ally creature token.", 1),
        ["Irregular Cohort"] = new("{2}{W}{W}", "Creature - Shapeshifter", 2, 2, "Changeling",
            "create a 2/2 colorless Shapeshifter creature token with changeling.", 1,
            ReadToken("create a 2/2 colorless Shapeshifter creature token.") with { Keywords = [MagicKeywords.Changeling] }),
        ["Jewel Thief"] = new("{2}{G}", "Creature - Cat Rogue", 3, 3, "Vigilance, trample", "create a Treasure token.", 1),
        ["Knight of the New Coalition"] = new("{3}{W}", "Creature - Human Knight", 2, 2, "Vigilance", "create a 2/2 white and blue Knight creature token with vigilance.", 1),
        ["Kyoshi Warriors"] = new("{3}{W}", "Creature - Human Warrior Ally", 3, 3, "", "create a 1/1 white Ally creature token.", 1),
        ["News Helicopter"] = new("{3}", "Artifact Creature - Construct", 1, 1, "Flying", "create a 1/1 green and white Human Citizen creature token.", 1),
        ["Nimble Thopterist"] = new("{3}{U}", "Creature - Vedalken Artificer", 3, 2, "", "create a 1/1 colorless Thopter artifact creature token with flying.", 1),
        ["Paladin of the Bloodstained"] = new("{3}{W}", "Creature - Vampire Knight", 3, 2, "", "create a 1/1 white Vampire creature token with lifelink.", 1),
        ["Prideful Parent"] = new("{2}{W}", "Creature - Cat", 2, 2, "Vigilance", "create a 1/1 white Cat creature token.", 1),
        ["Protector of Gondor"] = new("{3}{W}", "Creature - Human Soldier", 3, 3, "", "create a 1/1 white Human Soldier creature token.", 1),
        ["Resolute Reinforcements"] = new("{1}{W}", "Creature - Human Soldier", 1, 1, "Flash", "create a 1/1 white Soldier creature token.", 1),
        ["S.H.I.E.L.D. Deployment Drone"] = new("{2}{U}", "Artifact Creature - Robot", 2, 2, "Flying", "create a 1/1 white Soldier creature token.", 1),
        ["Searchlight Companion"] = new("{3}", "Artifact Creature - Drone", 1, 1, "Flying", "create a 1/1 colorless Spirit creature token.", 1),
        ["Seller of Songbirds"] = new("{2}{W}", "Creature - Human", 1, 2, "", "create a 1/1 white Bird creature token with flying.", 1),
        ["Spyglass Siren"] = new("{U}", "Creature - Siren Pirate", 1, 1, "Flying", "create a Map token.", 1, MapTokenRecipe.Token, "78"),
        ["Treetop Freedom Fighters"] = new("{2}{R}", "Creature - Human Rebel Ally", 2, 1, "Haste", "create a 1/1 white Ally creature token.", 1),
        ["Trostani's Summoner"] = new("{5}{G}{W}", "Creature - Elf Shaman", 1, 1, "", $"create {Knight}, {Centaur}, and {Rhino}.", 3,
            Printings: [("Dragon's Maze", "110"), ("Game Day", "27"), ("Midnight Hunt Commander", "156")],
            MixedTokens: [ReadToken($"create {Knight}."), ReadToken($"create {Centaur}."), ReadToken($"create {Rhino}.")],
            PriceOverride: ("Game Day", "{5}{W}{G}")),
        ["Tunnel Surveyor"] = new("{2}{U}", "Creature - Human Detective", 2, 2, "", "create a 1/1 white Glimmer enchantment creature token.", 1),
        ["Twin-Silk Spider"] = new("{2}{G}", "Creature - Spider", 1, 2, "Reach", "create a 1/2 green Spider creature token with reach.", 1),
        ["Voice of the Provinces"] = new("{4}{W}{W}", "Creature - Angel", 3, 3, "Flying", "create a 1/1 white Human creature token.", 1),
        ["Wakandan Shield Guard"] = new("{1}{W}", "Creature - Human Soldier", 1, 1, "", "create a 1/1 white Soldier creature token.", 1),
        ["Waterwind Scout"] = new("{2}{U}", "Creature - Merfolk Scout", 2, 2, "Flying", "create a Map token.", 1, MapTokenRecipe.Token, "84"),
        ["Thraben Inspector"] = new("{W}", "Creature - Human Soldier", 1, 2, "", "create a Clue token.", 1),
        ["Drownyard Explorers"] = new("{3}{U}", "Creature - Human Wizard", 2, 4, "", "create a Clue token.", 1),
        ["Novice Inspector"] = new("{W}", "Creature - Human Detective", 1, 2, "", "create a Clue token.", 1),
        ["Plundering Pirate"] = new("{2}{R}", "Creature - Orc Pirate", 3, 2, "", "create a Treasure token.", 1),
        ["Prosperous Pirates"] = new("{4}{U}", "Creature - Human Pirate", 3, 4, "", "create two Treasure tokens.", 2),
        ["Sailor of Means"] = new("{2}{U}", "Creature - Human Pirate", 1, 4, "", "create a Treasure token.", 1),
        ["Wily Goblin"] = new("{R}{R}", "Creature - Goblin Pirate", 1, 1, "", "create a Treasure token.", 1),
        ["Brazen Freebooter"] = new("{3}{R}", "Creature - Human Pirate", 3, 3, "", "create a Treasure token.", 1),
        ["Rapacious Dragon"] = new("{4}{R}", "Creature - Dragon", 3, 3, "Flying", "create two Treasure tokens.", 2),
    };
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static bool IsMixedGroup(string name) => Programs.TryGetValue(name, out var program) && program.MixedTokens is not null;
    private static string[] Types(Program program)
    {
        var parts = program.TypeLine.Split(" - ", StringSplitOptions.None);
        return parts[0].Split(' ').Append(parts[1]).ToArray();
    }
    private static string[] Keywords(Program program) => program.KeywordField switch
    {
        "Flying" => [MagicKeywords.Flying],
        "Flying, deathtouch" => [MagicKeywords.Flying, MagicKeywords.Deathtouch],
        "Reach" => [MagicKeywords.Reach],
        "Flash" => [MagicKeywords.Flash],
        "Defender" => [MagicKeywords.Defender],
        "Vigilance" => [MagicKeywords.Vigilance],
        "Vigilance, trample" => [MagicKeywords.Vigilance, MagicKeywords.Trample],
        "Haste" => [MagicKeywords.Haste],
        "Trample" => [MagicKeywords.Trample],
        "Lifelink" => [MagicKeywords.Lifelink],
        "Changeling" => [MagicKeywords.Changeling],
        _ => [],
    };
    internal static MagicMana.ManaCost PriceOf(CardDefinition definition)
    {
        var generic = 0; var colors = new List<MagicColors>();
        foreach (var symbol in Programs[definition.Name].CostFor(definition.SetCode).Split(['{', '}'], StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(symbol, out var amount)) generic += amount;
            else colors.Add(symbol switch { "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black,
                "R" => MagicColors.Red, "G" => MagicColors.Green, _ => throw new InvalidOperationException("Invalid fixed entry-token price.") });
        return new MagicMana.ManaCost(generic, colors);
    }
    private static bool MatchesText(string name, string text, Program program, out string entry)
    {
        var fields = text.Split('$', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        entry = string.Empty;
        if (fields.Length == 0) return false;
        var printedKeywords = string.Join('$', fields[..^1]);
        // Some Hornet Queen printings split the same pair into two catalogue fields.
        if (printedKeywords != program.KeywordField && !(name == "Hornet Queen" && printedKeywords == "Flying$Deathtouch"))
            return false;
        entry = fields[^1];
        foreach (var header in new[] { $"When {name} enters the battlefield, ", $"When {name} enters, ", "When this creature enters, " })
        {
            if (!entry.StartsWith(header, StringComparison.Ordinal)) continue;
            var body = entry[header.Length..];
            if (program.Token is { IsPredefinedClue: true }) return body == program.TokenText || InvestigateRecipe.IsInstruction(body);
            if (program.Token is { IsPredefinedTreasure: true }) return MatchesTreasureInstruction(body, program);
            if (program.Token is { IsPredefinedMap: true } or { IsPredefinedFood: true }) return body == program.TokenText;
            // Only the observed historical spelling of this same complete creation instruction.
            var historical = "put " + program.TokenText["create ".Length..^1] + " onto the battlefield.";
            return body == program.TokenText || body == historical;
        }
        return false;
    }
    private static bool MatchesTreasureInstruction(string body, Program program)
    {
        if (body == program.TokenText) return true;
        var count = program.Count == 1 ? "a" : "two";
        var plural = program.Count == 1 ? "token" : "tokens";
        // Accept only the observed old spelling of the same complete predefined ability.
        var historical = $"create {count} colorless Treasure artifact {plural} with \"{{T}}, Sacrifice this artifact: Add one mana of any color.\"";
        var normalized = string.Join(" ", body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Equals(historical, StringComparison.OrdinalIgnoreCase);
    }
    private static bool Matches(CardDefinition definition, out Program program, out string entry)
    {
        entry = string.Empty;
        return Programs.TryGetValue(definition.Name, out program!) && definition.PrintedManaCost == program.CostFor(definition.SetCode)
            && program.MatchesPrinting(definition.Name, definition.SetCode, definition.CollectorNumber, definition.Id)
            && definition.Types.SequenceEqual(Types(program)) && definition.Stats.Power == program.Power
            && definition.Stats.Toughness == program.Toughness && definition.Stats.Extra.Count == 0
            && definition.Keywords.SequenceEqual(Keywords(program))
            && MatchesText(definition.Name, definition.OracleText, program, out entry);
    }
    internal static OracleInterpreter.Result? Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program)) return null;
        if (card.ManaCost != program.CostFor(card.SetName)
            || !program.MatchesPrinting(card.Name, card.SetName, card.CollectorNumber, card.Id)
            || !card.Types.SequenceEqual(Types(program))
            || card.Power != program.Power.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || !MatchesText(card.Name, card.OracleText, program, out var entry))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        // Keep the existing event identity for legacy supported Ambassador Oak/Beetleback Chief.
        IEffect effect = program.MixedTokens is { } group ? new MixedBattlefieldTokenGroupEffect(group.Select(token => token.DefinitionId))
            : program.EnterTogether ? new BattlefieldTokenGroupEffect(program.Token!.DefinitionId, program.Count)
            : new CreateTokenEffect(program.Token!.DefinitionId, program.Count);
        var ability = new TriggeredAbility(card.Id + ":event0", entry[..entry.IndexOf(',')], TriggerType.OnEnterBattlefield,
            Array.Empty<ICost>(), Array.Empty<ITargetSpec>(), [effect], entry);
        return new OracleInterpreter.Result([ability], Array.Empty<string>(), Keywords(program));
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition, out _, out _)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(price ?? PriceOf(definition))], Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(), definition.OracleText) : null;
    internal static TokenDefinitionSpec? SingleTokenOf(CardDefinition definition) =>
        Matches(definition, out var program, out _) ? program.Token : null;
    internal static IReadOnlyList<TokenDefinitionSpec> MixedTokensOf(CardDefinition definition) =>
        IsMixedGroup(definition.Name) && Matches(definition, out var program, out _) ? program.MixedTokens! : [];
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => Matches(definition, out var program, out var entry)
        && ability.Id == definition.Id + ":event0" && ability.Text == entry && ability.Trigger == TriggerType.OnEnterBattlefield
        && ability.NeedsOnBattlefield && ability.Step.Length == 0 && ability.Conditions.Count == 0
        && ability.Costs.Count == 0 && ability.Targets.Count == 0
        && (program.MixedTokens is { } group
            ? ability.Effects is [MixedBattlefieldTokenGroupEffect mixed] && mixed.Tokens.SequenceEqual(group.Select(token => token.DefinitionId))
            : program.Token is { } spec && (program.EnterTogether
                ? ability.Effects is [BattlefieldTokenGroupEffect { Tapped: false } batch]
                    && batch.Count == program.Count && batch.TokenDefinitionId == spec.DefinitionId
                : ability.Effects is [CreateTokenEffect { Amount: StaticValue { Value: var count }, Tapped: false,
                    CounterType: null, CounterAmount: null } token] && count == program.Count && token.TokenDefinitionId == spec.DefinitionId));
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptFixedEntryToken(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [TriggeredAbility trigger] && FixedEntryTokenRecipe.Supports(definition, trigger)
        && pool.GetTargetSpecs(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.Targets.Count == 0
        && spell.Effects.Count == 0 && spell.Activation.Count == 0
        && PriceMatches(pool, definition, spell, FixedEntryTokenRecipe.PriceOf(definition).Value,
            FixedEntryTokenRecipe.PriceOf(definition).Colors);
}
