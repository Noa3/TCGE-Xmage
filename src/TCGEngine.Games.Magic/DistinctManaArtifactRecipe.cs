// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete artifacts with a distinct-color mana pair and a printed entry clause.</summary>
internal static class DistinctManaArtifactRecipe
{
    private const string Globe = "Guild Globe", Vessel = "Firemind Vessel";
    private const string EntrySuffix = ":trigger0", ManaSuffix = ":ability";
    private const string DrawText = "When Guild Globe enters the battlefield, draw a card.";
    private const string TappedText = "Firemind Vessel enters the battlefield tapped.";
    private const string ManaText = "Add two mana of different colors.";

    private sealed record Printing(string Name, string Set, string Number)
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        internal bool Draw => Name == Globe;
        internal int Price => Draw ? 2 : 4;
        internal string Activation => (Draw ? "{2}, {T}, Sacrifice Guild Globe: " : "{T}: ") + ManaText;
        internal string Text => (Draw ? DrawText : TappedText) + "$" + Activation;
        internal bool Matches(string name, string set, string number, string? price, IReadOnlyList<string> types, string text) =>
            name == Name && set == Set && number == Number && price == $"{{{Price}}}" && types is [MagicCardTypes.Artifact] && text == Text;
    }

    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Printing[]
    {
        new(Globe, "War of the Spark", "239"),
        new(Vessel, "War of the Spark", "237"),
        new(Vessel, "Commander Masters", "383"),
    }.ToDictionary(printing => printing.Id, StringComparer.Ordinal);

    internal static bool Knows(string name) => name is Globe or Vessel;

    private static Printing? Match(CardDefinition card) => Printings.TryGetValue(card.Id, out var printing)
        && card.OracleText == card.RulesText && card.ManaValue == printing.Price && card.Keywords.Count == 0 && card.ManaColors.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && printing.Matches(card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        && LandEntryRules.EntersTapped(card) == !printing.Draw ? printing : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Printings.TryGetValue(card.Id, out var printing) || card.Power.Length != 0 || card.Toughness.Length != 0
            || card.Loyalty is not null || !printing.Matches(card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        ICost[] costs = printing.Draw ? [new MagicManaCost(new(2, [])), new TapCost(), new SacrificeCost(1)] : [new TapCost()];
        var effect = new AddDistinctManaPairEffect();
        var activation = new ActivatedAbility(card.Id + ManaSuffix, effect.Describe(), costs, [], [effect], printing.Activation, isManaAbility: true);
        if (!printing.Draw) return new([activation], [], []);
        var draw = new TriggeredAbility(card.Id + EntrySuffix, "Triggered ability", TriggerType.OnEnterBattlefield,
            [], [], [new DrawCardsEffect(1)], DrawText);
        return new([draw, activation], [], []);
    }

    internal static string? EntrySource(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0,
            Conditions.Count: 0, Effects: [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }], Text: DrawText }
        && ability.Id.EndsWith(EntrySuffix, StringComparison.Ordinal)
        && Printings.TryGetValue(ability.Id[..^EntrySuffix.Length], out var printing) && printing.Draw ? printing.Id : null;

    internal static bool SupportsEntry(CardDefinition card, TriggeredAbility ability) => EntrySource(ability) == card.Id && Match(card) is { Draw: true };

    private static bool SupportsMana(Printing printing, ActivatedAbility ability) => ability is
        { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects: [AddDistinctManaPairEffect] }
        && ability.Id == printing.Id + ManaSuffix && ability.Text == printing.Activation
        && (printing.Draw
            ? ability.Costs is [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } }, TapCost, SacrificeCost { Count: 1 }]
            : ability.Costs is [TapCost]);

    internal static bool SupportsActivation(CardDefinition card, ActivatedAbility ability) => Match(card) is { } printing && SupportsMana(printing, ability);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } printing
        && pool.GetManaCost(card) is { Value: var price, Colors.Count: 0 } && price == printing.Price
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && (printing.Draw
            ? pool.GetAbilities(card) is [TriggeredAbility entry, ActivatedAbility globe] && SupportsEntry(card, entry) && SupportsMana(printing, globe)
            : pool.GetAbilities(card) is [ActivatedAbility vessel] && SupportsMana(printing, vessel));
}
