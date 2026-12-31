// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole creatures with mandatory temporary stats and/or keywords for their team on entry.</summary>
internal static class EntryTeamBoostRecipe
{
    private const string Suffix = ":entry_team_boost";

    private sealed record Program(string Subtype, int Power, int Toughness, int Generic, string Symbols,
        (string Set, string Number)[] Printings, int PowerBoost = 1, int ToughnessBoost = 1,
        string PrintedLine = "", string[]? Grants = null, bool Other = false, string? ShortEntrySet = null)
    {
        internal string Cost => "{" + Generic.ToString(CultureInfo.InvariantCulture) + "}"
            + string.Concat(Symbols.Select(symbol => "{" + symbol + "}"));
        internal MagicColors[] Colors { get; } = Symbols.Select(symbol => symbol switch
        {
            'W' => MagicColors.White, 'G' => MagicColors.Green, 'R' => MagicColors.Red,
            _ => throw new InvalidOperationException("Invalid mana symbol on an entry team-boost creature."),
        }).ToArray();
        internal IReadOnlyList<string> PrintedKeywords { get; } = PrintedLine.ToLowerInvariant()
            .Split(", ", StringSplitOptions.RemoveEmptyEntries);
        internal IReadOnlyList<string> GrantedKeywords => Grants ?? [];
        internal string Body => (Other ? "other " : "") + "creatures you control "
            + (PowerBoost != 0 || ToughnessBoost != 0 ? FormattableString.Invariant($"get +{PowerBoost}/+{ToughnessBoost}") : "")
            + (GrantedKeywords.Count == 0 ? "" : (PowerBoost != 0 || ToughnessBoost != 0 ? " and " : "")
                + "gain " + string.Join(" and ", GrantedKeywords)) + " until end of turn.";
        internal string Entry(string name, bool shortHeader) => $"When {name} enters"
            + (shortHeader ? "" : " the battlefield") + ", " + Body;
        internal string Text(string name, string set) => (PrintedLine.Length == 0 ? "" : PrintedLine + "$")
            + Entry(name, set == ShortEntrySet);

        internal bool Matches(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set) && Printings.Contains((set, number))
            && cost == Cost && types is [MagicCardTypes.Creature, var subtype] && subtype == Subtype && text == Text(name, set);
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Ampryn Tactician"] = new("Human Soldier", 3, 3, 2, "WW", [("Magic Origins", "2")]),
        ["Angel of the Dawn"] = new("Angel", 3, 3, 4, "W",
            [("Core Set 2019", "7"), ("Double Masters", "4"), ("Commander Legends", "6")],
            PrintedLine: "Flying", Grants: [MagicKeywords.Vigilance]),
        ["Civic Stalwart"] = new("Elephant Soldier", 3, 3, 3, "W", [("Ravnica Allegiance", "6")]),
        ["Dawnfeather Eagle"] = new("Bird", 3, 3, 4, "W", [("Aether Revolt", "14")],
            PrintedLine: "Flying", Grants: [MagicKeywords.Vigilance]),
        ["Earth-Origin Yak"] = new("Ox", 2, 4, 3, "W", [("Global Series Jiang Yanggu & Mu Yanling", "9")]),
        ["Earthshaker Giant"] = new("Giant Druid", 6, 6, 4, "GG", [("Game Night 2019", "5")],
            PowerBoost: 3, ToughnessBoost: 3, PrintedLine: "Trample", Grants: [MagicKeywords.Trample], Other: true),
        ["End-Raze Forerunners"] = new("Boar", 7, 7, 5, "GGG",
            [("Ravnica Allegiance", "124"), ("Kaldheim Commander", "61"), ("Commander Legends: Battle for Baldur's Gate", "822"),
                ("Game Night: Free-for-All", "97"), ("Bloomburrow Commander", "214")],
            PowerBoost: 2, ToughnessBoost: 2, PrintedLine: "Vigilance, trample, haste",
            Grants: [MagicKeywords.Vigilance, MagicKeywords.Trample], Other: true),
        ["Flame-Kin Zealot"] = new("Elemental Berserker", 2, 2, 1, "RRW",
            [("Duel Decks: Speed vs. Cunning", "17"), ("Ravnica: City of Guilds", "206"), ("Eternal Masters", "201")],
            Grants: [MagicKeywords.Haste]),
        ["Inspiring Captain"] = new("Human Knight", 3, 3, 3, "W",
            [("Shadows over Innistrad", "25"), ("Core Set 2020", "25"), ("Jumpstart", "111")]),
        ["Leonin Armorguard"] = new("Cat Soldier", 3, 3, 2, "GW", [("Alara Reborn", "72")]),
        ["Loxodon Sergeant"] = new("Elephant Soldier", 3, 3, 3, "W", [("War of the Spark", "21")],
            PowerBoost: 0, ToughnessBoost: 0, PrintedLine: "Vigilance", Grants: [MagicKeywords.Vigilance], Other: true),
        ["Malamet War Scribe"] = new("Cat Warrior", 4, 3, 3, "WW", [("The Lost Caverns of Ixalan", "21")], PowerBoost: 2),
        ["Terror of Mount Velus"] = new("Dragon", 5, 5, 5, "RR",
            [("Theros Beyond Death", "295"), ("Forgotten Realms Commander", "145"), ("Foundations", "549")],
            PowerBoost: 0, ToughnessBoost: 0, PrintedLine: "Flying, double strike", Grants: [MagicKeywords.DoubleStrike],
            ShortEntrySet: "Foundations"),
        ["Thundering Ceratok"] = new("Rhino", 4, 5, 4, "G", [("War of the Spark", "179")],
            PowerBoost: 0, ToughnessBoost: 0, PrintedLine: "Trample", Grants: [MagicKeywords.Trample], Other: true),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Loyalty is not null
            || card.Power != program.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(CultureInfo.InvariantCulture)
            || !program.Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        return new([new TriggeredAbility(card.Id + Suffix, card.Name, TriggerType.OnEnterBattlefield, [], [],
            [new ModifyControlledCreatureStatsEffect(program.PowerBoost, program.ToughnessBoost, ControlledCreatureStatFilter.All,
                program.GrantedKeywords, program.Other)], program.Entry(card.Name, card.SetName == program.ShortEntrySet))], [], program.PrintedKeywords);
    }

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.OracleText == card.RulesText && card.Keywords.SequenceEqual(program.PrintedKeywords)
        && card.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == program.Power && toughness == program.Toughness
        && program.Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        ? program : null;

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Conditions.Count: 0, Targets.Count: 0,
            Effects: [ModifyControlledCreatureStatsEffect { Filter: ControlledCreatureStatFilter.All } effect] }
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) && Programs.TryGetValue(ability.Name, out var program)
        && (ability.Text == program.Entry(ability.Name, false)
            || program.ShortEntrySet is not null && ability.Text == program.Entry(ability.Name, true))
        && effect.Power == program.PowerBoost && effect.Toughness == program.ToughnessBoost
        && effect.GrantedKeywords.SequenceEqual(program.GrantedKeywords) && effect.ExcludeOriginal == program.Other
        ? ability.Id[..^Suffix.Length] : null;

    internal static string? ExcludingSource(ICardAbility ability) => ability.Effects is [ModifyControlledCreatureStatsEffect { ExcludeOriginal: true }]
        ? Source(ability) : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Source(ability) == card.Id
        && Match(card) is { } program && ability.Name == card.Name && ability.Text == program.Entry(card.Name, card.SetCode == program.ShortEntrySet);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.GetManaCost(card) is { Value: var generic, Colors: var symbols } && generic == program.Generic
        && symbols.SequenceEqual(program.Colors)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost legacy] && legacy.Cost.Colors.SequenceEqual(program.Colors)
        && legacy.Cost.Value == Math.Max(0, program.Generic - program.Colors.Length)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility entry] && Supports(card, entry);
}
