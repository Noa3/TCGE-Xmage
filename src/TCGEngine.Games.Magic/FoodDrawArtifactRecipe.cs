// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete Food artifacts with one keyword, one draw trigger, and their own Food activation.</summary>
internal static class FoodDrawArtifactRecipe
{
    private const string Ramen = "Instant Ramen", Block = "Nutrient Block";
    private const string DrawSuffix = ":food-draw", LifeSuffix = ":sacrifice_gain_life";
    private const string Entry = "When this artifact enters, draw a card.";
    private const string Graveyard = "When this artifact is put into a graveyard from the battlefield, draw a card.";
    private const string Life = "{2}, {T}, Sacrifice this artifact: You gain 3 life.";

    private sealed record Printing(string Name, string Set, string Number, string KeywordText, string Keyword, int Price, bool OnEntry)
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        internal string Draw => OnEntry ? Entry : Graveyard;
        internal string Text => OnEntry ? KeywordText + "$" + Entry + "$" + Life : KeywordText + "$" + Life + "$" + Graveyard;
        internal bool Matches(string name, string set, string number, string? mana, IReadOnlyList<string> types, string text) =>
            name == Name && set == Set && number == Number && mana == $"{{{Price}}}" && text == Text
            && types is [MagicCardTypes.Artifact, "Food"];
    }

    private static readonly IReadOnlyDictionary<string, Printing> Sources = new Printing[]
    {
        new(Ramen, "Final Fantasy", "259", "Flash", MagicKeywords.Flash, 2, true),
        new(Block, "Edge of Eternities", "243", "Indestructible", MagicKeywords.Indestructible, 1, false),
    }.ToDictionary(printing => printing.Id, StringComparer.Ordinal);

    internal static bool Knows(string name) => name is Ramen or Block;
    internal static bool IsGraveyardCandidate(string name) => name == Block;

    private static Printing? Match(CardDefinition definition) => Sources.TryGetValue(definition.Id, out var printing)
        && definition.OracleText == definition.RulesText && definition.Keywords is [var keyword] && keyword == printing.Keyword
        && definition.ManaColors.Count == 0 && definition.ManaValue == printing.Price
        && definition.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && printing.Matches(definition.Name, definition.SetCode, definition.CollectorNumber, definition.PrintedManaCost,
            definition.Types, definition.OracleText) ? printing : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Sources.TryGetValue(card.Id, out var printing) || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !printing.Matches(card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        var draw = new TriggeredAbility(card.Id + DrawSuffix, "Draw a card",
            printing.OnEntry ? TriggerType.OnEnterBattlefield : TriggerType.OnDestroyed, [], [], [new DrawCardsEffect(1)],
            printing.Draw, printing.OnEntry ? [] : [new DiesAsItselfCondition()]);
        var gain = new ActivatedAbility(card.Id + LifeSuffix, "Gain 3 life",
            [new MagicManaCost(new(2, [])), new TapCost(), new SacrificeCost(1)], [], [new ChangeLifeEffect(3)], Life);
        return new([draw, gain], [], [printing.Keyword]);
    }

    internal static string? Source(ICardAbility? ability)
    {
        if (ability is not TriggeredAbility { NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0,
                Effects: [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }] }
            || !ability.Id.EndsWith(DrawSuffix, StringComparison.Ordinal)
            || !Sources.TryGetValue(ability.Id[..^DrawSuffix.Length], out var printing) || ability.Text != printing.Draw) return null;
        return (printing.OnEntry
            ? ability is TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield, Conditions.Count: 0 }
            : ability is TriggeredAbility { Trigger: TriggerType.OnDestroyed, Conditions: [DiesAsItselfCondition] }) ? printing.Id : null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => Source(ability) == definition.Id && Match(definition) is not null;
    internal static bool SupportsGraveyard(CardDefinition definition, TriggeredAbility ability) =>
        ability.Trigger == TriggerType.OnDestroyed && Supports(definition, ability);

    internal static bool SupportsActivation(CardDefinition definition, ActivatedAbility ability) => Match(definition) is not null
        && ability is { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0, Targets.Count: 0, Text: Life,
            Costs: [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } }, TapCost, SacrificeCost { Count: 1 }],
            Effects: [ChangeLifeEffect { Value: StaticValue { Value: 3 }, Who: null }] }
        && ability.Id == definition.Id + LifeSuffix;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } printing
        && pool.GetAbilities(definition) is [TriggeredAbility draw, ActivatedAbility life] && Supports(definition, draw) && SupportsActivation(definition, life)
        && pool.GetManaCost(definition) is { Value: var price, Colors.Count: 0 } && price == printing.Price
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null;
}
