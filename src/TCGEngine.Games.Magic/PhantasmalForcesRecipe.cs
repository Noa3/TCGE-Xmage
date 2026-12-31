// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PhantasmalForcesRecipe
{
    private const string Name = "Phantasmal Forces";
    private const string TriggerSuffix = ":upkeep";
    private const string PrintedCost = "{3}{U}";
    private const string UpkeepText = "At the beginning of your upkeep, sacrifice Phantasmal Forces unless you pay {U}.";
    private const string Text = "Flying$" + UpkeepText;
    private static readonly IReadOnlyList<MagicColors> Blue = Array.AsReadOnly(new[] { MagicColors.Blue });
    private static readonly MagicMana.ManaCost CastPrice = new(3, Blue);
    internal static readonly MagicMana.ManaCost UpkeepPrice = new(0, Blue);

    private static readonly IReadOnlyDictionary<string, (string Slot, string Rarity)> Printings =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["Limited Edition Alpha"] = ("68", "U"), ["Limited Edition Beta"] = ("68", "U"), ["Unlimited Edition"] = ("68", "U"),
            ["Revised Edition"] = ("69", "U"), ["Fourth Edition"] = ("88", "U"), ["Fifth Edition"] = ("106", "U"),
            ["Masters Edition IV"] = ("55", "C"),
        };
    private static readonly HashSet<string> PrintingIds = Printings.Keys.Select(IdForEdition).ToHashSet(StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "phantasmal-forces|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Printings.ContainsKey(edition);

    private static bool Matches(string id, string name, string? edition, string? number, string rarity, string? cost,
        IReadOnlyList<string> types, string text) =>
        name == Name && edition is not null && Printings.TryGetValue(edition, out var printing)
        && (number, rarity) == printing && (id, cost, text) == (IdForEdition(edition), PrintedCost, Text)
        && types is [MagicCardTypes.Creature, "Illusion"];

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == Text && card.ManaValue == 3 && card.ManaColors is ["Blue"]
        && card.Keywords is [MagicKeywords.Flying] && card.Stats is { Power: 4, Toughness: 1, Extra.Count: 0 };

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.Power == "4" && card.Toughness == "1" && card.Loyalty is null
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnTurnStart, [], [],
            [new UnlessPaymentEffect(new UnlessPaymentCondition(PaymentPayer.ThatPlayer, new StaticValue(0)),
                new SacrificeOriginal(), null, UpkeepPrice)], UpkeepText, step: nameof(MagicPhase.Upkeep))],
            [], [MagicKeywords.Flying])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", Name, [new MagicManaCost(CastPrice)], [], [], Text)
        : null;

    internal static bool IsUpkeep(ICardAbility? ability) => UpkeepSource(ability) is not null;

    internal static string? UpkeepSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Id: var id, Text: UpkeepText, Trigger: TriggerType.OnTurnStart, Step: nameof(MagicPhase.Upkeep),
        NeedsOnBattlefield: true, Costs.Count: 0, Conditions.Count: 0, Targets.Count: 0,
        Effects: [UnlessPaymentEffect { Condition: { Payer: PaymentPayer.ThatPlayer, Amount: StaticValue { Value: 0 } },
            FixedCost: { Value: 0, Colors: [MagicColors.Blue] }, Inner: SacrificeOriginal, WhenPaid: null }],
    } && id.EndsWith(TriggerSuffix, StringComparison.Ordinal) && PrintingIds.Contains(id[..^TriggerSuffix.Length])
        ? id[..^TriggerSuffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card) && UpkeepSource(ability) == card.Id;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && UpkeepSource(trigger) == card.Id
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var castCost }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Text && IsCastPrice(castCost) && IsCastPrice(pool.GetManaCost(card));

    private static bool IsCastPrice(MagicMana.ManaCost cost) => cost.Value == CastPrice.Value && cost.Colors.SequenceEqual(Blue);

    internal sealed class SacrificeOriginal : EffectComponent
    {
        public override string Id => "phantasmal-forces-sacrifice-original";
        public override string Describe() => "sacrifice Phantasmal Forces";
        public override void Resolve(EffectContext context) =>
            throw new InvalidOperationException("Phantasmal Forces requires a bound battlefield source.");
    }
}
