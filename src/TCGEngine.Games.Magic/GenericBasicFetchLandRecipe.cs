// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Untapped colorless lands with a generic mana cost to fetch one basic land.</summary>
internal static class GenericBasicFetchLandRecipe
{
    internal const string SearchSuffix = ":fetch";
    private const string ManaSuffix = ":tap_mana";
    private const string Subject = "basic land";
    private static readonly string[] TapSymbols = ["{T}", "{tap}"];

    private static int Price(string name) => name switch
    {
        "Shire Terrace" => 1,
        "Terminal Moraine" or "Warped Landscape" => 2,
        _ => 0,
    };

    internal static bool Knows(string name) => Price(name) > 0;

    private static string[]? ReadFields(string name, string text, int price)
    {
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 2 || !TapSymbols.Any(tap => fields[0] == $"{tap}: Add {{C}}.")) return null;
        var card = name == "Terminal Moraine" ? "that card" : "it";
        foreach (var tap in TapSymbols)
            foreach (var source in new[] { name, "this land" })
            {
                var start = $"{{{price}}}, {tap}, Sacrifice {source}: Search your library for a basic land card";
                if (fields[1] == start + $" and put {card} onto the battlefield tapped. Then shuffle your library."
                    || fields[1] == start + $", put {card} onto the battlefield tapped, then shuffle your library."
                    || fields[1] == start + $", put {card} onto the battlefield tapped, then shuffle.") return fields;
            }
        return null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        var price = Price(card.Name);
        if (price == 0 || card.Types is not [MagicCardTypes.Land] || card.ManaCost.Length != 0
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || ReadFields(card.Name, card.OracleText, price) is not { } fields) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ManaSuffix, "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + SearchSuffix, "Fetch a basic land",
                [new ResourceCost("mana", price), new TapCost(), new SacrificeCost(1)], [],
                [new EntryLibrarySearchEffect(Subject, optionalSearch: false, toBattlefield: true, tapOnArrival: true,
                    forActivation: true)], fields[1]),
        ], [], []);
    }

    private static bool Matches(CardDefinition card) => card.Types is [MagicCardTypes.Land]
        && card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.RulesText == card.OracleText && MagicCardPool.StaticEffectsOf(card).Count == 0;

    private static bool SupportsSearch(CardDefinition card, ICardAbility ability, string text, int price) =>
        ability.Id == card.Id + SearchSuffix && ability.Text == text
        && ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [ResourceCost { ResourceType: "mana", Amount: var amount }, TapCost, SacrificeCost { Count: 1 }],
            Effects: [EntryLibrarySearchEffect { Subject: Subject, OptionalSearch: false, ForSpell: false, ForActivation: true,
                ToBattlefield: true, TapOnArrival: true, MaximumCards: 1, SplitToHand: false, RevealSelected: true,
                ToLibraryTop: false, ExileTargetController: false }] } && amount == price;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Price(card.Name) is var price && price > 0
        && Matches(card) && ReadFields(card.Name, card.OracleText, price) is { } fields
        && SupportsSearch(card, ability, fields[1], price);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Price(card.Name) is var price && price > 0
        && Matches(card) && ReadFields(card.Name, card.OracleText, price) is { } fields && pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility mana, ActivatedAbility search]
        && mana.Id == card.Id + ManaSuffix && mana.Text == fields[0]
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
            Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] }
        && SupportsSearch(card, search, fields[1], price);
}
