// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creature programs whose printed characteristic-defining ability counts controlled Swamps.</summary>
internal static class SwampCreatureStatsRecipe
{
    private sealed record Program(string[] Types, int Generic, IReadOnlyList<MagicColors> Colors, bool Flying,
        bool BothStats, HashSet<(string Set, string Number)> Printings)
    {
        internal MagicMana.ManaCost Price => new(Generic, Colors);
        internal string Text(string name) => (Flying ? "Flying$" : "") + name
            + (BothStats ? "'s power and toughness are each equal to" : "'s power is equal to")
            + " the number of Swamps you control.";
    }

    private static readonly IReadOnlyList<string> Flying = Array.AsReadOnly(new[] { MagicKeywords.Flying });
    private static readonly IReadOnlyList<MagicColors> Black = Array.AsReadOnly(new[] { MagicColors.Black });
    private static readonly IReadOnlyList<MagicColors> TwoBlack = Array.AsReadOnly(new[] { MagicColors.Black, MagicColors.Black });
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Nightmare"] = new([MagicCardTypes.Creature, "Nightmare Horse"], 5, Black, true, true,
            [("Classic Sixth Edition", "146"), ("Eighth Edition", "150"), ("Fifth Edition", "46"), ("Fourth Edition", "34"),
             ("Limited Edition Alpha", "27"), ("Limited Edition Beta", "27"), ("Magic 2010", "107"), ("Magic 2014", "108"),
             ("Magic 2015", "276"), ("Ninth Edition", "150"), ("Revised Edition", "28"), ("Seventh Edition", "150"),
             ("Tenth Edition", "164"), ("Unlimited Edition", "27"), ("Welcome Deck 2016", "8"), ("Welcome Deck 2017", "17"),
             ("Arena Beginner Set", "54")]),
        ["Squelching Leeches"] = new([MagicCardTypes.Creature, "Leech"], 2, TwoBlack, false, true,
            [("Duel Decks: Nissa vs. Ob Nixilis", "62"), ("Journey into Nyx", "84"), ("Game Day", "34")]),
        ["Dakmor Sorceress"] = new([MagicCardTypes.Creature, "Human Wizard"], 5, Black, false, false,
            [("Portal Second Age", "11"), ("Starter 1999", "74")]),
        ["Sima Yi, Wei Field Marshal"] = new(["Legendary", MagicCardTypes.Creature, "Human Soldier"], 5, Black, false, false,
            [("Portal Three Kingdoms", "82")]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static bool Matches(Program program, string name, string id, string set, string number,
        IReadOnlyList<string> types, string? cost, string oracle, string? power, string? toughness)
    {
        // The bundled M15 printing stores 0/0 instead of the printed */*; the exact CDA still defines both stats.
        var powerField = (name, set, number) == ("Nightmare", "Magic 2015", "276") ? "0" : "*";
        return program.Printings.Contains((set, number)) && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
            && types.SequenceEqual(program.Types) && cost == program.Price.Describe() && oracle == program.Text(name)
            && power == powerField && toughness == (program.BothStats ? powerField : "4");
    }

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) =>
        Programs.TryGetValue(card.Name, out var program) && card.Loyalty is null
        && Matches(program, card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.ManaCost,
            card.OracleText, card.Power, card.Toughness)
            ? new([], [], program.Flying ? Flying : []) : new([], [card.OracleText], []);

    private static string? PrintedStat(CardDefinition card, string key) =>
        card.Extra.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.RulesText == card.OracleText && card.ManaValue == program.Generic
        && card.ManaColors.Count == program.Colors.Count && card.ManaColors.Zip(program.Colors).All(pair =>
            pair.First == pair.Second.ToString() || pair.First == pair.Second.Letter().ToString())
        && (program.Flying ? card.Keywords is [MagicKeywords.Flying] : card.Keywords.Count == 0)
        && card.Stats.Power == 0 && card.Stats.Toughness == (program.BothStats ? 0 : 4) && card.Stats.Extra.Count == 0
        && Matches(program, card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.PrintedManaCost,
            card.OracleText, PrintedStat(card, "printedPower"), PrintedStat(card, "printedToughness")) ? program : null;

    private static bool MatchesPrice(MagicMana.ManaCost actual, Program program) =>
        actual.Value == program.Generic && actual.Colors.SequenceEqual(program.Colors);

    internal static bool HasCharacteristic(CardDefinition definition) => Match(definition) is not null;
    internal static bool DefinesToughness(CardDefinition definition) => Match(definition) is { BothStats: true };

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
            [new MagicManaCost(program.Price)], [], [], card.OracleText) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && MatchesPrice(pool.GetManaCost(card), program) && pool.GetAbilities(card).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cost],
        } spell && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && MatchesPrice(cost.Cost, program);

    internal static (int Power, int Toughness)? CurrentBase(MatchState state, CardInstance card, CardDefinition definition)
    {
        if (card.IsFaceDown || Match(definition) is not { } program) return null;
        // CR 109.5 / 604.3: use the current controller of the spell or permanent, otherwise its owner.
        var player = card.Zone.Kind is ZoneKind.Stack or ZoneKind.Battlefield && card.Controller.IsValid
            ? card.Controller : card.Owner;
        var count = MagicRules.CountCurrentLands(state, player, MagicBasicLands.Swamp);
        return (count, program.BothStats ? count : definition.Stats.Toughness);
    }
}
