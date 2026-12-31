// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class NorthernPaladinRecipe
{
    internal const string Name = "Northern Paladin";
    private const string ActivationSuffix = ":destroy-black-permanent";
    private const string PrintedCost = "{2}{W}{W}";
    private const string Text = "{W}{W}, {tap}: Destroy target black permanent.";
    private static readonly MagicMana.ManaCost CastPrice = new(2, Array.AsReadOnly(new[] { MagicColors.White, MagicColors.White }));
    private static readonly MagicMana.ManaCost ActivationPrice = new(0, CastPrice.Colors);
    private static readonly TargetSpec BlackPermanent = new("target black permanent", (state, id) =>
        state.Cards.TryGet(id)?.Zone.Kind == ZoneKind.Battlefield && MagicRules.HasCurrentColor(state, id, "black"));

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "213", ["Limited Edition Beta"] = "215", ["Unlimited Edition"] = "214",
        ["Revised Edition"] = "213", ["Fourth Edition"] = "287", ["Seventh Edition"] = "28",
    };
    private static readonly HashSet<string> PrintingIds = Slots.Keys.Select(IdForEdition).ToHashSet(StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "northern-paladin|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Slots.ContainsKey(edition);
    internal static bool IsPrintingId(string id) => PrintingIds.Contains(id);

    private static bool Matches(string id, string name, string? edition, string? collector, string? rarity,
        string? cost, int generic, IReadOnlyList<string> types, string oracle) =>
        name == Name && edition is not null && Slots.TryGetValue(edition, out var slot)
        && (id, collector, rarity, cost, generic, oracle) == (IdForEdition(edition), slot, "R", PrintedCost, 2, Text)
        && types is [MagicCardTypes.Creature, "Human Knight"];

    internal static bool Matches(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.ManaValue, card.Types, card.OracleText)
        && card.Rules is [Text] && card.ManaColors is ["W", "W"] && card.Power == "3" && card.Toughness == "3"
        && card.Loyalty is null;

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.ManaValue, card.Types, card.OracleText)
        && card.RulesText == Text && card.ManaColors is ["White", "White"]
        && card.Stats is { Power: 3, Toughness: 3, Extra.Count: 0 } && card.Keywords.Count == 0
        && card.Costs is [MagicManaCost cost] && IsPrice(cost.Cost, 2);

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card)
        ? new([new ActivatedAbility(card.Id + ActivationSuffix, "Destroy target black permanent",
            [new MagicManaCost(ActivationPrice), new TapCost()], [BlackPermanent], [new DestroyEffect()], Text)], [], [])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(CastPrice)], [], [], Text)
        : null;

    private static string? ActivationSource(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: var id, Text: Text, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
        Costs: [MagicManaCost cost, TapCost], Targets: [var target], Effects: [DestroyEffect { NoRegeneration: false }],
    } && id.EndsWith(ActivationSuffix, StringComparison.Ordinal) && IsPrintingId(id[..^ActivationSuffix.Length])
        && IsPrice(cost.Cost, 0) && ReferenceEquals(target, BlackPermanent) ? id[..^ActivationSuffix.Length] : null;

    internal static bool IsActivation(ICardAbility? ability) => ActivationSource(ability) is not null;

    internal static bool SupportsActivation(CardDefinition card, ICardAbility? ability) => ActivationSource(ability) == card.Id;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost price] && IsPrice(price.Cost, 2) && IsPrice(pool.GetManaCost(card), 2)
        && (card.Abilities.Count == 0 || card.Abilities is [var attached] && SupportsActivation(card, attached))
        && pool.GetAbilities(card) is [var activation] && SupportsActivation(card, activation)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            Text: Text, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost cast], Targets.Count: 0, Effects.Count: 0,
        } spell && spell.Id == card.Id + ":spell" && IsPrice(cast.Cost, 2);

    private static bool IsPrice(MagicMana.ManaCost cost, int generic) => cost.Value == generic
        && cost.Colors is [MagicColors.White, MagicColors.White];
}
