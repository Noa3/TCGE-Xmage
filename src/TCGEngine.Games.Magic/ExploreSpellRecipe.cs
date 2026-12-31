// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ExploreSpellRecipe
{
    internal const string Name = "Explore";
    private const string Permission = "You may play an additional land this turn.";
    private const string Text = Permission + "$Draw a card.";
    private const string PrintedPrice = "{1}{G}";
    private static readonly MagicMana.ManaCost Price = new(1, [MagicColors.Green]);
    private static readonly TurnLandPlayInstruction Grant = new(1, Permission);
    private static readonly (string Edition, string Number, string Rarity)[] Printings =
    [
        ("Duel Decks: Elspeth vs. Kiora", "45", "C"), ("Worldwake", "99", "C"),
        ("Modern Masters 2017", "125", "C"), ("Archenemy: Nicol Bolas", "63", "C"),
        ("Commander 2018", "143", "C"), ("Commander 2019", "164", "C"),
        ("Jumpstart", "393", "C"), ("Commander Legends", "426", "C"),
        ("Forgotten Realms Commander", "157", "C"), ("Commander Legends: Battle for Baldur's Gate", "823", "C"),
        ("New Capenna Commander", "289", "C"), ("Warhammer 40,000 Commander", "213", "C"),
        ("Dominaria United Commander", "131", "C"), ("Tales of Middle-earth Commander", "528", "U"),
        ("Doctor Who", "231", "C"), ("The Lost Caverns of Ixalan Commander", "241", "C"),
        ("Bloomburrow Commander", "216", "C"), ("Foundations Jumpstart", "146", "C"),
        ("Avatar: The Last Airbender Eternal", "259", "C"),
    ];

    private static bool Matches(string id, string name, string? edition, string? number, string? rarity,
        string? price, IReadOnlyList<string> types, string text) => name == Name && edition is not null
        && number is not null && rarity is not null
        && id == "explore|" + XmageCard.Slug(edition) && Printings.Contains((edition, number, rarity))
        && price == PrintedPrice && types is [MagicCardTypes.Sorcery] && text == Text;

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber,
        card.Rarity, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == Text && card.ManaValue == 1 && card.ManaColors is ["Green"]
        && card.Keywords.Count == 0 && card.Abilities.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([], [], []) : new([], [card.OracleText], []);

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(Price)], [], [Grant, new DrawCardsEffect(1)], Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.SpellEntryOf(card.Id) is { } spell && spell.Id == card.Id + ":spell"
        && IsProgram(spell) && SamePrice(pool.GetManaCost(card));

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility
        { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
          Text: Text, Effects: [TurnLandPlayInstruction { Amount: 1 }, DrawCardsEffect { Count: 1, Who: null }],
          Costs: [MagicManaCost cost] } && SamePrice(cost.Cost);

    private static bool SamePrice(MagicMana.ManaCost cost) => cost.Value == 1 && cost.Colors is [MagicColors.Green];
}
