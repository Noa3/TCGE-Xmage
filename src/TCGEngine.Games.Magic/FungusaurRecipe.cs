// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class FungusaurRecipe
{
    private const string Name = "Fungusaur";
    private const string Text = "Whenever Fungusaur is dealt damage, put a +1/+1 counter on it.";
    private const string TriggerSuffix = ":dealt-damage";
    private static readonly MagicMana.ManaCost Price = new(3, [MagicColors.Green]);
    private static readonly IReadOnlyList<string> CurrentTypes = Array.AsReadOnly(new[] { MagicCardTypes.Creature, "Fungus Dinosaur" });

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "104", ["Limited Edition Beta"] = "104", ["Unlimited Edition"] = "104",
        ["Revised Edition"] = "104", ["Fourth Edition"] = "130", ["Fifth Edition"] = "158", ["Eighth Edition"] = "250",
    };
    private static readonly HashSet<string> PrintingIds = Slots.Keys.Select(IdForEdition).ToHashSet(StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "fungusaur|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Slots.ContainsKey(edition);
    internal static bool IsPrintingId(string id) => PrintingIds.Contains(id);

    private static bool Matches(string id, string name, string? edition, string? slot, string? cost, string text) =>
        name == Name && edition is not null && Slots.TryGetValue(edition, out var expectedSlot)
        && (id, slot, cost, text) == (IdForEdition(edition), expectedSlot, "{3}{G}", Text);

    private static bool Matches(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.ManaCost, card.OracleText)
        && card.Rarity == "R" && card.Types is [MagicCardTypes.Creature, "Fungus Lizard"]
        && card.Power == "2" && card.Toughness == "2" && card.Loyalty is null;

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.PrintedManaCost, card.OracleText)
        && card.Rarity == "R" && card.RulesText == Text && card.Types.SequenceEqual(CurrentTypes) && card.ManaValue == 3
        && card.ManaColors is ["Green"] && card.Keywords.Count == 0
        && card.Stats is { Power: 2, Toughness: 2, Extra.Count: 0 };

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> fallback) =>
        Matches(card) ? CurrentTypes : fallback;

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card)
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnDamageReceived, [], [],
            [new AddCounterToSelfEffect(MagicCounters.PlusOnePlusOne)], Text)], [], [])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", Name, [new MagicManaCost(Price)], [], [], Text) : null;

    internal static string? TriggerSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Id: var id, Text: Text, Trigger: TriggerType.OnDamageReceived, NeedsOnBattlefield: true,
        Step.Length: 0, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
        Effects: [AddCounterToSelfEffect { CounterType: MagicCounters.PlusOnePlusOne, Count: 1 }],
    } && id.EndsWith(TriggerSuffix, StringComparison.Ordinal) && IsPrintingId(id[..^TriggerSuffix.Length])
        ? id[..^TriggerSuffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card) && TriggerSource(ability) == card.Id;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && TriggerSource(trigger) == card.Id
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var castCost }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Text && IsPrice(castCost) && IsPrice(pool.GetManaCost(card));

    private static bool IsPrice(MagicMana.ManaCost cost) => cost.Value == 3 && cost.Colors is [MagicColors.Green];
}
