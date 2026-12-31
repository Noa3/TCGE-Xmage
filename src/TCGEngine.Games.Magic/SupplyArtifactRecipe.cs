// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete life/draw entry artifacts with an independent paid sacrifice draw.</summary>
internal static class SupplyArtifactRecipe
{
    private const string Pendulum = "Pendulum of Patterns", Forge = "Futurist Forge";
    private const string EntrySuffix = ":trigger0", ActivationSuffix = ":ability";

    private sealed record Program(string Name, string CastText, MagicMana.ManaCost CastCost, string EntryText,
        int EntryLife, string ActivationText, MagicMana.ManaCost ActivationCost, bool Tap, int Draws, (string Set, string Number)[] Printings)
    {
        internal string Text => EntryText + "$" + ActivationText;
        internal string Id(string set) => XmageCard.Slug(Name) + "|" + XmageCard.Slug(set);
        internal bool Matches(string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            Printings.Contains((set, number)) && id == Id(set) && cost == CastText && types is [MagicCardTypes.Artifact] && text == Text;
        internal IEffect EntryEffect() => EntryLife > 0 ? new ChangeLifeEffect(EntryLife) : new DrawCardsEffect(1);
        internal bool MatchesEntry(ICardAbility ability) => ability.Text == EntryText && (EntryLife > 0
            ? ability.Effects is [ChangeLifeEffect { Value: StaticValue life, Who: null }] && life.Value == EntryLife
            : ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }]);
    }

    private static readonly Program[] Programs =
    [
        new(Pendulum, "{2}", new(2, []), "When Pendulum of Patterns enters the battlefield, you gain 3 life.", 3,
            "{5}, {T}, Sacrifice Pendulum of Patterns: Draw a card.", new(5, []), true, 1,
            [("Aether Revolt", "192"), ("Core Set 2019", "288")]),
        new(Forge, "{1}{U}", new(1, [MagicColors.Blue]), "When this artifact enters, draw a card.", 0,
            "{3}{U}, Sacrifice this artifact: Draw two cards.", new(3, [MagicColors.Blue]), false, 2,
            [("Marvel Super Heroes", "55")]),
    ];
    private static readonly IReadOnlyDictionary<string, Program> Sources = Programs.SelectMany(program =>
        program.Printings.Select(printing => (Id: program.Id(printing.Set), Value: program)))
        .ToDictionary(pair => pair.Id, pair => pair.Value, StringComparer.Ordinal);

    internal static bool Knows(string name) => name is Pendulum or Forge;
    private static Program? Match(CardDefinition definition) => Sources.TryGetValue(definition.Id, out var program)
        && definition.Name == program.Name && definition.OracleText == definition.RulesText && definition.Keywords.Count == 0
        && definition.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && definition.ManaValue == program.CastCost.Value
        && program.Matches(definition.Id, definition.SetCode, definition.CollectorNumber, definition.PrintedManaCost,
            definition.Types, definition.OracleText) ? program : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Sources.TryGetValue(card.Id, out var program) || card.Name != program.Name || card.Loyalty is not null
            || card.Power.Length != 0 || card.Toughness.Length != 0
            || !program.Matches(card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        ICost[] costs = program.Tap ? [new MagicManaCost(program.ActivationCost), new TapCost(), new SacrificeCost(1)]
            : [new MagicManaCost(program.ActivationCost), new SacrificeCost(1)];
        var draw = new DrawCardsEffect(program.Draws);
        return new([
            new TriggeredAbility(card.Id + EntrySuffix, "Triggered ability", TriggerType.OnEnterBattlefield,
                [], [], [program.EntryEffect()], program.EntryText),
            new ActivatedAbility(card.Id + ActivationSuffix, draw.Describe(), costs, [], [draw], program.ActivationText),
        ], [], []);
    }

    internal static string? EntrySource(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0 }
        && ability.Id.EndsWith(EntrySuffix, StringComparison.Ordinal)
        && Sources.TryGetValue(ability.Id[..^EntrySuffix.Length], out var program) && program.MatchesEntry(ability)
        ? ability.Id[..^EntrySuffix.Length] : null;
    internal static string? DrawEntrySource(ICardAbility? ability) => EntrySource(ability) is { } id && Sources[id].Name == Forge ? id : null;
    internal static bool SupportsEntry(CardDefinition definition, TriggeredAbility ability) => EntrySource(ability) == definition.Id
        && Match(definition) is not null;

    private static bool SameMana(MagicMana.ManaCost actual, MagicMana.ManaCost expected) =>
        actual.Value == expected.Value && actual.Colors.SequenceEqual(expected.Colors);
    internal static bool SupportsActivation(CardDefinition definition, ICardAbility ability)
    {
        if (Match(definition) is not { } program || ability.Id != definition.Id + ActivationSuffix || ability.Text != program.ActivationText
            || ability is not ActivatedAbility { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0, Targets.Count: 0 }
            || ability.Effects is not [DrawCardsEffect { Value: StaticValue value, Who: null }] || value.Value != program.Draws) return false;
        return program.Tap
            ? ability.Costs is [MagicManaCost mana, TapCost, SacrificeCost { Count: 1 }] && SameMana(mana.Cost, program.ActivationCost)
            : ability.Costs is [MagicManaCost solo, SacrificeCost { Count: 1 }] && SameMana(solo.Cost, program.ActivationCost);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && pool.GetAbilities(definition) is [TriggeredAbility entry, ActivatedAbility activation]
        && SupportsEntry(definition, entry) && SupportsActivation(definition, activation)
        && SameMana(pool.GetManaCost(definition), program.CastCost)
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null;
}
