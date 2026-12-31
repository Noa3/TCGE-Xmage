// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole artifacts with a private entry scry and independent paid sacrifice draw.</summary>
internal static class ScrySacrificeArtifactRecipe
{
    private const string Candy = "Candy Trail", Well = "Witching Well";
    private const string EntrySuffix = ":event0", ActivationSuffix = ":sacrifice-draw";
    private const string CandyEntry = "When Candy Trail enters the battlefield, scry 2.";
    private const string CandyActivation = "{2}, {T}, Sacrifice Candy Trail: You gain 3 life and draw a card.";
    private const string WellActivation = "{3}{U}, Sacrifice Witching Well: Draw two cards.";

    private sealed record Printing(string Name, string Set, string Number, string Entry)
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        internal bool GainsLife => Name == Candy;
        internal string CastText => GainsLife ? "{1}" : "{U}";
        internal string Activation => GainsLife ? CandyActivation : WellActivation;
        internal string Text => Entry + "$" + Activation;
        internal bool Matches(string name, string set, string number, string? mana, IReadOnlyList<string> types, string text) =>
            name == Name && set == Set && number == Number && mana == CastText && text == Text
            && (GainsLife ? types is [MagicCardTypes.Artifact, "Food Clue"] : types is [MagicCardTypes.Artifact]);
    }

    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Printing[]
    {
        new(Candy, "Wilds of Eldraine", "243", CandyEntry),
        new(Well, "Throne of Eldraine", "74", "When Witching Well enters the battlefield, scry 2."),
        new(Well, "Commander Masters", "135", "When Witching Well enters the battlefield, scry 2."),
        new(Well, "Foundations Jumpstart", "394", "When Witching Well enters, scry 2."),
    }.ToDictionary(printing => printing.Id, StringComparer.Ordinal);

    internal static bool Knows(string name) => name is Candy or Well;

    private static Printing? Match(CardDefinition card) => Printings.TryGetValue(card.Id, out var printing)
        && card.OracleText == card.RulesText && card.Keywords.Count == 0 && card.ManaValue == (printing.GainsLife ? 1 : 0)
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && printing.Matches(card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText) ? printing : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Printings.TryGetValue(card.Id, out var printing) || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !printing.Matches(card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        var entry = new TriggeredAbility(card.Id + EntrySuffix, "Scry 2", TriggerType.OnEnterBattlefield,
            [], [], [new EntryScryEffect(2)], printing.Entry);
        var activation = printing.GainsLife
            ? new ActivatedAbility(card.Id + ActivationSuffix, "Gain 3 life and draw a card",
                [new MagicManaCost(new(2, [])), new TapCost(), new SacrificeCost(1)], [], [new ChangeLifeEffect(3), new DrawCardsEffect(1)], CandyActivation)
            : new ActivatedAbility(card.Id + ActivationSuffix, "Draw two cards",
                [new MagicManaCost(new(3, [MagicColors.Blue])), new SacrificeCost(1)], [], [new DrawCardsEffect(2)], WellActivation);
        return new([entry, activation], [], []);
    }

    internal static string? EntrySource(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0,
            Conditions.Count: 0, Effects: [EntryScryEffect { Count: 2, ForActivation: false }] }
        && ability.Id.EndsWith(EntrySuffix, StringComparison.Ordinal)
        && Printings.TryGetValue(ability.Id[..^EntrySuffix.Length], out var printing) && ability.Text == printing.Entry ? printing.Id : null;

    internal static bool SupportsEntry(CardDefinition definition, TriggeredAbility ability) => EntrySource(ability) == definition.Id && Match(definition) is not null;

    internal static bool IsCandyActivation(ICardAbility? ability) => ability is ActivatedAbility
        { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0, Targets.Count: 0, Text: CandyActivation,
            Costs: [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } }, TapCost, SacrificeCost { Count: 1 }],
            Effects: [ChangeLifeEffect { Value: StaticValue { Value: 3 }, Who: null }, DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }] }
        && ability.Id.EndsWith(ActivationSuffix, StringComparison.Ordinal)
        && Printings.TryGetValue(ability.Id[..^ActivationSuffix.Length], out var printing) && printing.GainsLife;

    internal static bool SupportsActivation(CardDefinition definition, ActivatedAbility ability) => Match(definition) is { } printing
        && ability.Id == definition.Id + ActivationSuffix
        && (printing.GainsLife ? IsCandyActivation(ability) : ability is
            { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0, Targets.Count: 0, Text: WellActivation,
                Costs: [MagicManaCost { Cost: { Value: 3, Colors: [MagicColors.Blue] } }, SacrificeCost { Count: 1 }],
                Effects: [DrawCardsEffect { Value: StaticValue { Value: 2 }, Who: null }] });

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } printing
        && (printing.GainsLife ? pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
            : pool.GetManaCost(card) is { Value: 0, Colors: [MagicColors.Blue] })
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility entry, ActivatedAbility activation]
        && SupportsEntry(card, entry) && SupportsActivation(card, activation);
}
