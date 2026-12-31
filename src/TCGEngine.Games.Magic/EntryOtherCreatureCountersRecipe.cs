// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creature programs that give every other controlled creature a counter on entry.</summary>
internal static class EntryOtherCreatureCountersRecipe
{
    private const string Suffix = ":entry_other_creature_counters";
    private const string Tusker = "Ridgescale Tusker";
    private const string Avatar = "Avatar: The Last Airbender Eternal";

    private sealed record Printing(string Set, string Number, string Variant = "");

    private sealed record Program(string Subtype, int Power, int Toughness, string Cost, int Generic,
        MagicColors[] Colors, Printing[] Printings, string? Keyword = null, string? Subject = null)
    {
        internal string Text(string name) => (Keyword is null ? "" : Keyword + "$")
            + $"When {Subject ?? name} enters{(Subject is null ? " the battlefield" : "")}, put a +1/+1 counter on each other creature you control.";

        internal bool MatchesTypes(IReadOnlyList<string> types, bool allowLegacy = false) => Subject is null
            ? types is [MagicCardTypes.Creature, var subtype] && (subtype == Subtype || allowLegacy && subtype == "Beast" && Subtype == "Pangolin Beast")
            : types is ["Legendary", MagicCardTypes.Creature, var legendarySubtype] && legendarySubtype == Subtype;

        internal bool MatchesPrinting(string name, string id, string set, string number, string? cost, string text) =>
            cost == Cost && text == Text(name) && Printings.Any(p => p.Set == set && p.Number == number && id == Id(name, p));
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        [Tusker] = new("Pangolin Beast", 5, 5, "{3}{G}{G}", 3, [MagicColors.Green, MagicColors.Green], [new("Aether Revolt", "121")]),
        ["Supply Runners"] = new("Dog", 2, 2, "{4}{W}", 4, [MagicColors.White], [new("Jumpstart", "7"), new("Commander Masters", "63")]),
        ["Katara, Heroic Healer"] = new("Human Warrior Ally", 2, 3, "{4}{W}", 4, [MagicColors.White],
            [new(Avatar, "215"), new(Avatar, "269", "#1")], "Lifelink", "Katara"),
        ["The Falcon, Sam Wilson"] = new("Human Hero", 3, 3, "{4}{W}", 4, [MagicColors.White],
            [new("Marvel Super Heroes Commander", "837")], "Flying", "The Falcon"),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);
    private static string Id(string name, Printing printing) => XmageCard.Slug(name) + "|" + XmageCard.Slug(printing.Set) + printing.Variant;

    private static Program? MatchRow(XmageCard card) => Programs.TryGetValue(card.Name, out var program) && card.Loyalty is null
        && card.Power == program.Power.ToString(CultureInfo.InvariantCulture) && card.Toughness == program.Toughness.ToString(CultureInfo.InvariantCulture)
        && program.MatchesTypes(card.Types, allowLegacy: card.Name == Tusker)
        && program.MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText) ? program : null;

    // Upgrade the verified AER printing to its current Oracle subtype without changing its raw row.
    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> types) =>
        card.Name == Tusker && MatchRow(card) is { } program ? [MagicCardTypes.Creature, program.Subtype] : types;

    internal static OracleInterpreter.Result Read(XmageCard card) => MatchRow(card) is { } program
        ? new([new TriggeredAbility(card.Id + Suffix, card.Name, TriggerType.OnEnterBattlefield, [], [],
            [new OtherCreatureCountersEffect()], card.OracleText)], [], program.Keyword is { } keyword ? [keyword.ToLowerInvariant()] : [])
        : new([], [card.OracleText], []);

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.OracleText == card.RulesText && card.ManaValue == program.Generic
        && (program.Keyword is { } keyword ? card.Keywords.SequenceEqual([keyword.ToLowerInvariant()]) : card.Keywords.Count == 0)
        && card.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == program.Power && toughness == program.Toughness && program.MatchesTypes(card.Types)
        && program.MatchesPrinting(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.OracleText) ? program : null;

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0,
            Conditions.Count: 0, Targets.Count: 0, Effects: [OtherCreatureCountersEffect { ExcludeOriginal: true }] }
        && Programs.TryGetValue(ability.Name, out var program) && ability.Text == program.Text(ability.Name)
        && program.Printings.Any(p => ability.Id == Id(ability.Name, p) + Suffix) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Source(ability) == card.Id
        && Match(card) is not null && ability.Name == card.Name && ability.Text == card.OracleText;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.GetManaCost(card) is { } price && price.Value == program.Generic && price.Colors.SequenceEqual(program.Colors)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost legacy] && legacy.Cost.Colors.SequenceEqual(program.Colors)
        && legacy.Cost.Value == Math.Max(0, program.Generic - program.Colors.Length)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility entry] && Supports(card, entry);
}
