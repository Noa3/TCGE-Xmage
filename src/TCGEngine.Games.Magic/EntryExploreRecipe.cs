// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class EntryExploreRecipe
{
    private const string Suffix = ":entry_explore";
    private sealed record Program(string Set, string Collector, string Subtype, int Power, int Toughness,
        string Cost, int Generic, MagicColors Color, bool ShortEntry = false, (string Set, string Collector)[]? Also = null)
    {
        internal string Id(string name, string? set = null) => XmageCard.Slug(name) + "|" + XmageCard.Slug(set ?? Set);
        // The same card printed again with the same words is the same program: a printing named here reads like the first.
        internal bool IsPrinting(string set, string number) => set == Set && number == Collector || Also?.Contains((set, number)) == true;
        internal bool MatchesText(string name, string text)
        {
            var exact = $"When {name} enters{(ShortEntry ? "" : " the battlefield")}, it explores.";
            return text == exact || name == "Seekers' Squire" && text == exact + " ";
        }
        internal bool Matches(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            IsPrinting(set, number) && id == Id(name, set) && cost == Cost
            && types is [MagicCardTypes.Creature, var subtype] && subtype == Subtype && MatchesText(name, text);
    }

    private const string Ixalan = "Ixalan", Caverns = "The Lost Caverns of Ixalan", Jumpstart = "Foundations Jumpstart";
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["River Herald Scout"] = new(Caverns, "72", "Merfolk Scout", 1, 2, "{1}{U}", 1, MagicColors.Blue),
        ["Cenote Scout"] = new(Caverns, "178", "Merfolk Scout", 1, 1, "{G}", 0, MagicColors.Green),
        ["Pathfinding Axejaw"] = new(Caverns, "206", "Dinosaur", 4, 3, "{3}{G}", 3, MagicColors.Green),
        ["Seekers' Squire"] = new(Ixalan, "121", "Human Scout", 1, 2, "{1}{B}", 1, MagicColors.Black),
        ["Tishana's Wayfinder"] = new(Ixalan, "211", "Merfolk Scout", 2, 2, "{2}{G}", 2, MagicColors.Green),
        ["Ixalli's Diviner"] = new(Jumpstart, "675", "Human Druid", 0, 3, "{1}{G}", 1, MagicColors.Green, true, [(Ixalan, "192")]),
        ["Merfolk Branchwalker"] = new(Jumpstart, "688", "Merfolk Scout", 2, 1, "{1}{G}", 1, MagicColors.Green, true, [(Ixalan, "197")]),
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
            [new EntryExploreEffect()], card.OracleText)], [], []);
    }

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.OracleText == card.RulesText && card.Keywords.Count == 0 && card.ManaValue == program.Generic
        && card.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == program.Power && toughness == program.Toughness
        && program.Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        ? program : null;

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0,
            Targets.Count: 0, Conditions.Count: 0, Effects: [EntryExploreEffect] }
        && Programs.TryGetValue(ability.Name, out var program) && program.MatchesText(ability.Name, ability.Text)
        && ability.Id.StartsWith(XmageCard.Slug(ability.Name) + "|", StringComparison.Ordinal) && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Source(ability) == card.Id
        && Match(card) is not null && ability.Text == card.OracleText && ability.Name == card.Name;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.GetManaCost(card) is { Value: var generic, Colors: [var color] } && generic == program.Generic && color == program.Color
        && pool.CostsEntryOf(card.Id) is [MagicManaCost legacy] && legacy.Cost.Colors.SequenceEqual([program.Color])
        && legacy.Cost.Value == Math.Max(0, program.Generic - 1)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility entry] && Supports(card, entry);
}

/// <summary>Explores using the original source incarnation and its current or last controller.</summary>
internal sealed class EntryExploreEffect : IEffect
{
    public string Id => "explore-entry-source";
    public string Describe() => "this creature explores";
}
