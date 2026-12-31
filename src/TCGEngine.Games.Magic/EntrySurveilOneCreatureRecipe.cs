// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creature programs whose only triggered effect is a terminal Surveil 1.</summary>
internal static class EntrySurveilOneCreatureRecipe
{
    internal const string TriggerSuffix = ":entry_surveil_one";
    private sealed record Program(string Name, string Set, string Number, string Subtypes, int Power, int Toughness,
        string Keyword, string KeywordText, int Generic, MagicColors Color, string Cost, string Clause)
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        internal bool Matches(string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            id == Id && set == Set && number == Number && cost == Cost && types.SequenceEqual([MagicCardTypes.Creature, Subtypes])
            && text == KeywordText + "$" + Clause;
    }

    private static readonly Program[] Programs =
    [
        new("Barrier of Bones", "Guilds of Ravnica", "61", "Skeleton Wall", 0, 3,
            MagicKeywords.Defender, "Defender", 0, MagicColors.Black, "{B}", "When Barrier of Bones enters the battlefield, surveil 1."),
        new("Shore Lurker", "Lorwyn Eclipsed", "34", "Merfolk Scout", 3, 3,
            MagicKeywords.Flying, "Flying", 3, MagicColors.White, "{3}{W}", "When this creature enters, surveil 1."),
    ];
    private static readonly IReadOnlyDictionary<string, Program> Names = Programs.ToDictionary(p => p.Name, StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, Program> Sources = Programs.ToDictionary(p => p.Id, StringComparer.Ordinal);

    internal static bool Knows(string name) => Names.ContainsKey(name);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Names.TryGetValue(card.Name, out var program) || card.Loyalty is not null
            || card.Power != program.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(CultureInfo.InvariantCulture)
            || !program.Matches(card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        var ability = new TriggeredAbility(card.Id + TriggerSuffix, "Surveil 1", TriggerType.OnEnterBattlefield,
            [], [], [new SurveilOneEffect(SurveilOneOrigin.EntryTrigger)], program.Clause);
        return new([ability], [], [program.Keyword]);
    }

    private static Program? Match(CardDefinition definition) => Names.TryGetValue(definition.Name, out var program)
        && definition.OracleText == definition.RulesText && definition.Keywords is [var keyword] && keyword == program.Keyword
        && definition.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == program.Power && toughness == program.Toughness
        && program.Matches(definition.Id, definition.SetCode, definition.CollectorNumber, definition.PrintedManaCost, definition.Types, definition.OracleText)
        ? program : null;

    internal static string? Source(ICardAbility ability) => ability is TriggeredAbility
        { Name: "Surveil 1", Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0,
          Conditions.Count: 0, Targets.Count: 0, Effects: [SurveilOneEffect { Origin: SurveilOneOrigin.EntryTrigger }] }
        && ability.Id.EndsWith(TriggerSuffix, StringComparison.Ordinal)
        && Sources.TryGetValue(ability.Id[..^TriggerSuffix.Length], out var program) && ability.Text == program.Clause ? program.Id : null;

    internal static bool Supports(CardDefinition definition, ICardAbility ability) => Source(ability) == definition.Id && Match(definition) is not null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && pool.GetManaCost(definition) is { Value: var generic, Colors: [var color] } && generic == program.Generic && color == program.Color
        && pool.CostsEntryOf(definition.Id) is [MagicManaCost { Cost: { Value: var legacyGeneric, Colors: [var legacyColor] } }]
        && legacyGeneric == Math.Max(0, program.Generic - 1) && legacyColor == program.Color
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [TriggeredAbility ability] && Supports(definition, ability);
}
