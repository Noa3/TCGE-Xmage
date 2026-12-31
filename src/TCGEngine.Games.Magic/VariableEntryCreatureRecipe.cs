// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete X creature programs that enter with the announced number of +1/+1 counters.</summary>
internal static class VariableEntryCreatureRecipe
{
    private const string DefenderText = "Defender (This creature can't attack.)";
    private sealed record Printing(string Set, string Number, string Cost, IReadOnlyList<MagicColors> Colors,
        string IdSuffix = "", bool ModernEntry = false, bool CompactTap = false, bool LegacyTapWord = false, string? EntryText = null,
        bool ModernActivation = false, bool EntryBeforeKeywords = false);
    private sealed record Program(string[] Types, string KeywordText, string[] Keywords, Printing[] Printings,
        bool Uncounterable = false, VariableEntryCreatureActivations.Package Activations = default, int XSymbols = 1,
        int Power = 0, int Toughness = 0);

    private static readonly IReadOnlyList<MagicColors> GreenBlue = Array.AsReadOnly(new[] { MagicColors.Green, MagicColors.Blue });
    private static readonly IReadOnlyList<MagicColors> BlueGreen = Array.AsReadOnly(new[] { MagicColors.Blue, MagicColors.Green });
    private static readonly IReadOnlyList<MagicColors> Green = Array.AsReadOnly(new[] { MagicColors.Green });
    private static readonly IReadOnlyList<MagicColors> TwoGreen = Array.AsReadOnly(new[] { MagicColors.Green, MagicColors.Green });
    private static readonly IReadOnlyList<MagicColors> RedGreen = Array.AsReadOnly(new[] { MagicColors.Red, MagicColors.Green });
    private static readonly IReadOnlyList<MagicColors> ThreeGreen = Array.AsReadOnly(new[] { MagicColors.Green, MagicColors.Green, MagicColors.Green });
    private static readonly IReadOnlyList<MagicColors> Red = Array.AsReadOnly(new[] { MagicColors.Red });
    private static readonly IReadOnlyList<MagicColors> White = Array.AsReadOnly(new[] { MagicColors.White });
    private static readonly IReadOnlyList<MagicColors> ThreeBlack = Array.AsReadOnly(new[] { MagicColors.Black, MagicColors.Black, MagicColors.Black });
    // Stumpsquall Hydra: an X creature whose X is read by its entry trigger (DistributeCastXAmongCommandersEffect, CastX), not by
    // entry counters; the ordinary interpreter reads that trigger.
    internal const string Stumpsquall = "Stumpsquall Hydra";
    private const string StumpsquallText = "When Stumpsquall Hydra enters the battlefield, distribute X +1/+1 counters among it and any number of commanders.";

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        [Stumpsquall] = new([MagicCardTypes.Creature, "Hydra"], "", [],
            [new("Commander Legends", "367", "{X}{G}{G}{G}", ThreeGreen, EntryText: StumpsquallText)], Power: 1, Toughness: 1),
        ["Endless One"] = new([MagicCardTypes.Creature, "Eldrazi"], "", [],
            [new("Prerelease Events", "259", "{X}", []), new("Battle for Zendikar", "8", "{X}", []), new("Commander Masters", "804", "{X}", [])]),
        ["Ivy Elemental"] = new([MagicCardTypes.Creature, "Elemental"], "", [],
            [new("Odyssey", "245", "{X}{G}", Green), new("Planechase", "74", "{X}{G}", Green), new("Ikoria: Lair of Behemoths", "161", "{X}{G}", Green)]),
        ["Nimbus Swimmer"] = new([MagicCardTypes.Creature, "Leviathan"], "Flying", [MagicKeywords.Flying],
            [new("Duel Decks: Elspeth vs. Kiora", "54", "{X}{U}{G}", BlueGreen), new("Gatecrash", "181", "{X}{G}{U}", GreenBlue),
             new("Jumpstart: Historic Horizons", "706", "{X}{G}{U}", GreenBlue)]),
        ["Shivan Devastator"] = new([MagicCardTypes.Creature, "Dragon Hydra"], "Flying, haste", [MagicKeywords.Flying, MagicKeywords.Haste],
            [new("Dominaria United", "143", "{X}{R}", Red)]),
        ["Shifting Wall"] = new([MagicCardTypes.Artifact, MagicCardTypes.Creature, "Wall"], DefenderText, [MagicKeywords.Defender],
            [new("Stronghold", "134", "{X}", [])]),
        [MagaRecipe.Name] = new(["Legendary", MagicCardTypes.Creature, "Human Wizard"], "", [],
            [new("Saviors of Kamigawa", "81", "{X}{B}{B}{B}", ThreeBlack),
             new("Saviors of Kamigawa", "81", "{X}{B}{B}{B}", ThreeBlack, ModernEntry: true, EntryText: "Maga enters with X +1/+1 counters on it.")]),
        ["Mistcutter Hydra"] = new([MagicCardTypes.Creature, "Hydra"], "Haste, protection from blue",
            [MagicKeywords.Haste, MagicKeywords.ProtectionColors.From("blue")],
            [new("Theros", "162", "{X}{G}", Green)], Uncounterable: true),
        ["Stonecoil Serpent"] = new([MagicCardTypes.Artifact, MagicCardTypes.Creature, "Snake"],
            "Reach, trample, protection from multicolored", [MagicKeywords.Reach, MagicKeywords.Trample, MagicKeywords.ProtectionFromMulticolored],
            [new("Throne of Eldraine", "235", "{X}", []), new("Throne of Eldraine", "385", "{X}", [], IdSuffix: "#1"),
             new("Commander Masters", "976", "{X}", []), new("Secrets of Strixhaven Commander", "356", "{X}", [], ModernEntry: true)]),
        ["Krakilin"] = new([MagicCardTypes.Creature, "Beast"], "", [],
            [new("Tempest", "129", "{X}{G}{G}", TwoGreen), new("Tempest Remastered", "177", "{X}{G}{G}", TwoGreen)],
            Activations: VariableEntryCreatureActivations.Package.Regeneration),
        ["Steelbane Hydra"] = new([MagicCardTypes.Creature, "Turtle Hydra"], "", [],
            [new("Throne of Eldraine", "322", "{X}{G}{G}", TwoGreen), new("New Capenna Commander", "313", "{X}{G}{G}", TwoGreen),
             new("Teenage Mutant Ninja Turtles Eternal", "52", "{X}{G}{G}", TwoGreen, ModernEntry: true),
             new("Secrets of Strixhaven Commander", "288", "{X}{G}{G}", TwoGreen, ModernEntry: true)],
            Activations: VariableEntryCreatureActivations.Package.ArtifactRemoval),
        ["Walking Ballista"] = new([MagicCardTypes.Artifact, MagicCardTypes.Creature, "Construct"], "", [],
            [new("Aether Revolt", "181", "{X}{X}", []), new("Double Masters", "306", "{X}{X}", []),
             new("Jumpstart 2022", "806", "{X}{X}", []), new("Fallout", "352", "{X}{X}", []),
             new("Final Fantasy Commander", "371", "{X}{X}", [], ModernEntry: true)],
            Activations: VariableEntryCreatureActivations.Package.Ballista, XSymbols: 2),
        [HangarbackWalkerRecipe.Name] = new([MagicCardTypes.Artifact, MagicCardTypes.Creature, "Construct"], "", [],
            [new("Magic Origins", "229", "{X}{X}", [], CompactTap: true), new("Masterpiece Series", "13", "{X}{X}", []),
             new("Jumpstart 2022", "772", "{X}{X}", []), new("Commander Masters", "951", "{X}{X}", []),
             new("Edge of Eternities Commander", "139", "{X}{X}", [], ModernEntry: true),
             new("Secrets of Strixhaven Commander", "348", "{X}{X}", [], ModernEntry: true)],
            Activations: VariableEntryCreatureActivations.Package.Walker, XSymbols: 2),
        [PrimordialHydraRecipe.Name] = new([MagicCardTypes.Creature, "Hydra"], "", [],
            [new("Magic 2012", "189", "{X}{G}{G}", TwoGreen), new("Magic 2013", "183", "{X}{G}{G}", TwoGreen),
             new("Media Inserts", "49", "{X}{G}{G}", TwoGreen), new("Jumpstart 2022", "712", "{X}{G}{G}", TwoGreen),
             new("Secrets of Strixhaven Commander", "284", "{X}{G}{G}", TwoGreen, ModernEntry: true)]),
        ["Apocalypse Hydra"] = new([MagicCardTypes.Creature, "Hydra"], "", [],
            [new("Conflux", "98", "{X}{R}{G}", RedGreen), new("Modern Masters 2015", "171", "{X}{R}{G}", RedGreen),
             new("Battlebond", "217", "{X}{R}{G}", RedGreen)], Activations: VariableEntryCreatureActivations.Package.Apocalypse),
        [LifebloodHydraRecipe.Name] = new([MagicCardTypes.Creature, "Hydra"], "Trample", [MagicKeywords.Trample],
            [new("Commander 2014", "45", "{X}{G}{G}{G}", ThreeGreen), new("Commander Anthology", "124", "{X}{G}{G}{G}", ThreeGreen),
             new("Commander Masters", "303", "{X}{G}{G}{G}", ThreeGreen),
             new("Secrets of Strixhaven Commander", "274", "{X}{G}{G}{G}", ThreeGreen, ModernEntry: true)]),
        [HydroidKrasisRecipe.Name] = new([MagicCardTypes.Creature, "Jellyfish Hydra Beast"], "Flying, trample",
            [MagicKeywords.Flying, MagicKeywords.Trample],
            [new("Ravnica Allegiance", "183", "{X}{G}{U}", GreenBlue), new("Modern Horizons 3 Commander", "266", "{X}{G}{U}", GreenBlue),
             new("Secrets of Strixhaven Commander", "315", "{X}{G}{U}", GreenBlue, ModernEntry: true)]),
        [VariableEntryCreatureFollowups.Goldvein] = new([MagicCardTypes.Creature, "Hydra"], "Vigilance, trample, haste",
            [MagicKeywords.Vigilance, MagicKeywords.Trample, MagicKeywords.Haste],
            [new("Outlaws of Thunder Junction", "167", "{X}{G}", Green),
             new("Secrets of Strixhaven Commander", "270", "{X}{G}", Green, ModernEntry: true)]),
        [VariableEntryCreatureFollowups.Marketback] = new([MagicCardTypes.Artifact, MagicCardTypes.Creature, "Construct"], "", [],
            [new("Aetherdrift", "235", "{X}{X}", [], ModernEntry: true)],
            Activations: VariableEntryCreatureActivations.Package.Growth, XSymbols: 2),
        [VariableEntryCreatureFollowups.Pterafractyl] = new([MagicCardTypes.Creature, "Dinosaur Fractal"], "Flying", [MagicKeywords.Flying],
            [new("Secrets of Strixhaven", "215", "{X}{G}{U}", GreenBlue, ModernEntry: true)], Power: 1),
        ["Mikaeus, the Lunarch"] = new(["Legendary", MagicCardTypes.Creature, "Human Cleric"], "", [],
            [new("From the Vault: Legends", "6", "{X}{W}", White), new("Innistrad", "23", "{X}{W}", White, LegacyTapWord: true),
             new("Jumpstart", "123", "{X}{W}", White), new("Midnight Hunt Commander", "89", "{X}{W}", White),
             new("Commander Legends: Battle for Baldur's Gate", "700", "{X}{W}", White),
             new("March of the Machine Commander", "197", "{X}{W}", White),
             new("Foundations Jumpstart", "225", "{X}{W}", White, EntryText: "Mikaeus, the Lunarch enters with X +1/+1 counters on it.")],
            Activations: VariableEntryCreatureActivations.Package.Mikaeus),
        ["Big Bertha"] = new(["Legendary", MagicCardTypes.Creature, "Mutant Hero"], "Vigilance", [MagicKeywords.Vigilance],
            [new("Marvel Super Heroes Commander", "714", "{X}{G}", Green, EntryText: "Big Bertha enters with X +1/+1 counters on her.")],
            Activations: VariableEntryCreatureActivations.Package.Bertha, Power: 1, Toughness: 1),
        [VariableEntryCreatureActivations.HaldirName] = new(["Legendary", MagicCardTypes.Creature, "Elf Soldier"], "Vigilance", [MagicKeywords.Vigilance],
            [new("Tales of Middle-earth Commander", "39", "{X}{G}", Green, EntryBeforeKeywords: true)],
            Activations: VariableEntryCreatureActivations.Package.Haldir),
        ["Savageborn Hydra"] = new([MagicCardTypes.Creature, "Hydra"], "Double strike", [MagicKeywords.DoubleStrike],
            [new("Dragon's Maze", "100", "{X}{R}{G}", RedGreen), new("Double Masters", "215", "{X}{R}{G}", RedGreen, ModernActivation: true)],
            Activations: VariableEntryCreatureActivations.Package.Savageborn),
        [VariableEntryCreatureActivations.FeralHydraName] = new([MagicCardTypes.Creature, "Hydra Beast"], "", [],
            [new("Archenemy", "53", "{X}{G}", Green), new("Shards of Alara", "131", "{X}{G}", Green),
             new("Battlebond", "197", "{X}{G}", Green), new("Jumpstart", "395", "{X}{G}", Green), new("Jumpstart 2022", "658", "{X}{G}", Green)],
            Activations: VariableEntryCreatureActivations.Package.Feral),
    };

    internal static bool Knows(string? name) => name is not null && Programs.ContainsKey(name);
    internal static int XSymbols(string name) => Programs.TryGetValue(name, out var program) ? program.XSymbols : 1;

    /// <summary>How many {X} symbols the printed spell cost holds (Decree of Justice's {X}{X}):
    /// a spell outside the creature programs counts its own printed symbols, at least one.</summary>
    internal static int XSymbols(CardDefinition definition) =>
        Programs.TryGetValue(definition.Name, out var program) ? program.XSymbols
        : Math.Max(1, (definition.PrintedManaCost ?? string.Empty).Split("{X}").Length - 1);

    private static Printing? Match(Program program, string name, string id, string set, string number,
        IReadOnlyList<string> types, string? price, string oracle) =>
        types.SequenceEqual(program.Types) ? program.Printings.FirstOrDefault(p => p.Set == set && p.Number == number && p.Cost == price
            && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set) + p.IdSuffix
            && oracle == (program.Uncounterable ? name + " can't be countered.$" : "")
                + (name == HydroidKrasisRecipe.Name ? HydroidKrasisRecipe.CastText + "$" : "")
                + EntryAndKeywords(program, p, name)
                + (name == "Apocalypse Hydra" ? " If X is 5 or more, it enters the battlefield with an additional X +1/+1 counters on it." : "")
                + (name == PrimordialHydraRecipe.Name ? PrimordialHydraRecipe.OracleTail(p.ModernEntry) : "")
                + (name == LifebloodHydraRecipe.Name ? "$" + LifebloodHydraRecipe.DeathText(p.ModernEntry) : "")
                + (name == HangarbackWalkerRecipe.Name ? "$" + HangarbackWalkerRecipe.DeathText(set, p.ModernEntry) : "")
                + VariableEntryCreatureActivations.OracleTail(program.Activations, p.ModernEntry || p.ModernActivation, p.CompactTap, p.LegacyTapWord)
                + (name switch
                {
                    VariableEntryCreatureFollowups.Goldvein => "$" + VariableEntryCreatureFollowups.GoldveinDeath(p.ModernEntry),
                    VariableEntryCreatureFollowups.Marketback => "$" + VariableEntryCreatureFollowups.MarketbackDeath,
                    VariableEntryCreatureFollowups.Pterafractyl => "$" + VariableEntryCreatureFollowups.PterafractylEntry,
                    MagaRecipe.Name => "$" + (p.ModernEntry ? MagaRecipe.ModernTrigger : MagaRecipe.LegacyTrigger),
                    _ => "",
                })) : null;

    private static string EntryAndKeywords(Program program, Printing printing, string name)
    {
        var entry = printing.EntryText ?? ((printing.ModernEntry ? "This creature enters with" : name + " enters the battlefield with")
            + " X +1/+1 counters on it.");
        if (program.KeywordText.Length == 0) return entry;
        return printing.EntryBeforeKeywords ? entry + "$" + program.KeywordText : program.KeywordText + "$" + entry;
    }

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) => Programs.TryGetValue(card.Name, out var program)
        && card.Power == program.Power.ToString(CultureInfo.InvariantCulture)
        && card.Toughness == program.Toughness.ToString(CultureInfo.InvariantCulture) && card.Loyalty is null
        && Match(program, card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.ManaCost, card.OracleText) is { } printing
        ? new(ReadAbilities(card, program, printing), [], Array.AsReadOnly(program.Keywords))
        : new([], [card.OracleText], []);

    private static IReadOnlyList<ICardAbility> ReadAbilities(XmageCard card, Program program, Printing printing)
    {
        var activations = VariableEntryCreatureActivations.Read(program.Activations, card.Id,
            printing.ModernEntry || printing.ModernActivation, printing.CompactTap, printing.LegacyTapWord);
        return card.Name switch
        {
            HangarbackWalkerRecipe.Name => [HangarbackWalkerRecipe.ReadDeath(card, printing.ModernEntry), .. activations],
            PrimordialHydraRecipe.Name => [PrimordialHydraRecipe.ReadUpkeep(card, printing.ModernEntry)],
            LifebloodHydraRecipe.Name => [LifebloodHydraRecipe.ReadDeath(card, printing.ModernEntry)],
            HydroidKrasisRecipe.Name => [HydroidKrasisRecipe.ReadCast(card)],
            VariableEntryCreatureFollowups.Goldvein => [VariableEntryCreatureFollowups.ReadGoldvein(card, printing.ModernEntry)],
            VariableEntryCreatureFollowups.Marketback => [.. activations, DeathCounterDrawRecipe.ReadMarketbackDeath(card)],
            VariableEntryCreatureFollowups.Pterafractyl => [VariableEntryCreatureFollowups.ReadPterafractyl(card)],
            MagaRecipe.Name => [MagaRecipe.Read(card)],
            _ => activations,
        };
    }

    private static Printing? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.OracleText == card.RulesText && card.Stats.Extra.Count == 0
        && card.Stats.Power == program.Power && card.Stats.Toughness == program.Toughness
        && card.ManaValue == 0 && card.Keywords.SequenceEqual(program.Keywords)
        && Match(program, card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.PrintedManaCost, card.OracleText) is { } printing
        && card.ManaColors.Count == printing.Colors.Count && card.ManaColors.Zip(printing.Colors).All(pair =>
            pair.First == pair.Second.ToString() || pair.First == pair.Second.Letter().ToString()) ? printing : null;

    internal static bool Matches(CardDefinition card) => Match(card) is not null;

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } printing
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(new MagicMana.ManaCost(0, printing.Colors))],
            [], [], card.OracleText) : null;

    internal static bool HasNoTargets(IReadOnlyList<CardInstanceId>? cards, IReadOnlyList<StackItemId>? stack, IReadOnlyList<PlayerId>? players) =>
        cards is { Count: 0 } && stack is { Count: 0 } && players is { Count: 0 };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } printing
        && pool.GetManaCost(card) is { Value: 0 } price && price.Colors.SequenceEqual(printing.Colors)
        && AcceptAbilities(card, printing, pool.GetAbilities(card))
        && (card.Abilities.Count == 0 || card.Abilities.SequenceEqual(pool.GetAbilities(card), ReferenceEqualityComparer.Instance))
        && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && IsSpell(card, pool.SpellEntryOf(card.Id), printing);

    private static bool AcceptAbilities(CardDefinition card, Printing printing, IReadOnlyList<ICardAbility> abilities)
    {
        if (card.Name == Stumpsquall)
            return abilities is [TriggeredAbility { Effects: [DistributeCastXAmongCommandersEffect] }];
        if (card.Name == PrimordialHydraRecipe.Name)
            return abilities is [TriggeredAbility upkeep] && PrimordialHydraRecipe.Supports(card, upkeep);
        if (card.Name == LifebloodHydraRecipe.Name)
            return abilities is [TriggeredAbility lifeblood] && LifebloodHydraRecipe.Supports(card, lifeblood);
        if (card.Name == HydroidKrasisRecipe.Name)
            return abilities is [TriggeredAbility cast] && HydroidKrasisRecipe.Supports(card, cast);
        if (card.Name == VariableEntryCreatureFollowups.Goldvein)
            return abilities is [TriggeredAbility goldvein] && VariableEntryCreatureFollowups.SupportsGoldvein(card, goldvein);
        if (card.Name == VariableEntryCreatureFollowups.Pterafractyl)
            return abilities is [TriggeredAbility pterafractyl] && VariableEntryCreatureFollowups.SupportsPterafractyl(card, pterafractyl);
        if (card.Name == MagaRecipe.Name)
            return abilities is [TriggeredAbility maga] && MagaRecipe.Supports(card, maga);
        if (card.Name == VariableEntryCreatureFollowups.Marketback)
        {
            if (abilities is not [ActivatedAbility grow, TriggeredAbility dies] || !DeathCounterDrawRecipe.SupportsDraw(card, dies)) return false;
            abilities = [grow];
        }
        if (card.Name == HangarbackWalkerRecipe.Name)
        {
            if (abilities is not [TriggeredAbility death, ActivatedAbility growth] || !HangarbackWalkerRecipe.Supports(card, death)) return false;
            abilities = [growth];
        }
        return VariableEntryCreatureActivations.Accept(Programs[card.Name].Activations, card.Id, printing.ModernEntry || printing.ModernActivation,
            printing.CompactTap, printing.LegacyTapWord, abilities);
    }

    internal static int EntryCounters(CardDefinition card, int x) => card.Name == Stumpsquall ? 0
        : card.Name == "Apocalypse Hydra" && x >= 5 ? (int)Math.Min(2L * x, int.MaxValue) : x;

    internal static bool PreventsCounter(CardDefinition card, ICardAbility? ability) =>
        Programs.TryGetValue(card.Name, out var program) && program.Uncounterable
        && Match(card) is { } printing && IsSpell(card, ability, printing);

    private static bool IsSpell(CardDefinition card, ICardAbility? ability, Printing printing) =>
        ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cost] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && cost.Cost.Value == 0 && cost.Cost.Colors.SequenceEqual(printing.Colors);
}
