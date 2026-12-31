// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class KeldonWarlordRecipe
{
    private const string Name = "Keldon Warlord", PrintedCost = "{2}{R}{R}";
    private const string Rule = "Keldon Warlord's power and toughness are each equal to the number of non-Wall creatures you control.";
    private static readonly MagicMana.ManaCost Price = new(2, [MagicColors.Red, MagicColors.Red]);

    // Legacy catalogue slots differ from the physical collector numbers.
    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "161", ["Limited Edition Beta"] = "162", ["Unlimited Edition"] = "161",
        ["Revised Edition"] = "159", ["Fourth Edition"] = "225", ["Fifth Edition"] = "247", ["Masters Edition"] = "101",
    };

    internal static bool IsCandidate(string name, string? set) => name == Name && set is not null && Slots.ContainsKey(set);

    private static bool Matches(string id, string name, string? set, string? slot, string? rarity,
        string? cost, IReadOnlyList<string> types, string text) => name == Name && set is not null
        && Slots.TryGetValue(set, out var expectedSlot)
        && (id, slot, rarity, cost, text) == ("keldon-warlord|" + XmageCard.Slug(set), expectedSlot, "U", PrintedCost, Rule)
        && types is [MagicCardTypes.Creature, "Human Barbarian"];

    private static bool Star(CardDefinition card, string key) => card.Extra.TryGetValue(key, out var value)
        && value.ValueKind == JsonValueKind.String && value.GetString() == "*";

    internal static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == Rule
        && card.ManaValue == 2 && card.ManaColors is ["Red", "Red"] && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && Star(card, "printedPower") && Star(card, "printedToughness");

    internal static bool Matches(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText) && card.Rules is [Rule]
        && card.Power == "*" && card.Toughness == "*" && card.Loyalty is null
        && card.ManaValue == 2 && card.ManaColors is ["R", "R"];

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card)
        ? new([], [], []) : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(Price)], [], [], Rule) : null;

    internal static bool HasCastProgram(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.Costs is [MagicManaCost printed] && IsPrice(printed.Cost)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost registered] && IsPrice(registered.Cost)
        && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var cost }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Rule && IsPrice(cost) && IsPrice(pool.GetManaCost(card));

    private static bool IsPrice(MagicMana.ManaCost cost) => cost.Value == 2 && cost.Colors.SequenceEqual(Price.Colors);

    internal static int Count(MatchState state, PlayerId controller) => state.Battlefields.Count(card =>
        card.Controller == controller && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
        && !MagicRules.HasCurrentSubtype(state, card.Id, "Wall"));

    internal static (int Power, int Toughness)? CurrentBase(MatchState state, CardInstance card, CardDefinition definition)
    {
        if (!Matches(definition)) return null;
        if (card.IsFaceDown) return card.Zone.Kind is ZoneKind.Stack or ZoneKind.Battlefield ? (2, 2) : null;
        // CR 109.5, 113.6a: use the controller on the battlefield/stack, otherwise the owner.
        var controller = card.Zone.Kind is ZoneKind.Battlefield or ZoneKind.Stack ? card.Controller : card.Owner;
        var count = Count(state, controller);
        return (count, count);
    }
}
