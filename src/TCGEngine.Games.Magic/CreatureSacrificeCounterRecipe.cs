// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A selected creature pays for a permanent +1/+1 counter on the original source.</summary>
internal static class CreatureSacrificeCounterRecipe
{
    private const string Suffix = ":sacrifice_counter";
    private const string Broodlings = "Phyrexian Broodlings";
    private sealed record Program(string Subtype, string PrintedCost, int Generic, MagicColors[] Colors,
        int Stats, bool CostsOne, bool CannotBlock = false);

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Carrion Feeder"] = new("Zombie", "{B}", 0, [MagicColors.Black], 1, false, CannotBlock: true),
        ["Bloodflow Connoisseur"] = new("Vampire", "{2}{B}", 2, [MagicColors.Black], 1, false),
        ["Scarland Thrinax"] = new("Lizard", "{B}{R}{G}", 0, [MagicColors.Black, MagicColors.Red, MagicColors.Green], 2, false),
        [Broodlings] = new("Phyrexian Minion", "{1}{B}{B}", 1, [MagicColors.Black, MagicColors.Black], 2, true),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static string ActivationText(Program program, string subject) =>
        (program.CostsOne ? "{1}, " : string.Empty) + $"Sacrifice a creature: Put a +1/+1 counter on {subject}.";

    private static bool MatchesText(string name, Program program, string text) =>
        text == (program.CannotBlock ? $"{name} can't block.$" : string.Empty) + ActivationText(program, name)
        || text == (program.CannotBlock ? "This creature can't block.$" : string.Empty) + ActivationText(program, "this creature");

    internal static bool HasPrintedProgram(XmageCard card) => Programs.ContainsKey(card.Name)
        && HasPrintedProgram(card, XmageLegacyOracleCorrections.For(card) ?? card.OracleText);

    private static bool HasPrintedProgram(XmageCard card, string text) => Programs.TryGetValue(card.Name, out var program)
        && card.Types is [MagicCardTypes.Creature, var subtype]
        && (subtype == program.Subtype || card.Name == Broodlings && subtype == "Minion")
        && card.ManaCost == program.PrintedCost && MatchesText(card.Name, program, text)
        && card.Power == program.Stats.ToString(CultureInfo.InvariantCulture) && card.Toughness == card.Power && card.Loyalty is null;

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> types) =>
        card.Name == Broodlings && HasPrintedProgram(card, card.OracleText) ? [MagicCardTypes.Creature, Programs[Broodlings].Subtype] : types;

    internal static OracleInterpreter.Result Read(XmageCard card, string text)
    {
        if (!HasPrintedProgram(card, text)) return new([], card.Rules.Count == 0 ? [text] : card.Rules, []);
        var program = Programs[card.Name];
        ICost[] costs = program.CostsOne
            ? [new MagicManaCost(new(1, [])), new SacrificeCreatureActivationCost()] : [new SacrificeCreatureActivationCost()];
        var activation = text.Split('$')[^1];
        return new([new ActivatedAbility(card.Id + Suffix, "Put a +1/+1 counter on this creature", costs,
            [], [new AddCounterToSelfEffect(MagicCounters.PlusOnePlusOne)], activation)], [], []);
    }

    internal static bool IsCounterActivation(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0,
        Costs: [SacrificeCreatureActivationCost] or [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, SacrificeCreatureActivationCost],
        Effects: [AddCounterToSelfEffect { CounterType: MagicCounters.PlusOnePlusOne, Count: 1 }],
    } && ability.Id.EndsWith(Suffix, StringComparison.Ordinal);

    internal static bool SupportsSelected(CardDefinition card, ICardAbility ability) => Programs.TryGetValue(card.Name, out var program)
        && card.Types is [MagicCardTypes.Creature, var subtype] && subtype == program.Subtype && card.PrintedManaCost == program.PrintedCost
        && MatchesText(card.Name, program, card.OracleText) && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats.Power == program.Stats && card.Stats.Toughness == program.Stats && card.Stats.Extra.Count == 0
        && IsCounterActivation(ability) && ability.Id == card.Id + Suffix && ability.Text == card.OracleText.Split('$')[^1]
        && ability.Costs.Count == (program.CostsOne ? 2 : 1);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.ManaValue == program.Generic && CorrectCost(pool.GetManaCost(card), program)
        && card.Costs is [MagicManaCost direct] && CorrectCost(direct.Cost, program)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost registered] && CorrectCost(registered.Cost, program)
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility ability] && SupportsSelected(card, ability);

    private static bool CorrectCost(MagicMana.ManaCost cost, Program program) => cost.Value == program.Generic
        && cost.Colors.SequenceEqual(program.Colors);
}
