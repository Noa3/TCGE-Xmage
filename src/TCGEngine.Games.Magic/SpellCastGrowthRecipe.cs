// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creature programs that grow when a spell is cast.</summary>
internal static class SpellCastGrowthRecipe
{
    private const string Hydra = "Managorger Hydra";
    private const string Regent = "Sunscorch Regent";
    private const string Suffix = ":spell-cast-growth";
    private enum Filter { Any, WhiteBlueBlackOrRed, Green, Artifact, Enchantment, InstantOrSorcery, Noncreature, TargetsSource }
    private enum Payoff { SelfCounter, CounterAndGainLife, CounterAndProtectSource, GainTwoLife, DrawOne, TeamCounter, TeamTrample, CreateToken,
        ScryOne, CounterThenScry, PreventBlock, TapAndFreeze, PowerAndIntimidate, DestroyEnchantmentCreature, OptionalTap, ReanimateSmallCreature,
        Prowess }
    private const string OpposingCreature = "creature an opponent controls";
    private const string OpposingEnchantmentCreature = "enchantment creature an opponent controls";
    private sealed record Printing(string Set, string Number, string? Subject = null, string IdSuffix = "", string? SpellText = null,
        string HeroicPrefix = "Heroic - ", bool SubtypesAsWords = false, string? TokenText = null, bool UsesManaValue = false,
        bool ProwessReminder = false, bool FlyingReminder = false);
    private sealed record Program(string Subtype, string KeywordText, string Cost, int Generic,
        MagicColors[] Colors, int Power, int Toughness, Printing[] Printings, SpellCastWatcher? Watcher = null,
        Filter Filter = Filter.Any, Payoff Outcome = Payoff.SelfCounter, bool Legendary = false, int Counters = 1,
        TokenDefinitionSpec? Token = null)
    {
        public string[] Types => Legendary ? ["Legendary", MagicCardTypes.Creature, Subtype] : [MagicCardTypes.Creature, Subtype];
        public string[] Keywords { get; } = KeywordText.Split(", ", StringSplitOptions.RemoveEmptyEntries)
            .Select(keyword => keyword.ToLowerInvariant()).ToArray();
        public bool HasBattleCry => Keywords.Contains(MagicKeywords.BattleCry);
    }

    private const string CrusaderTokenText = "create a 1/1 red Soldier creature token with haste.";
    private const string VanguardTokenText = "create a 1/1 white Cat Soldier creature token with vigilance.";

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Bloodfire Expert"] = Prowess("Efreet Monk", "{2}{R}", 2, MagicColors.Red, 3, 1,
            new("Khans of Tarkir", "101", ProwessReminder: true), new("Foundations Jumpstart", "524")),
        ["Jeskai Student"] = Prowess("Human Monk", "{1}{W}", 1, MagicColors.White, 1, 3,
            new Printing("Khans of Tarkir", "14", ProwessReminder: true)),
        ["Umara Entangler"] = Prowess("Merfolk Rogue Ally", "{1}{U}", 1, MagicColors.Blue, 2, 1,
            new Printing("Oath of the Gatewatch", "65", ProwessReminder: true)),
        ["Sanguinary Mage"] = Prowess("Vampire Wizard", "{1}{R}", 1, MagicColors.Red, 1, 3,
            new Printing("Shadows over Innistrad", "178")),
        ["Vedalken Blademaster"] = Prowess("Vedalken Soldier", "{2}{U}", 2, MagicColors.Blue, 2, 3,
            new Printing("Kaladesh", "68")),
        ["Nimble-Blade Khenra"] = Prowess("Jackal Warrior", "{1}{R}", 1, MagicColors.Red, 1, 3,
            new Printing("Amonkhet", "145")),
        ["Lightning Visionary"] = Prowess("Minotaur Shaman", "{1}{R}", 1, MagicColors.Red, 2, 1,
            new Printing("Jumpstart", "22")),
        ["Agent of Atlas"] = Prowess("Human Spy Hero", "{1}{W}", 1, MagicColors.White, 2, 2,
            new Printing("Marvel Super Heroes", "3")),
        ["Monastery Swiftspear"] = new("Human Monk", "Haste, Prowess", "{R}", 0, [MagicColors.Red], 1, 2,
            [new("Khans of Tarkir", "118", ProwessReminder: true), new("The Brothers' War", "144")],
            SpellCastWatcher.You, Filter.Noncreature, Payoff.Prowess),
        ["Stormchaser Mage"] = new("Human Wizard", "Flying, haste, Prowess", "{U}{R}", 0, [MagicColors.Blue, MagicColors.Red], 1, 3,
            [new("Oath of the Gatewatch", "159", ProwessReminder: true)], SpellCastWatcher.You, Filter.Noncreature, Payoff.Prowess),
        ["Dragon Bell Monk"] = new("Human Monk", "Vigilance, Prowess", "{2}{W}", 2, [MagicColors.White], 2, 2,
            [new("Fate Reforged", "10", ProwessReminder: true)], SpellCastWatcher.You, Filter.Noncreature, Payoff.Prowess),
        ["Dragon-Style Twins"] = new("Human Monk", "Double strike, Prowess", "{3}{R}{R}", 3, [MagicColors.Red, MagicColors.Red], 3, 3,
            [new("Khans of Tarkir", "108", ProwessReminder: true), new("Prerelease Events", "98", ProwessReminder: true)],
            SpellCastWatcher.You, Filter.Noncreature, Payoff.Prowess),
        ["Jeskai Brushmaster"] = new("Orc Monk", "Double strike, Prowess", "{1}{U}{R}{W}", 1, [MagicColors.Blue, MagicColors.Red, MagicColors.White], 2, 4,
            [new("Tarkir: Dragonstorm", "195")], SpellCastWatcher.You, Filter.Noncreature, Payoff.Prowess),
        ["Lotus Path Djinn"] = FlyingProwess("Djinn Monk", "{3}{U}", 3, [MagicColors.Blue], 2, 3,
            new("Fate Reforged", "39", ProwessReminder: true)),
        ["Jeskai Windscout"] = FlyingProwess("Bird Scout", "{2}{U}", 2, [MagicColors.Blue], 2, 1,
            new("Khans of Tarkir", "44", ProwessReminder: true)),
        ["Riverwheel Aerialists"] = FlyingProwess("Djinn Monk", "{5}{U}", 5, [MagicColors.Blue], 4, 5,
            new("Khans of Tarkir", "51", ProwessReminder: true)),
        ["Ringwarden Owl"] = FlyingProwess("Bird", "{3}{U}{U}", 3, [MagicColors.Blue, MagicColors.Blue], 3, 3,
            new("Magic Origins", "68", ProwessReminder: true, FlyingReminder: true)),
        ["Niblis of Dusk"] = FlyingProwess("Spirit", "{2}{U}", 2, [MagicColors.Blue], 2, 1,
            new("Shadows over Innistrad", "76")),
        ["Mistral Singer"] = FlyingProwess("Siren", "{2}{U}", 2, [MagicColors.Blue], 2, 2,
            new("Core Set 2021", "58")),
        ["Wing Commando"] = FlyingProwess("Human Soldier", "{2}{U}", 2, [MagicColors.Blue], 2, 2,
            new("The Brothers' War", "73")),
        [Hydra] = new("Hydra", "Trample", "{2}{G}", 2, [MagicColors.Green], 1, 1,
            [new("Magic Origins", "186"), new("Prerelease Events", "223"), new("Commander 2016", "157"),
             new("Commander 2021", "199"), new("Commander Legends: Battle for Baldur's Gate", "828"),
             new("March of the Machine Commander", "307"), new("Bloomburrow Commander", "230")]),
        [Regent] = new("Dragon", "Flying", "{3}{W}{W}", 3, [MagicColors.White, MagicColors.White], 4, 3,
            [new("Dragons of Tarkir", "41"), new("Prerelease Events", "193"), new("Commander 2017", "74"),
             new("Commander 2021", "107"), new("March of the Machine Commander", "209"), new("Bloomburrow Commander", "158"),
             new("Final Fantasy Commander", "255", "this creature")], SpellCastWatcher.Opponent, Outcome: Payoff.CounterAndGainLife),
        ["Quirion Dryad"] = new("Dryad", "", "{1}{G}", 1, [MagicColors.Green], 1, 1,
            [new("Magic 2013", "184"), new("Planeshift", "89"), new("Tenth Edition", "287"),
             new("Core Set 2021", "198", SpellText: "a spell that's white, blue, black, or red")], SpellCastWatcher.You, Filter.WhiteBlueBlackOrRed),
        ["Titania's Chosen"] = new("Elf Archer", "", "{2}{G}", 2, [MagicColors.Green], 1, 1,
            [new("Commander 2014", "221"), new("Urza's Saga", "277"), new("Commander Anthology", "158")], Filter: Filter.Green),
        ["Citanul Druid"] = new("Human Druid", "", "{1}{G}", 1, [MagicColors.Green], 1, 1,
            [new("Antiquities", "61"), new("Masters Edition IV", "146")], SpellCastWatcher.Opponent, Filter.Artifact),
        ["Blessed Spirits"] = new("Spirit", "Flying", "{2}{W}", 2, [MagicColors.White], 2, 2,
            [new("Magic Origins", "7"), new("Jumpstart", "92"), new("Jumpstart 2022", "158")], SpellCastWatcher.You, Filter.Enchantment),
        ["Pyre Hound"] = new("Elemental Hound", "Trample", "{3}{R}", 3, [MagicColors.Red], 2, 3,
            [new("Shadows over Innistrad", "174")], SpellCastWatcher.You, Filter.InstantOrSorcery),
        ["Electrostatic Infantry"] = new("Dwarf Wizard", "Trample", "{1}{R}", 1, [MagicColors.Red], 1, 2,
            [new("Dominaria United", "122")], SpellCastWatcher.You, Filter.InstantOrSorcery),
        ["Deeproot Champion"] = new("Merfolk Shaman", "", "{1}{G}", 1, [MagicColors.Green], 1, 1,
            [new("Ixalan", "185")], SpellCastWatcher.You, Filter.Noncreature),
        ["Spellgorger Weird"] = new("Weird", "", "{2}{R}", 2, [MagicColors.Red], 2, 2,
            [new("War of the Spark", "145"), new("Core Set 2021", "161"), new("Jumpstart 2022", "605"),
             new("Foundations Jumpstart", "601")], SpellCastWatcher.You, Filter.Noncreature),
        ["Pyroceratops"] = new("Elemental Dinosaur", "Trample", "{3}{R}", 3, [MagicColors.Red], 2, 3,
            [new("Ikoria: Lair of Behemoths", "130")], SpellCastWatcher.You, Filter.Noncreature),
        ["Sprite Dragon"] = new("Faerie Dragon", "Flying, haste", "{U}{R}", 0, [MagicColors.Blue, MagicColors.Red], 1, 1,
            [new("Ikoria: Lair of Behemoths", "211"), new("Ikoria: Lair of Behemoths", "369", IdSuffix: "#1"),
             new("Ikoria: Lair of Behemoths", "382", IdSuffix: "#2"), new("Commander Legends: Battle for Baldur's Gate", "852")],
            SpellCastWatcher.You, Filter.Noncreature),
        ["Boar-q-pine"] = new("Boar Porcupine", "", "{2}{R}", 2, [MagicColors.Red], 2, 2,
            [new("Avatar: The Last Airbender", "124", "this creature")], SpellCastWatcher.You, Filter.Noncreature),
        ["Chandra's Emberling"] = new("Gremlin Elemental", "Haste", "{2}{R}", 2, [MagicColors.Red], 2, 2,
            [new("Reality Fracture", "76", "this creature")], SpellCastWatcher.You, Filter.Noncreature),
        ["Medusa, Inhuman Queen"] = new("Inhuman Noble Hero", "Vigilance, reach", "{2}{G}", 2, [MagicColors.Green], 2, 2,
            [new("Marvel Super Heroes Commander", "68", "Medusa"), new("Marvel Super Heroes Commander", "383", "Medusa", IdSuffix: "#1")],
            Filter: Filter.Noncreature, Legendary: true),
        ["Akroan Skyguard"] = Heroic("Human Soldier", "Flying", "{1}{W}", 1, [MagicColors.White], 1, 1, 1,
            new("Born of the Gods", "3", HeroicPrefix: "Heroic &mdash; "), new("Foundations Jumpstart", "159", HeroicPrefix: "Heroic -- ")),
        ["Satyr Hoplite"] = Heroic("Satyr Soldier", "", "{R}", 0, [MagicColors.Red], 1, 1, 1,
            new("Journey into Nyx", "110"), new("Foundations Jumpstart", "595", HeroicPrefix: "Heroic -- ")),
        ["Lagonna-Band Trailblazer"] = Heroic("Centaur Scout", "", "{W}", 0, [MagicColors.White], 0, 4, 1,
            new Printing("Journey into Nyx", "14")),
        ["War-Wing Siren"] = Heroic("Siren Soldier", "Flying", "{2}{U}", 2, [MagicColors.Blue], 1, 3, 1,
            new Printing("Journey into Nyx", "57")),
        ["Dawnbringer Charioteers"] = Heroic("Human Soldier", "Flying, lifelink", "{2}{W}{W}", 2, [MagicColors.White, MagicColors.White], 2, 4, 1,
            new("Journey into Nyx", "6"), new("Prerelease Events", "78", HeroicPrefix: "Heroic \uFFFD ")),
        ["Fabled Hero"] = Heroic("Human Soldier", "Double strike", "{1}{W}{W}", 1, [MagicColors.White, MagicColors.White], 2, 2, 1,
            new Printing("Theros", "12")),
        ["Wingsteed Rider"] = Heroic("Human Knight", "Flying", "{1}{W}{W}", 1, [MagicColors.White, MagicColors.White], 2, 2, 1,
            new("Theros", "36"), new("Foundations Jumpstart", "279", HeroicPrefix: "Heroic -- ")),
        ["Pheres-Band Thunderhoof"] = Heroic("Centaur Warrior", "", "{4}{G}", 4, [MagicColors.Green], 3, 4, 2,
            new Printing("Journey into Nyx", "134")),
        ["Setessan Oathsworn"] = Heroic("Satyr Warrior", "", "{1}{G}{G}", 1, [MagicColors.Green, MagicColors.Green], 1, 1, 2,
            new Printing("Born of the Gods", "138", HeroicPrefix: "Heroic   ", SubtypesAsWords: true)),
        ["Staunch-Hearted Warrior"] = Heroic("Human Warrior", "", "{3}{G}", 3, [MagicColors.Green], 2, 2, 2,
            new Printing("Theros", "179")),
        ["Centaur Battlemaster"] = Heroic("Centaur Warrior", "", "{3}{G}{G}", 3, [MagicColors.Green, MagicColors.Green], 3, 3, 3,
            new Printing("Theros", "154")),
        ["Favored Hoplite"] = new("Human Soldier", "", "{W}", 0, [MagicColors.White], 1, 2,
            [new("Theros", "13"), new("Foundations Jumpstart", "196", HeroicPrefix: "Heroic -- ")],
            SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.CounterAndProtectSource),
        ["Setessan Battle Priest"] = new("Human Cleric", "", "{1}{W}", 1, [MagicColors.White], 1, 3,
            [new("Theros", "29")], SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.GainTwoLife),
        ["Triton Fortune Hunter"] = new("Merfolk Soldier", "", "{2}{U}", 2, [MagicColors.Blue], 2, 2,
            [new("Theros", "69")], SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.DrawOne),
        ["Chorus of the Tides"] = new("Siren", "Flying", "{3}{U}", 3, [MagicColors.Blue], 3, 2,
            [new("Born of the Gods", "33", HeroicPrefix: "Heroic &mdash; ")], SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.ScryOne),
        ["Battlewise Hoplite"] = new("Human Soldier", "", "{W}{U}", 0, [MagicColors.White, MagicColors.Blue], 2, 2,
            [new("Theros", "189")], SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.CounterThenScry),
        ["Arena Athlete"] = new("Human", "", "{1}{R}", 1, [MagicColors.Red], 2, 1,
            [new("Theros", "113"), new("Foundations Jumpstart", "518", HeroicPrefix: "Heroic -- ")],
            SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.PreventBlock),
        ["Wavecrash Triton"] = new("Merfolk Wizard", "", "{2}{U}", 2, [MagicColors.Blue], 1, 4,
            [new("Theros", "74")], SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.TapAndFreeze),
        ["Akroan Line Breaker"] = new("Human Warrior", "", "{2}{R}", 2, [MagicColors.Red], 2, 1,
            [new("Journey into Nyx", "88")], SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.PowerAndIntimidate),
        ["Leonin Iconoclast"] = new("Cat Monk", "", "{3}{W}", 3, [MagicColors.White], 3, 2,
            [new("Journey into Nyx", "16")], SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.DestroyEnchantmentCreature),
        ["Elite Skirmisher"] = new("Human Soldier", "", "{2}{W}", 2, [MagicColors.White], 3, 1,
            [new("Born of the Gods", "8", HeroicPrefix: "Heroic &mdash; "),
             new("Foundations Jumpstart", "193", HeroicPrefix: "Heroic -- ")],
            SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.OptionalTap),
        ["Tethmos High Priest"] = new("Cat Cleric", "", "{2}{W}", 2, [MagicColors.White], 2, 3,
            [new("Journey into Nyx", "29"),
             new("Foundations Jumpstart", "271", HeroicPrefix: "Heroic -- ", UsesManaValue: true)],
            SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.ReanimateSmallCreature),
        ["Phalanx Leader"] = new("Human Soldier", "", "{W}{W}", 0, [MagicColors.White, MagicColors.White], 1, 1,
            [new("Theros", "26"), new("Game Day", "30", HeroicPrefix: "Heroic   ")],
            SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.TeamCounter),
        ["Anax and Cymede"] = new("Human Soldier", "First strike, vigilance", "{1}{R}{W}", 1, [MagicColors.Red, MagicColors.White], 3, 2,
            [new("Theros", "186"), new("Duel Decks: Heroes vs. Monsters", "11")],
            SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.TeamTrample, Legendary: true),
        ["Akroan Crusader"] = new("Human Soldier", "", "{R}", 0, [MagicColors.Red], 1, 1,
            [new("Theros", "111", TokenText: "put a 1/1 red Soldier creature token with haste onto the battlefield."),
             new("Foundations Jumpstart", "515", HeroicPrefix: "Heroic -- ", TokenText: CrusaderTokenText)],
            SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.CreateToken, Token: ReadToken(CrusaderTokenText)),
        ["Vanguard of Brimaz"] = new("Cat Soldier", "Vigilance", "{W}{W}", 0, [MagicColors.White, MagicColors.White], 2, 2,
            [new("Born of the Gods", "29", HeroicPrefix: "Heroic   ", SubtypesAsWords: true,
                TokenText: "put a 1/1 white Cat Soldier creature token with vigilance onto the battlefield.")],
            SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.CreateToken, Token: ReadToken(VanguardTokenText)),
        ["Rosnakht, Heir of Rohgahh"] = new("Kobold Warrior", "Battle cry", "{R}", 0, [MagicColors.Red], 0, 1,
            [new("Dominaria United Commander", "25", HeroicPrefix: "Heroic -- ",
                TokenText: "create a 0/1 red Kobold creature token named Kobolds of Kher Keep.")],
            SpellCastWatcher.You, Filter.TargetsSource, Outcome: Payoff.CreateToken, Legendary: true, Token: FixedTokenLandRecipe.KherKeepToken),
    };

    private static TokenDefinitionSpec ReadToken(string text) => TokenDefinitionReader.Read(text)
        ?? throw new InvalidOperationException("An exact cast-trigger token instruction is unreadable.");

    private static Program Heroic(string subtype, string keywords, string cost, int generic, MagicColors[] colors,
        int power, int toughness, int counters, params Printing[] printings) =>
        new(subtype, keywords, cost, generic, colors, power, toughness, printings, SpellCastWatcher.You, Filter.TargetsSource, Counters: counters);

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static Program Prowess(string subtype, string cost, int generic, MagicColors color,
        int power, int toughness, params Printing[] printings) =>
        new(subtype, "Prowess", cost, generic, [color], power, toughness, printings, SpellCastWatcher.You, Filter.Noncreature, Payoff.Prowess);

    private static Program FlyingProwess(string subtype, string cost, int generic, MagicColors[] colors,
        int power, int toughness, Printing printing) =>
        new(subtype, "Flying, Prowess", cost, generic, colors, power, toughness, [printing], SpellCastWatcher.You, Filter.Noncreature, Payoff.Prowess);

    private const string ProwessReminder = " (Whenever you cast a noncreature spell, this creature gets +1/+1 until end of turn.)";
    private const string FlyingReminder = " (This creature can't be blocked except by creatures with flying or reach.)";

    private static string ProwessText(Program program, Printing printing) => (program.KeywordText switch
    {
        "Flying, Prowess" => "Flying" + (printing.FlyingReminder ? FlyingReminder : "") + "$",
        "Haste, Prowess" => "Haste$",
        "Flying, haste, Prowess" => "Flying, haste$",
        "Vigilance, Prowess" => "Vigilance$",
        "Double strike, Prowess" => "Double strike$",
        _ => "",
    }) + "Prowess" + (printing.ProwessReminder ? ProwessReminder : "");

    private static bool MatchesPrintedStats(XmageCard card, Program program) => card.Loyalty is null
        && card.Power == program.Power.ToString(CultureInfo.InvariantCulture)
        && card.Toughness == program.Toughness.ToString(CultureInfo.InvariantCulture);

    internal static IReadOnlyList<string> CorrectImportedTypes(XmageCard card, IReadOnlyList<string> types)
    {
        // XMage misspells both subtypes on this printing. Keep the catalogue bytes and ID intact.
        if (card.Name != "Vedalken Blademaster" || card.Types is not [MagicCardTypes.Creature, "Vedaklen Solider"])
            return types;
        var program = Programs[card.Name];
        var corrected = program.Types;
        return MatchesPrintedStats(card, program)
            && Matches(program, card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText, corrected)
            ? corrected : types;
    }

    private static bool Matches(Program program, string name, string id, string set, string number, string? cost,
        string text, IReadOnlyList<string> types) => cost == program.Cost
        && program.Printings.Any(printing => printing.Set == set && printing.Number == number
            && types.SequenceEqual(printing.SubtypesAsWords ? [MagicCardTypes.Creature, .. program.Subtype.Split(' ')] : program.Types)
            && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set) + printing.IdSuffix
            && text == (program.Outcome == Payoff.Prowess
                ? ProwessText(program, printing)
                : (program.KeywordText.Length == 0 ? "" : program.KeywordText + "$") + Sentence(program, printing, name)));

    private static string Sentence(Program program, Printing printing, string name)
    {
        var caster = program.Watcher switch { SpellCastWatcher.You => "you cast", SpellCastWatcher.Opponent => "an opponent casts", _ => "a player casts" };
        var heroic = program.Filter == Filter.TargetsSource;
        var spell = heroic ? $"a spell that targets {name}" : printing.SpellText ?? FilterText(program.Filter);
        var counters = program.Counters switch { 2 => "two +1/+1 counters", 3 => "three +1/+1 counters", _ => "a +1/+1 counter" };
        var selfCounter = $"put {counters} on {printing.Subject ?? name}";
        var body = program.Outcome switch
        {
            Payoff.CounterAndGainLife => selfCounter + " and you gain 1 life.",
            Payoff.CounterAndProtectSource => selfCounter + " and prevent all damage that would be dealt to it this turn.",
            Payoff.GainTwoLife => "you gain 2 life.",
            Payoff.DrawOne => "draw a card.",
            Payoff.ScryOne => "scry 1.",
            Payoff.CounterThenScry => selfCounter + ", then scry 1. (To scry 1, look at the top card of your library, then you may put that card on the bottom of your library.)",
            Payoff.PreventBlock => "target " + OpposingCreature + " can't block this turn.",
            Payoff.TapAndFreeze => "tap target " + OpposingCreature + ". That creature doesn't untap during its controller's next untap step.",
            Payoff.PowerAndIntimidate => name + " gets +2/+0 and gains intimidate until end of turn.",
            Payoff.DestroyEnchantmentCreature => "destroy target " + OpposingEnchantmentCreature + ".",
            Payoff.OptionalTap => OptionalCreatureTapRecipe.Instruction,
            Payoff.ReanimateSmallCreature => SmallCreatureReanimationRecipe.Instruction(printing.UsesManaValue),
            Payoff.TeamCounter => "put a +1/+1 counter on each creature you control.",
            Payoff.TeamTrample => "creatures you control get +1/+1 and gain trample until end of turn.",
            Payoff.CreateToken => printing.TokenText!,
            _ => selfCounter + ".",
        };
        return (heroic ? printing.HeroicPrefix : "") + $"Whenever {caster} {spell}, {body}";
    }

    private static string FilterText(Filter filter) => filter switch
    {
        Filter.Any => "a spell",
        Filter.WhiteBlueBlackOrRed => "a white, blue, black, or red spell",
        Filter.Green => "a green spell",
        Filter.Artifact => "an artifact spell",
        Filter.Enchantment => "an enchantment spell",
        Filter.InstantOrSorcery => "an instant or sorcery spell",
        Filter.Noncreature => "a noncreature spell",
        Filter.TargetsSource => "a spell that targets this creature",
        _ => throw new ArgumentOutOfRangeException(nameof(filter)),
    };

    private sealed record CastSpellFilter(Filter Filter) : IEventAwareCondition
    {
        public bool IsMet(EffectContext context) => false;
        public string Describe() => FilterText(Filter);

        public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects)
        {
            if (subjects is not [var spell] || context.State.Cards.TryGet(spell) is not { Zone.Kind: ZoneKind.Stack }) return false;
            var state = context.State;
            bool Type(string type) => MagicRules.HasCurrentType(state, spell, type);
            bool Color(string color) => MagicRules.HasCurrentColor(state, spell, color);
            return Filter switch
            {
                Filter.WhiteBlueBlackOrRed => Color("white") || Color("blue") || Color("black") || Color("red"),
                Filter.Green => Color("green"),
                Filter.Artifact => Type(MagicCardTypes.Artifact),
                Filter.Enchantment => Type(MagicCardTypes.Enchantment),
                Filter.InstantOrSorcery => Type(MagicCardTypes.Instant) || Type(MagicCardTypes.Sorcery),
                Filter.Noncreature => !Type(MagicCardTypes.Creature),
                Filter.TargetsSource => state.Stack.Any(entry => entry.Kind == StackItemKind.Spell
                    && entry.SourceCard == spell && entry.Resolution.Targets.Contains(context.Resolution.Source)),
                _ => false,
            };
        }
    }

    private static IEnumerable<ICondition> Conditions(Program program)
    {
        if (program.Watcher is { } watcher) yield return new SpellCasterCondition(watcher);
        if (program.Filter != Filter.Any) yield return new CastSpellFilter(program.Filter);
    }

    private static bool MatchesConditions(Program program, IReadOnlyList<ICondition> actual)
    {
        var index = 0;
        if (program.Watcher is { } watcher)
        {
            if (actual.Count == 0 || actual[index] is not SpellCasterCondition caster || caster.Watcher != watcher) return false;
            index++;
        }
        return program.Filter == Filter.Any ? actual.Count == index
            : actual.Count == index + 1 && actual[index] is CastSpellFilter filter && filter.Filter == program.Filter;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || !MatchesPrintedStats(card, program)
            || !Matches(program, card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText,
                CorrectImportedTypes(card, card.Types)))
            return new([], [card.OracleText], []);
        AddCounterToSelfEffect Counter() => new(MagicCounters.PlusOnePlusOne, program.Counters);
        IEffect[] effects = program.Outcome switch
        {
            Payoff.CounterAndGainLife => [Counter(), new ChangeLifeEffect(1)],
            Payoff.CounterAndProtectSource => [Counter(), new PreventSourceDamageThisTurnEffect()],
            Payoff.GainTwoLife => [new ChangeLifeEffect(2)],
            Payoff.DrawOne => [new DrawCardsEffect(1)],
            Payoff.ScryOne => [new EntryScryEffect(1)],
            Payoff.CounterThenScry => [Counter(), new EntryScryEffect(1)],
            Payoff.PreventBlock => [new CannotBlockUntilEndOfTurnEffect()],
            Payoff.TapAndFreeze => [new TapTargetEffect(), new SkipTargetsNextUntapEffect()],
            Payoff.PowerAndIntimidate => [new ModifySourceStatsEffect(2, 0), new GrantSourceIntimidateEffect()],
            Payoff.Prowess => [new ModifySourceStatsEffect(1, 1)],
            Payoff.DestroyEnchantmentCreature => [new DestroyEffect()],
            Payoff.OptionalTap => [new OptionalCreatureTapEffect()],
            Payoff.ReanimateSmallCreature => [new ReturnGraveyardCreatureToBattlefieldEffect()],
            Payoff.TeamCounter => [new PutCounterOnControlledCreaturesEffect()],
            Payoff.TeamTrample => [new ModifyControlledCreatureStatsEffect(1, 1, ControlledCreatureStatFilter.All, MagicKeywords.Trample)],
            Payoff.CreateToken => [new CreateTokenEffect(program.Token!.DefinitionId)],
            _ => [Counter()],
        };
        var label = program.Outcome == Payoff.Prowess ? " — prowess"
            : IsIndependent(program.Outcome) || program.Outcome is Payoff.CounterThenScry or Payoff.PowerAndIntimidate
                ? " — heroic" : " — grow";
        var ability = new TriggeredAbility(card.Id + Suffix, card.Name + label, TriggerType.OnSpellCast,
            [], program.Outcome == Payoff.ReanimateSmallCreature ? [SmallCreatureReanimationRecipe.Target]
                : TargetSubject(program.Outcome) is { } subject ? [new EntryPermanentTargetSpec(subject)] : [],
            effects, card.OracleText, Conditions(program).ToArray());
        return new(program.HasBattleCry ? [BattleCryRecipe.CreateTrigger(card), ability] : [ability], [], Array.AsReadOnly(program.Keywords));
    }

    private static bool Matches(CardDefinition card, out Program program) => Programs.TryGetValue(card.Name, out program!)
        && card.OracleText == card.RulesText && card.Keywords.SequenceEqual(program.Keywords) && card.Stats.Extra.Count == 0
        && card.Stats.Power == program.Power && card.Stats.Toughness == program.Toughness
        && card.ManaValue == program.Generic && Matches(program, card.Name, card.Id, card.SetCode, card.CollectorNumber,
            card.PrintedManaCost, card.OracleText, card.Types);

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card, out var program)
        && ability.Id == card.Id + Suffix && ability.Text == card.OracleText
        && ability is { Trigger: TriggerType.OnSpellCast, NeedsOnBattlefield: true, Step: "", Costs.Count: 0 }
        && (program.Outcome == Payoff.ReanimateSmallCreature ? SmallCreatureReanimationRecipe.HasInstruction(ability)
            : TargetSubject(program.Outcome) is { } subject
                ? ability.Targets is [EntryPermanentTargetSpec target] && target.Subject == subject : ability.Targets.Count == 0)
        && MatchesConditions(program, ability.Conditions)
        && MatchesEffects(program, ability.Effects);

    private static bool MatchesEffects(Program program, IReadOnlyList<IEffect> effects)
    {
        bool IsSelfCounter(IEffect effect) => effect is AddCounterToSelfEffect { CounterType: MagicCounters.PlusOnePlusOne } counter
            && counter.Count == program.Counters;
        return program.Outcome switch
        {
            Payoff.CounterAndGainLife => effects is [var counter, ChangeLifeEffect { Value: StaticValue { Value: 1 }, Who: null }] && IsSelfCounter(counter),
            Payoff.CounterAndProtectSource => effects is [var counter, PreventSourceDamageThisTurnEffect] && IsSelfCounter(counter),
            Payoff.GainTwoLife => effects is [ChangeLifeEffect { Value: StaticValue { Value: 2 }, Who: null }],
            Payoff.DrawOne => effects is [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }],
            Payoff.ScryOne => effects is [EntryScryEffect { Count: 1, ForActivation: false }],
            Payoff.CounterThenScry => effects is [var counter, EntryScryEffect { Count: 1, ForActivation: false }] && IsSelfCounter(counter),
            Payoff.PreventBlock => effects is [CannotBlockUntilEndOfTurnEffect],
            Payoff.TapAndFreeze => effects is [TapTargetEffect, SkipTargetsNextUntapEffect],
            Payoff.PowerAndIntimidate => effects is [ModifySourceStatsEffect { Power: 2, Toughness: 0, DurationText: "until end of turn" }, GrantSourceIntimidateEffect],
            Payoff.Prowess => effects is [ModifySourceStatsEffect { Power: 1, Toughness: 1, DurationText: "until end of turn" }],
            Payoff.DestroyEnchantmentCreature => effects is [DestroyEffect { NoRegeneration: false }],
            Payoff.OptionalTap => effects is [OptionalCreatureTapEffect],
            Payoff.ReanimateSmallCreature => effects is [ReturnGraveyardCreatureToBattlefieldEffect],
            Payoff.TeamCounter => effects is [PutCounterOnControlledCreaturesEffect { Amount: 1 }],
            Payoff.TeamTrample => effects is [ModifyControlledCreatureStatsEffect
                { Power: 1, Toughness: 1, Filter: ControlledCreatureStatFilter.All,
                    GrantedKeywords: [MagicKeywords.Trample], ExcludeOriginal: false }],
            Payoff.CreateToken => effects is [CreateTokenEffect
                { Amount: StaticValue { Value: 1 }, Tapped: false, CounterType: null, CounterAmount: null } create]
                && program.Token?.DefinitionId == create.TokenDefinitionId,
            _ => effects is [var counter] && IsSelfCounter(counter),
        };
    }

    private static bool IsIndependent(Payoff payoff) =>
        payoff is Payoff.GainTwoLife or Payoff.DrawOne or Payoff.TeamCounter or Payoff.TeamTrample or Payoff.CreateToken or Payoff.ScryOne
            or Payoff.ReanimateSmallCreature
            || TargetSubject(payoff) is not null;

    private static string? TargetSubject(Payoff payoff) => payoff switch
    {
        Payoff.PreventBlock or Payoff.TapAndFreeze => OpposingCreature,
        Payoff.DestroyEnchantmentCreature => OpposingEnchantmentCreature,
        Payoff.OptionalTap => OptionalCreatureTapRecipe.Subject,
        _ => null,
    };

    internal static bool HasTargetedHeroic(string name) => Programs.TryGetValue(name, out var program) && TargetSubject(program.Outcome) is not null;
    internal static bool IsTargetedHeroic(ICardAbility ability) => TriggerSource(ability) is not null
        && (ability.Targets is [EntryPermanentTargetSpec { Subject: OpposingCreature }]
                && ability.Effects is [CannotBlockUntilEndOfTurnEffect] or [TapTargetEffect, SkipTargetsNextUntapEffect]
            || ability.Targets is [EntryPermanentTargetSpec { Subject: OpposingEnchantmentCreature }]
                && ability.Effects is [DestroyEffect { NoRegeneration: false }]
            || IsOptionalTap(ability));

    internal static bool IsOptionalTap(ICardAbility ability) => TriggerSource(ability) is not null
        && ability.Targets is [EntryPermanentTargetSpec { Subject: OptionalCreatureTapRecipe.Subject }]
        && ability.Effects is [OptionalCreatureTapEffect];

    internal static bool IsReanimation(ICardAbility ability) => TriggerSource(ability) is not null
        && SmallCreatureReanimationRecipe.HasInstruction(ability);

    internal static IEffect[] EffectsWithoutOriginal(MagicCardPool pool, ICardAbility ability, IEffect[] effects)
    {
        if (TriggerSource(ability) is not { } id || pool.Find(id) is not { } definition || !Matches(definition, out var program)
            || !MatchesEffects(program, effects)) return [];
        if (IsIndependent(program.Outcome)) return effects;
        return (program.Outcome is Payoff.CounterAndGainLife or Payoff.CounterThenScry) ? [effects[1]] : [];
    }

    internal static string? TriggerSource(ICardAbility ability) => ability is TriggeredAbility { Trigger: TriggerType.OnSpellCast }
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) ? ability.Id[..^Suffix.Length] : null;

    internal static EntryScryEffect? TerminalHeroicScry(ICardAbility ability) => TriggerSource(ability) is null ? null : ability.Effects switch
    {
        [EntryScryEffect { Count: 1, ForActivation: false } scry] => scry,
        [AddCounterToSelfEffect { CounterType: MagicCounters.PlusOnePlusOne, Count: 1 },
            EntryScryEffect { Count: 1, ForActivation: false } scry] => scry,
        _ => null,
    };

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) => Matches(card, out var program) ? program.Token : null;

    internal static bool HasBattleCryCompanion(CardDefinition card) => Matches(card, out var program) && program.HasBattleCry;

    private static bool MatchesAbilities(MagicCardPool pool, CardDefinition card, Program program) => program.HasBattleCry
        ? pool.GetAbilities(card) is [TriggeredAbility battleCry, TriggeredAbility cast]
            && BattleCryRecipe.Supports(card, battleCry) && Supports(card, cast)
        : pool.GetAbilities(card) is [TriggeredAbility castOnly] && Supports(card, castOnly);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out var program)
        && MatchesAbilities(pool, card, program)
        && (program.Token is not { } token || pool.HasRuntimeTokenDefinition(token.DefinitionId))
        && pool.GetManaCost(card) is { } price && price.Value == program.Generic && price.Colors.SequenceEqual(program.Colors)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null;

    private sealed class GrantSourceIntimidateEffect : EffectComponent
    {
        public override string Id => "magic:source-intimidate-until-eot";
        public override string Describe() => "this creature gains intimidate until end of turn";
        public override void Resolve(EffectContext context)
        {
            // The spell-cast trigger executor already checked the original incarnation.
            if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
                GrantKeywordUntilEndOfTurnEffect.TryGrant(source, MagicKeywords.Intimidate, context.State.TurnNumber);
        }
    }
}
