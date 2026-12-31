// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class RoyalAssassinRecipe
{
    internal const string Name = "Royal Assassin";
    private const string Series = "Super Series";
    private const string SeriesId = "royal-assassin|super-series";
    private const string EuropeanSeriesId = SeriesId + "#1";
    private const string ActivationSuffix = ":destroy-tapped-creature";
    private const string PrintedCost = "{1}{B}{B}";
    private const string LegacyText = "{tap}: Destroy target tapped creature.";
    private const string ModernText = "{T}: Destroy target tapped creature.";
    private static readonly MagicMana.ManaCost Price = new(1, Array.AsReadOnly(new[] { MagicColors.Black, MagicColors.Black }));
    private static readonly TargetSpec TappedCreature = new("target tapped creature", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: true }
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "32", ["Limited Edition Beta"] = "32", ["Unlimited Edition"] = "32", ["Revised Edition"] = "33",
        ["Fourth Edition"] = "41", ["Eighth Edition"] = "159", ["Ninth Edition"] = "159", ["Tenth Edition"] = "174",
        ["Magic 2010"] = "110", ["Magic 2011"] = "116", ["Magic 2012"] = "105", ["Assassin's Creed"] = "93",
    };
    private static readonly IReadOnlyDictionary<string, string> ActivationTexts = Slots.Keys
        .Select(edition => (Id: IdForEdition(edition), Text: TextForEdition(edition)))
        .Append((Id: SeriesId, Text: LegacyText)).Append((Id: EuropeanSeriesId, Text: LegacyText))
        .ToDictionary(printing => printing.Id + ActivationSuffix, printing => printing.Text, StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "royal-assassin|" + XmageCard.Slug(edition);
    private static string TextForEdition(string edition) => edition == "Assassin's Creed" ? ModernText : LegacyText;
    internal static bool IsCandidate(string name, string? edition) => name == Name
        && (edition == Series || edition is not null && Slots.ContainsKey(edition));

    private static bool MatchesPrinting(string id, string edition, string? collector, string rarity) => edition == Series
        ? (id, collector, rarity) is (SeriesId, "11", "Special") or (EuropeanSeriesId, "20", "Special")
        : Slots.TryGetValue(edition, out var slot) && (id, collector, rarity) == (IdForEdition(edition), slot, "R");

    private static bool Matches(string id, string name, string? edition, string? collector, string? cost, string rarity,
        IReadOnlyList<string> types, string oracle) => name == Name && edition is not null && MatchesPrinting(id, edition, collector, rarity)
        && cost == PrintedCost && oracle == TextForEdition(edition)
        && types is [MagicCardTypes.Creature, "Human Assassin"];

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.PrintedManaCost, card.Rarity, card.Types, card.OracleText)
        && card.RulesText == card.OracleText && card.ManaValue == 1 && card.ManaColors is ["Black", "Black"]
        && card.Stats is { Power: 1, Toughness: 1, Extra.Count: 0 } && card.Keywords.Count == 0;

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.ManaCost, card.Rarity, card.Types, card.OracleText)
        && card.Power == "1" && card.Toughness == "1" && card.Loyalty is null
        ? new([new ActivatedAbility(card.Id + ActivationSuffix, "Destroy target tapped creature", [new TapCost()],
            [TappedCreature], [new DestroyEffect()], card.OracleText)], [], [])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(Price)], [], [], card.OracleText)
        : null;

    internal static bool IsActivation(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: var id, Text: var text, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
        Costs: [TapCost], Targets: [var target], Effects: [DestroyEffect { NoRegeneration: false }],
    } && ReferenceEquals(target, TappedCreature) && ActivationTexts.TryGetValue(id, out var expected) && text == expected;

    internal static bool SupportsActivation(CardDefinition card, ICardAbility ability) =>
        ability.Id == card.Id + ActivationSuffix && IsActivation(ability);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card) is [ActivatedAbility activation] && SupportsActivation(card, activation)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && IsPrice(pool.GetManaCost(card))
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0,
            Costs: [MagicManaCost { Cost: var cost }],
        } spell && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && IsPrice(cost);

    private static bool IsPrice(MagicMana.ManaCost cost) => cost.Value == Price.Value && cost.Colors.SequenceEqual(Price.Colors);
}
