// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class SoulNetRecipe
{
    internal const string Name = "Soul Net";
    private const string Rules = "Whenever a creature dies, you may pay {1}. If you do, you gain 1 life.";
    private const string TriggerSuffix = ":creature-dies-pay-life";
    private const string IdPrefix = "soul-net|";
    private static readonly MagicMana.ManaCost Price = new(1, []);
    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "270", ["Limited Edition Beta"] = "272", ["Unlimited Edition"] = "271",
        ["Revised Edition"] = "275", ["Fourth Edition"] = "364", ["Fifth Edition"] = "400",
        ["Classic Sixth Edition"] = "313", ["Seventh Edition"] = "317", ["Starter 2000"] = "317",
    };

    internal static bool HasPrintingPrefix(string id) => id.StartsWith(IdPrefix, StringComparison.Ordinal);

    private static bool Matches(string id, string? edition, string? slot, string rarity, string? cost,
        IReadOnlyList<string> types, string text) => edition is not null && Slots.TryGetValue(edition, out var expectedSlot)
        && slot == expectedSlot && id == IdPrefix + XmageCard.Slug(edition)
        && rarity == "U" && cost == "{1}" && types is [MagicCardTypes.Artifact] && text == Rules;

    internal static OracleInterpreter.Result Read(XmageCard card) => card.Name == Name
        && Matches(card.Id, card.SetName, card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnCreatureDied, [], [],
            [new UnlessPaymentEffect(new UnlessPaymentCondition(PaymentPayer.ThatPlayer, new StaticValue(1)),
                new CompositeEffect(), new ChangeLifeEffect(1))], Rules)], [], [])
        : new([], [card.OracleText], []);

    private static bool Matches(CardDefinition card) => card.Name == Name
        && Matches(card.Id, card.SetCode, card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == Rules && card.ManaValue == 1 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", Name, [new MagicManaCost(Price)], [], [], Rules) : null;

    internal static string? TriggerSource(ICardAbility ability) => ability is TriggeredAbility
        {
            Trigger: TriggerType.OnCreatureDied, Text: Rules, Step: "", NeedsOnBattlefield: true,
            Targets.Count: 0, Costs.Count: 0, Conditions.Count: 0,
            Effects: [UnlessPaymentEffect
            {
                Condition: { Payer: PaymentPayer.ThatPlayer, Amount: StaticValue { Value: 1 } }, FixedCost: null,
                Inner: CompositeEffect { Effects.Count: 0 }, WhenPaid: ChangeLifeEffect { Value: StaticValue { Value: 1 }, Who: null },
            }],
        }
        && HasPrintingPrefix(ability.Id) && ability.Id.EndsWith(TriggerSuffix, StringComparison.Ordinal)
        ? ability.Id[..^TriggerSuffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility trigger) => Matches(card) && TriggerSource(trigger) == card.Id;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && Supports(card, trigger)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0,
            Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Rules;
}
