// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creature programs with an independent optional tap on entry or attack.</summary>
internal static class OptionalCreatureTapRecipe
{
    private const string EntrySuffix = ":entry-optional-tap";
    private const string AttackSuffix = ":attack-optional-tap";
    internal const string Instruction = "you may tap target creature.";
    internal const string Subject = "creature";
    private static readonly EntryPermanentTargetSpec Target = new(Subject);
    private sealed record Printing(string Set, string Number);
    private sealed record Program(string Subtype, string Cost, int Generic, int White, int Power, int Toughness,
        bool Flying, Printing[] Printings, bool OnAttack = false)
    {
        public string[] Types => [MagicCardTypes.Creature, Subtype];
        public string[] Keywords => Flying ? [MagicKeywords.Flying] : [];
        public TriggerType Event => OnAttack ? TriggerType.OnAttacks : TriggerType.OnEnterBattlefield;
        public string Suffix => OnAttack ? AttackSuffix : EntrySuffix;
    }

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Leonin Snarecaster"] = new("Cat Soldier", "{1}{W}", 1, 1, 2, 1, false,
            [new("Duel Decks: Speed vs. Cunning", "4"), new("Theros", "23"), new("Jumpstart 2022", "207")]),
        ["Niblis of the Mist"] = new("Spirit", "{2}{W}", 2, 1, 2, 1, true, [new("Dark Ascension", "15")]),
        ["Niblis of the Urn"] = new("Spirit", "{1}{W}", 1, 1, 1, 1, true, [new("Dark Ascension", "16")], OnAttack: true),
        ["Seasoned Marshal"] = Soldier("Human Soldier", new("Battle Royale Box Set", "67"),
            new("Duel Decks: Elspeth vs. Tezzeret", "15"), new("Eighth Edition", "44"), new("Ninth Edition", "42"),
            new("Portal", "188"), new("Seventh Edition", "40"), new("Urza's Saga", "44")),
        ["Alaborn Cavalier"] = Soldier("Human Knight", new("Duel Decks: Knights vs. Dragons", "18"), new("Portal Second Age", "121")),
        ["Flanking Troops"] = Soldier("Human Soldier", new Printing("Portal Three Kingdoms", "5")),
    };

    private static Program Soldier(string subtype, params Printing[] printings) =>
        new(subtype, "{2}{W}{W}", 2, 2, 2, 2, false, printings, OnAttack: true);

    internal static bool Knows(string name) => Programs.ContainsKey(name);
    private static string Sentence(string name, Program program) => program.OnAttack
        ? $"Whenever {name} attacks, {Instruction}" : $"When {name} enters the battlefield, {Instruction}";

    private static bool Matches(Program program, string name, string id, string set, string number,
        string? cost, IReadOnlyList<string> types, string text) => cost == program.Cost
        && types.SequenceEqual(program.Types)
        && program.Printings.Any(printing => printing.Set == set && printing.Number == number)
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
        && text == (program.Flying ? "Flying$" : "") + Sentence(name, program);

    private static bool Matches(CardDefinition card, out Program program) => Programs.TryGetValue(card.Name, out program!)
        && Matches(program, card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        && card.OracleText == card.RulesText && card.ManaValue == program.Generic && card.Stats.Extra.Count == 0
        && card.Stats.Power == program.Power && card.Stats.Toughness == program.Toughness && card.Keywords.SequenceEqual(program.Keywords);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program)
            || !Matches(program, card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
            || card.Power != program.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(CultureInfo.InvariantCulture))
            return new([], [card.OracleText], []);
        var trigger = new TriggeredAbility(card.Id + program.Suffix, card.Name + " — tap a creature", program.Event,
            [], [Target], [new OptionalCreatureTapEffect()], Sentence(card.Name, program),
            program.OnAttack ? [new BattleCryRecipe.SelfDeclaredAttackCondition()] : []);
        return new([trigger], [], program.Keywords);
    }

    internal static string? TriggerSource(ICardAbility ability)
    {
        if (ability is not TriggeredAbility { Targets: [EntryPermanentTargetSpec { Subject: Subject }], Effects: [OptionalCreatureTapEffect] } trigger)
            return null;
        return trigger switch
        {
            { Trigger: TriggerType.OnEnterBattlefield, Conditions.Count: 0 } when trigger.Id.EndsWith(EntrySuffix, StringComparison.Ordinal)
                => trigger.Id[..^EntrySuffix.Length],
            { Trigger: TriggerType.OnAttacks, Conditions: [BattleCryRecipe.SelfDeclaredAttackCondition] }
                when trigger.Id.EndsWith(AttackSuffix, StringComparison.Ordinal) => trigger.Id[..^AttackSuffix.Length],
            _ => null,
        };
    }

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card, out var program)
        && ability.Trigger == program.Event && TriggerSource(ability) == card.Id && ability.Text == Sentence(card.Name, program)
        && ability is { NeedsOnBattlefield: true, Step: "", Costs.Count: 0 };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out var program)
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && Supports(card, trigger)
        && pool.GetManaCost(card) is { } price && price.Value == program.Generic
        && price.Colors.SequenceEqual(Enumerable.Repeat(MagicColors.White, program.White))
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null;
}
