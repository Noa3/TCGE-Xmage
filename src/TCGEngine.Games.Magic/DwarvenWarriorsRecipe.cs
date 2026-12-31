// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class DwarvenWarriorsRecipe
{
    internal const string Name = "Dwarven Warriors";
    private const string ActivationSuffix = ":grant-evasion";
    private const string PrintedCost = "{2}{R}";
    private const string Text = "{tap}: Target creature with power 2 or less is unblockable this turn.";
    private const string BetaText = "{tap}: Target creature with power 2 or less can't be blocked this turn.";
    private const string HobbitText = "{T}: Target creature with power 2 or less can't be blocked this turn.";
    private static readonly MagicMana.ManaCost Price = new(2, [MagicColors.Red]);
    private static readonly TargetSpec SmallCreature = new("target creature with power 2 or less", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && MagicRules.PowerOf(state, card) <= 2);

    private static readonly IReadOnlyDictionary<string, (string Slot, string Rarity, string Oracle)> Printings =
        new Dictionary<string, (string, string, string)>(StringComparer.Ordinal)
        {
            ["Limited Edition Alpha"] = ("144", "C", Text), ["Limited Edition Beta"] = ("145", "C", BetaText),
            ["Unlimited Edition"] = ("144", "C", Text), ["Revised Edition"] = ("143", "C", Text),
            ["Fourth Edition"] = ("205", "C", Text), ["Fifth Edition"] = ("222", "C", Text),
            ["The Hobbit Eternal"] = ("93", "M", HobbitText),
        };
    private static readonly IReadOnlyDictionary<string, string> ActivationTexts = Printings.ToDictionary(
        printing => IdForEdition(printing.Key) + ActivationSuffix, printing => printing.Value.Oracle, StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "dwarven-warriors|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Printings.ContainsKey(edition);

    private static bool Matches(string id, string name, string? edition, string? slot, string? rarity, string? cost,
        int generic, IReadOnlyList<string> types, string oracle) => name == Name && edition is not null
        && Printings.TryGetValue(edition, out var printing) && (slot, rarity, oracle) == printing
        && (id, cost, generic) == (IdForEdition(edition), PrintedCost, 2)
        && types is [MagicCardTypes.Creature, "Dwarf Warrior"];

    internal static bool Matches(XmageCard card) => Matches(card.Id, card.Name, card.SetName, card.CollectorNumber,
        card.Rarity, card.ManaCost, card.ManaValue, card.Types, card.OracleText)
        && card.Rules is [var rule] && rule == card.OracleText && card.ManaColors is ["R"]
        && (card.Power, card.Toughness) == ("1", "1") && card.Loyalty is null;

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber,
        card.Rarity, card.PrintedManaCost, card.ManaValue, card.Types, card.OracleText)
        && card.RulesText == card.OracleText && card.ManaColors is ["Red"] && card.Keywords.Count == 0
        && card.Stats is { Power: 1, Toughness: 1, Extra.Count: 0 }
        && PrintedOne(card, "printedPower") && PrintedOne(card, "printedToughness")
        && card.Costs is [MagicManaCost price] && IsPrice(price.Cost);

    private static bool PrintedOne(CardDefinition card, string field) => card.Extra.TryGetValue(field, out var value)
        && value.ValueKind == JsonValueKind.String && value.GetString() == "1";

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card)
        ? new([new ActivatedAbility(card.Id + ActivationSuffix, "Make a creature unblockable this turn", [new TapCost()],
            [SmallCreature], [new CannotBeBlockedThisTurnEffect()], card.OracleText)], [], []) : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(Price)], [], [], card.OracleText) : null;

    private static string? ActivationSource(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: var id, Text: var text, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
        Costs: [TapCost], Targets: [var target], Effects: [CannotBeBlockedThisTurnEffect],
    } && ReferenceEquals(target, SmallCreature) && ActivationTexts.TryGetValue(id, out var expected) && text == expected
        ? id[..^ActivationSuffix.Length] : null;

    internal static bool IsActivation(ICardAbility? ability) => ActivationSource(ability) is not null;
    internal static bool SupportsActivation(CardDefinition card, ICardAbility? ability) => ActivationSource(ability) == card.Id;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost price] && IsPrice(price.Cost) && IsPrice(pool.GetManaCost(card))
        && (card.Abilities.Count == 0 || card.Abilities is [var attached] && SupportsActivation(card, attached))
        && pool.GetAbilities(card) is [var activation] && SupportsActivation(card, activation)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast],
        } spell && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && IsPrice(cast.Cost);

    private static bool IsPrice(MagicMana.ManaCost cost) => cost.Value == 2 && cost.Colors is [MagicColors.Red];
}
