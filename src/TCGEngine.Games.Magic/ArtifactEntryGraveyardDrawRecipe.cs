// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete artifact programs with independent entry and battlefield-to-graveyard draw triggers.</summary>
internal static class ArtifactEntryGraveyardDrawRecipe
{
    private const string EntrySuffix = ":artifact-entry-draw", GraveyardSuffix = ":artifact-graveyard-draw";
    private const string Wellspring = "Ichor Wellspring", Draught = "Mephitic Draught";

    private sealed record Program(string Name, bool LosesLife, (string Set, string Number)[] Printings)
    {
        internal string Cost => LosesLife ? "{1}{B}" : "{2}";
        internal int Generic => LosesLife ? 1 : 2;
        internal MagicColors[] Colors => LosesLife ? [MagicColors.Black] : [];
        private string Body => LosesLife ? "you draw a card and you lose 1 life." : "draw a card.";
        internal string Id(string set) => XmageCard.Slug(Name) + "|" + XmageCard.Slug(set);
        internal bool MatchesText(string text) => text == $"When {Name} enters the battlefield or is put into a graveyard from the battlefield, {Body}"
            || text == $"When this artifact enters or is put into a graveyard from the battlefield, {Body}";
        internal bool Matches(string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            Printings.Contains((set, number)) && id == Id(set) && Cost == cost
            && types is [MagicCardTypes.Artifact] && MatchesText(text);
        internal TriggeredAbility Trigger(XmageCard card, bool graveyard) => new(card.Id + (graveyard ? GraveyardSuffix : EntrySuffix),
            Name + (graveyard ? " — graveyard draw" : " — entry draw"),
            graveyard ? TriggerType.OnDestroyed : TriggerType.OnEnterBattlefield, [], [],
            LosesLife ? [new DrawCardsEffect(1), new ChangeLifeEffect(-1)] : [new DrawCardsEffect(1)],
            card.OracleText, graveyard ? [new DiesAsItselfCondition()] : []);
    }

    private static readonly Program[] Programs =
    [
        new(Wellspring, false, [("Commander 2014", "241"), ("Mirrodin Besieged", "110"), ("Commander 2016", "258"),
            ("Double Masters", "261"), ("Commander 2021", "245"), ("The Brothers' War Commander", "143")]),
        new(Draught, true, [("The Lost Caverns of Ixalan", "112")]),
    ];
    private static readonly IReadOnlyDictionary<string, Program> Sources = Programs.SelectMany(program =>
        program.Printings.Select(printing => (Id: program.Id(printing.Set), Program: program)))
        .ToDictionary(pair => pair.Id, pair => pair.Program, StringComparer.Ordinal);

    internal static bool Knows(string name) => name is Wellspring or Draught;
    private static Program? Match(CardDefinition card) => Sources.TryGetValue(card.Id, out var program) && card.Name == program.Name
        && card.OracleText == card.RulesText && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.ManaValue == program.Generic
        && program.Matches(card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText) ? program : null;

    internal static OracleInterpreter.Result Read(XmageCard card) => Sources.TryGetValue(card.Id, out var program) && card.Name == program.Name
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && program.Matches(card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        ? new([program.Trigger(card, false), program.Trigger(card, true)], [], []) : new([], [card.OracleText], []);

    internal static string? Source(ICardAbility? ability)
    {
        if (ability is not TriggeredAbility { NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0 } trigger)
            return null;
        var suffix = trigger switch
        {
            { Trigger: TriggerType.OnEnterBattlefield, Conditions.Count: 0 } => EntrySuffix,
            { Trigger: TriggerType.OnDestroyed, Conditions: [DiesAsItselfCondition] } => GraveyardSuffix,
            _ => null,
        };
        if (suffix is null || !ability.Id.EndsWith(suffix, StringComparison.Ordinal)) return null;
        var id = ability.Id[..^suffix.Length];
        if (!Sources.TryGetValue(id, out var program) || !program.MatchesText(ability.Text)) return null;
        return (program.LosesLife
            ? ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }, ChangeLifeEffect { Value: StaticValue { Value: -1 }, Who: null }]
            : ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }]) ? id : null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => Source(ability) == definition.Id
        && ability.Text == definition.OracleText && Match(definition) is not null;
    internal static bool SupportsGraveyard(CardDefinition definition, TriggeredAbility ability) =>
        ability.Trigger == TriggerType.OnDestroyed && Supports(definition, ability);

    // Only these registered artifact draws belong to the actual zone move, not legacy destroy callbacks.
    internal static bool CollectsGraveyardDrawOnMove(string name) => Knows(name) || FoodDrawArtifactRecipe.IsGraveyardCandidate(name);
    internal static bool CollectsGraveyardDrawOnMove(CardDefinition definition, TriggeredAbility ability) =>
        SupportsGraveyard(definition, ability) || FoodDrawArtifactRecipe.SupportsGraveyard(definition, ability);

    internal static bool HasLifeTail(ICardAbility ability) => Source(ability) is not null && ability.Effects.Count == 2;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && pool.GetAbilities(definition) is [TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield } entry, TriggeredAbility graveyard]
        && Supports(definition, entry) && SupportsGraveyard(definition, graveyard)
        && pool.GetManaCost(definition) is { } mana && mana.Value == program.Generic && mana.Colors.SequenceEqual(program.Colors)
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null;
}
