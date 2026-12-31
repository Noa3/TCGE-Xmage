// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class FearAuraRecipe
{
    internal const string Name = "Fear";
    private const string PrintedCost = "{B}{B}";
    private const string Text = "Enchant creature (Target a creature as you cast this. This card enters the battlefield attached to that creature.)$"
        + "Enchanted creature has fear. (It can't be blocked except by artifact creatures and/or black creatures.)";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Black, MagicColors.Black]);

    // Keys use the bundled XMage slots, not the modern collector numbers of early sets.
    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "17", ["Limited Edition Beta"] = "17", ["Unlimited Edition"] = "17",
        ["Revised Edition"] = "19", ["Fourth Edition"] = "21", ["Fifth Edition"] = "24", ["Ice Age"] = "12",
        ["Classic Sixth Edition"] = "129", ["Seventh Edition"] = "135", ["Eighth Edition"] = "134",
        ["Ninth Edition"] = "129", ["Tenth Edition"] = "142",
    };
    private static readonly HashSet<string> Printings = Slots.Keys.Select(PrintingOf).ToHashSet(StringComparer.Ordinal);
    private static string PrintingOf(string edition) => "fear|" + XmageCard.Slug(edition);
    internal static bool IsPrinting(string? id) => id is not null && Printings.Contains(id);
    internal static bool IsCandidate(CardDefinition definition) => IsCandidate(definition.Name, definition.SetCode);
    private static bool IsCandidate(string name, string edition) => name == Name && Slots.ContainsKey(edition);
    private static bool Matches(string name, string edition, string id, string number, string? cost, string text, IReadOnlyList<string> types) =>
        IsCandidate(name, edition) && id == PrintingOf(edition) && number == Slots[edition]
        && cost == PrintedCost && text == Text && types is [MagicCardTypes.Enchantment, "Aura"];

    internal static OracleInterpreter.Result? ReadOracle(XmageCard card) => !IsCandidate(card.Name, card.SetName) ? null
        : Matches(card.Name, card.SetName, card.Id, card.CollectorNumber, card.ManaCost, card.OracleText, card.Types)
            && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
            ? new([], [], []) : new([], [card.OracleText], []);

    internal static bool Matches(CardDefinition card) =>
        Matches(card.Name, card.SetCode, card.Id, card.CollectorNumber, card.PrintedManaCost, card.OracleText, card.Types)
        && card.RulesText == Text && card.ManaValue == 0 && card.ManaColors is ["Black", "Black"]
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.Keywords.Count == 0 && card.Abilities.Count == 0;

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", "Cast Fear", [new MagicManaCost(Price)], [MagicTargets.Creature], [new AttachAuraEffect()], Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.Costs is [MagicManaCost cost] && IsPrice(cost.Cost) && IsPrice(pool.GetManaCost(card))
        && pool.TargetsEntryOf(card.Id) is [var registered] && ReferenceEquals(registered, MagicTargets.Creature)
        && pool.GetTargetSpecs(card) is [var castTarget] && ReferenceEquals(castTarget, MagicTargets.Creature)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { Effects: [AttachAuraEffect], Costs: [MagicManaCost castingCost],
            Targets: [var target], IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0 } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Text && IsPrice(castingCost.Cost) && ReferenceEquals(target, MagicTargets.Creature)
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0;

    private static bool IsPrice(MagicMana.ManaCost cost) => cost is { Value: 0, Colors: [MagicColors.Black, MagicColors.Black] };
}
