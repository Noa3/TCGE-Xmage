// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creature programs that create one predefined token when they die.</summary>
internal static class FixedDeathTokenRecipe
{
    internal const string TriggerSuffix = ":event0";
    private const string Treasure = "create a Treasure token.";
    private const string HistoricalTreasure = "create a colorless Treasure artifact token with \"{t}, Sacrifice this artifact: Add one mana of any color.\"";
    private sealed record Printing(string Set, string Number, string Text);
    private sealed record Program(MagicColors Color, string Subtypes, int Power, int Toughness,
        TokenDefinitionSpec Token, Printing[] Printings, bool Artifact = false)
    {
        public string Cost => Color == MagicColors.Red ? "{1}{R}" : "{1}{B}";
        public string[] Types => Artifact ? [MagicCardTypes.Artifact, MagicCardTypes.Creature, Subtypes] : [MagicCardTypes.Creature, Subtypes];
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Beamsaw Prospector"] = new(MagicColors.Black, "Human Artificer", 2, 1, DivertDisasterRecipe.Lander,
            [new("Edge of Eternities", "89", "When this creature dies, create a Lander token.")]),
        ["Dire Fleet Hoarder"] = new(MagicColors.Black, "Human Pirate", 2, 1, TreasureSpellRecipe.Treasure,
            [new("Ixalan", "102", "When Dire Fleet Hoarder dies, " + HistoricalTreasure),
             new("Double Masters", "84", "When Dire Fleet Hoarder dies, " + Treasure),
             new("Foundations Jumpstart", "422", "When Dire Fleet Hoarder dies, " + Treasure)]),
        ["Piggy Bank"] = new(MagicColors.Red, "Boar Toy", 3, 2, TreasureSpellRecipe.Treasure,
            [new("Duskmourn: House of Horror", "148", "When this creature dies, " + Treasure)], Artifact: true),
        ["Common Crook"] = new(MagicColors.Black, "Human Rogue Villain", 2, 2, TreasureSpellRecipe.Treasure,
            [new("Marvel's Spider-Man", "53", "When this creature dies, " + Treasure),
             new("Marvel Super Heroes Commander", "792", "When this creature dies, " + Treasure)]),
        ["Mintstrosity"] = new(MagicColors.Black, "Horror", 3, 1, FoodTokenRecipe.Token,
            [new("Wilds of Eldraine", "100", "When Mintstrosity dies, create a Food token.")]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    internal static bool IsDeathCandidate(string name) => Knows(name) || BattleCryRecipe.HasEntryDeathToken(name);

    private static bool Matches(Program program, string name, string id, string set, string number, string cost,
        string text, IReadOnlyList<string> types) => cost == program.Cost && types.SequenceEqual(program.Types)
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
        && program.Printings.Any(printing => printing.Set == set && printing.Number == number && printing.Text == text);

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Programs.TryGetValue(card.Name, out var program) && card.Power == program.Power.ToString(CultureInfo.InvariantCulture)
        && card.Toughness == program.Toughness.ToString(CultureInfo.InvariantCulture)
        && card.Loyalty is null && Matches(program, card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText, card.Types)
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, card.OracleText[..card.OracleText.IndexOf(',')], TriggerType.OnDestroyed,
            [], [], [new CreateTokenEffect(program.Token.DefinitionId)], card.OracleText, [new DiesAsItselfCondition()])], [], [])
        : new([], [card.OracleText], []);

    private static bool Matches(CardDefinition card, out Program program) => Programs.TryGetValue(card.Name, out program!)
        && card.OracleText == card.RulesText && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0
        && card.Stats.Power == program.Power && card.Stats.Toughness == program.Toughness
        && card.ManaValue == 1 && card.ManaColors.Count == 1 && (program.Color == MagicColors.Red
            ? card.ManaColors[0] is "Red" or "R" : card.ManaColors[0] is "Black" or "B")
        && Matches(program, card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost ?? string.Empty, card.OracleText, card.Types);

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) => Matches(card, out var program) ? program.Token : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility trigger) => Matches(card, out var program)
        && trigger.Id == card.Id + TriggerSuffix && trigger.Text == card.OracleText
        && trigger is { Trigger: TriggerType.OnDestroyed, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0,
            Conditions: [DiesAsItselfCondition], Effects: [CreateTokenEffect { Amount: StaticValue { Value: 1 }, Tapped: false,
                CounterType: null, CounterAmount: null } create] }
        && create.TokenDefinitionId == program.Token.DefinitionId
        || trigger.Trigger == TriggerType.OnDestroyed && BattleCryRecipe.SupportsToken(card, trigger);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out var program)
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && Supports(card, trigger)
        && pool.GetManaCost(card) is { Value: 1, Colors: [var color] } && color == program.Color
        // The legacy Xmage cost entries subtract the colored pip; GetManaCost supplies the actual cast price.
        && card.Costs is [MagicManaCost { Cost: { Value: 0, Colors: [var printed] } }] && printed == program.Color
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 0, Colors: [var registered] } }] && registered == program.Color
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null;
}
