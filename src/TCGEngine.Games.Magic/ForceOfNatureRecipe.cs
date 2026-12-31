// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ForceOfNatureRecipe
{
    private const string Name = "Force of Nature";
    private const string TriggerSuffix = ":upkeep";
    private const string PrintedCost = "{2}{G}{G}{G}{G}";
    private const string UpkeepText = "At the beginning of your upkeep, Force of Nature deals 8 damage to you unless you pay {G}{G}{G}{G}.";
    private const string Text = "Trample (If this creature would assign enough damage to its blockers to destroy them, "
        + "you may have it assign the rest of its damage to defending player or planeswalker.)$" + UpkeepText;
    private static readonly IReadOnlyList<MagicColors> Greens = Array.AsReadOnly(
        new[] { MagicColors.Green, MagicColors.Green, MagicColors.Green, MagicColors.Green });
    private static readonly MagicMana.ManaCost Price = new(2, Greens);
    internal static readonly MagicMana.ManaCost UpkeepPrice = new(0, Greens);

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "103", ["Limited Edition Beta"] = "103", ["Unlimited Edition"] = "103",
        ["Revised Edition"] = "103", ["Fourth Edition"] = "129", ["Fifth Edition"] = "156",
        ["Beatdown Box Set"] = "56", ["Ninth Edition"] = "242", ["Masters Edition IV"] = "154",
    };
    private static readonly HashSet<string> PrintingIds = Slots.Keys.Select(IdForEdition).ToHashSet(StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "force-of-nature|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Slots.ContainsKey(edition);
    internal static bool IsPrintingId(string id) => PrintingIds.Contains(id);

    private static bool Matches(string id, string name, string? edition, string? number, string? cost,
        IReadOnlyList<string> types, string text) =>
        name == Name && edition is not null && Slots.TryGetValue(edition, out var slot)
        && (id, number, cost, text) == (IdForEdition(edition), slot, PrintedCost, Text)
        && types is [MagicCardTypes.Creature, "Elemental"];

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        && card.Rarity == "R" && card.RulesText == Text && card.ManaValue == 2 && card.ManaColors is ["Green", "Green", "Green", "Green"]
        && card.Keywords is [MagicKeywords.Trample] && card.Stats is { Power: 8, Toughness: 8, Extra.Count: 0 };

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        && card.Rarity == "R" && card.Power == "8" && card.Toughness == "8" && card.Loyalty is null
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnTurnStart, [], [],
            [new UnlessPaymentEffect(new UnlessPaymentCondition(PaymentPayer.ThatPlayer, new StaticValue(0)),
                new DamagePlayerEffect(8), null, UpkeepPrice)], UpkeepText, step: nameof(MagicPhase.Upkeep))],
            [], [MagicKeywords.Trample])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", Name, [new MagicManaCost(Price)], [], [], Text)
        : null;

    internal static bool IsUpkeep(ICardAbility? ability) => UpkeepSource(ability) is not null;

    internal static string? UpkeepSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Id: var id, Text: UpkeepText, Trigger: TriggerType.OnTurnStart, Step: nameof(MagicPhase.Upkeep),
        NeedsOnBattlefield: true, Costs.Count: 0, Conditions.Count: 0, Targets.Count: 0,
        Effects: [UnlessPaymentEffect { Condition: { Payer: PaymentPayer.ThatPlayer, Amount: StaticValue { Value: 0 } },
            FixedCost: { Value: 0, Colors: [MagicColors.Green, MagicColors.Green, MagicColors.Green, MagicColors.Green] },
            Inner: DamagePlayerEffect { Amount: 8, Who: null }, WhenPaid: null }],
    } && id.EndsWith(TriggerSuffix, StringComparison.Ordinal) && IsPrintingId(id[..^TriggerSuffix.Length])
        ? id[..^TriggerSuffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card) && UpkeepSource(ability) == card.Id;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && UpkeepSource(trigger) == card.Id
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var castCost }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Text && IsPrice(castCost) && IsPrice(pool.GetManaCost(card));

    private static bool IsPrice(MagicMana.ManaCost cost) => cost.Value == Price.Value && cost.Colors.SequenceEqual(Greens);
}
