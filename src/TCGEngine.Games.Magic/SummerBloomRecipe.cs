// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class SummerBloomRecipe
{
    internal const string Name = "Summer Bloom";
    private const string Text = "You may play up to three additional lands this turn.";
    private const string PrintedPrice = "{1}{G}";
    internal const int ExtraPlays = 3;
    private static readonly MagicMana.ManaCost Price = new(1, [MagicColors.Green]);
    private static readonly TurnLandPlayInstruction Grant = new(ExtraPlays, Text);
    private static readonly (string Edition, string Number, string Rarity)[] Printings =
    [
        ("Classic Sixth Edition", "255", "U"), ("Ninth Edition", "273", "U"),
        ("Portal", "113", "R"), ("Starter 1999", "144", "R"), ("Visions", "122", "U"),
    ];

    private static bool Matches(string id, string name, string? edition, string? number, string? rarity,
        string? price, IReadOnlyList<string> types, string text) => name == Name && edition is not null
        && number is not null && rarity is not null
        && id == "summer-bloom|" + XmageCard.Slug(edition) && Printings.Contains((edition, number, rarity))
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
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(Price)], [], [Grant], Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects: [TurnLandPlayInstruction { Amount: ExtraPlays }], Costs: [MagicManaCost cost] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Text && SamePrice(cost.Cost) && SamePrice(pool.GetManaCost(card));

    private static bool SamePrice(MagicMana.ManaCost cost) => cost.Value == 1 && cost.Colors is [MagicColors.Green];
}
