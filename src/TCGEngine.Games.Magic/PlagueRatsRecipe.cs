// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PlagueRatsRecipe
{
    private const string Name = "Plague Rats", PrintedCost = "{2}{B}";
    private const string Rule = "Plague Rats's power and toughness are each equal to the number of creatures named Plague Rats on the battlefield.";
    private static readonly MagicMana.ManaCost Price = new(2, [MagicColors.Black]);

    // Legacy catalogue slots differ from the physical collector numbers.
    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "30", ["Limited Edition Beta"] = "30", ["Unlimited Edition"] = "30",
        ["Revised Edition"] = "31", ["Fourth Edition"] = "38", ["Fifth Edition"] = "50",
    };

    internal static bool IsCandidate(string name, string? set) => name == Name && set is not null && Slots.ContainsKey(set);

    private static bool Matches(string id, string name, string? set, string? slot, string? rarity,
        string? cost, IReadOnlyList<string> types, string text) => name == Name && set is not null
        && Slots.TryGetValue(set, out var expectedSlot)
        && (id, slot, rarity, cost, text) == ("plague-rats|" + XmageCard.Slug(set), expectedSlot, "C", PrintedCost, Rule)
        && types is [MagicCardTypes.Creature, "Rat"];

    private static bool Star(CardDefinition card, string key) => card.Extra.TryGetValue(key, out var value)
        && value.ValueKind == JsonValueKind.String && value.GetString() == "*";

    internal static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == Rule
        && card.ManaValue == 2 && card.ManaColors is ["Black"] && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && Star(card, "printedPower") && Star(card, "printedToughness");

    internal static bool Matches(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText) && card.Rules is [Rule]
        && card.Power == "*" && card.Toughness == "*" && card.Loyalty is null
        && card.ManaValue == 2 && card.ManaColors is ["B"];

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card)
        ? new([], [], []) : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(Price)], [], [], Rule) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.Costs is [MagicManaCost printed] && IsPrice(printed.Cost)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost registered] && IsPrice(registered.Cost)
        && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var cost }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Rule && IsPrice(cost) && IsPrice(pool.GetManaCost(card));

    private static bool IsPrice(MagicMana.ManaCost cost) => cost.Value == 2 && cost.Colors.SequenceEqual(Price.Colors);

    internal static bool Counts(CardDefinition? definition, bool faceDown) => !faceDown
        && definition is { Name: Name } && definition.HasType(MagicCardTypes.Creature);

    internal static int Count(MatchState state) => state.Battlefields.Count(card =>
        Counts(state.Cards.GetDefinition(card.Id), card.IsFaceDown));

    internal static (int Power, int Toughness)? CurrentBase(MatchState state, CardInstance card, CardDefinition definition)
    {
        if (card.IsFaceDown || !Matches(definition)) return null;
        // The characteristic-defining ability reads name, not subtype, owner, or printing, in every zone.
        var count = Count(state);
        return (count, count);
    }
}
