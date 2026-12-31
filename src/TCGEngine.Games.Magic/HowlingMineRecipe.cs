// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class HowlingMineRecipe
{
    internal const string Name = "Howling Mine";
    private const string TriggerSuffix = ":draw-step";
    private const string Text = "At the beginning of each player's draw step, if Howling Mine is untapped, that player draws an additional card.";
    private static readonly MagicMana.ManaCost Price = new(2, []);

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "247", ["Limited Edition Beta"] = "249", ["Unlimited Edition"] = "248",
        ["Revised Edition"] = "251", ["Fourth Edition"] = "343", ["Fifth Edition"] = "377", ["Classic Sixth Edition"] = "289",
        ["Seventh Edition"] = "300", ["Eighth Edition"] = "303", ["Ninth Edition"] = "298", ["Tenth Edition"] = "325",
        ["Magic 2010"] = "212", ["Commander 2011"] = "251", ["Commander 2016"] = "257",
    };
    private static readonly HashSet<string> PrintingIds = Slots.Keys.Select(IdForEdition).ToHashSet(StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "howling-mine|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Slots.ContainsKey(edition);
    internal static bool IsPrintingId(string id) => PrintingIds.Contains(id);

    private static bool Matches(string id, string name, string? edition, string? number, string? cost,
        IReadOnlyList<string> types, string text) =>
        name == Name && edition is not null && Slots.TryGetValue(edition, out var slot)
        && (id, number, cost, text) == (IdForEdition(edition), slot, "{2}", Text)
        && types is [MagicCardTypes.Artifact];

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        && card.Rarity == "R" && card.RulesText == Text && card.ManaValue == 2 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        && card.Rarity == "R" && card.Power == "" && card.Toughness == "" && card.Loyalty is null
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnDrawStep, [], [],
            [new DrawCardsEffect(1, DrawCardsEffect.EventPlayer)], Text, step: nameof(MagicPhase.Draw))], [], [])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", Name, [new MagicManaCost(Price)], [], [], Text)
        : null;

    internal static bool IsTrigger(ICardAbility? ability) => Source(ability) is not null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card) && Source(ability) == card.Id;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && Source(trigger) == card.Id
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var castCost }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Text && IsPrice(castCost) && IsPrice(pool.GetManaCost(card));

    private static bool IsPrice(MagicMana.ManaCost cost) => cost is { Value: 2, Colors.Count: 0 };

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
    {
        Id: var id, Text: Text, Trigger: TriggerType.OnDrawStep, Step: nameof(MagicPhase.Draw),
        NeedsOnBattlefield: true, Costs.Count: 0, Conditions.Count: 0, Targets.Count: 0, Effects: [DrawCardsEffect { Count: 1, Who: DrawCardsEffect.EventPlayer }],
    } && id.EndsWith(TriggerSuffix, StringComparison.Ordinal) && IsPrintingId(id[..^TriggerSuffix.Length])
        ? id[..^TriggerSuffix.Length] : null;
}
