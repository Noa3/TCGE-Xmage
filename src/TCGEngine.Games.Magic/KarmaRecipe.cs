// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class KarmaRecipe
{
    private const string Name = "Karma";
    private const string TriggerSuffix = ":upkeep";
    private const string PrintedCost = "{2}{W}{W}";
    private const string Text = "At the beginning of each player's upkeep, Karma deals damage to that player equal to the number of Swamps they control.";
    private static readonly MagicMana.ManaCost Price = new(2, Array.AsReadOnly(new[] { MagicColors.White, MagicColors.White }));

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "210", ["Limited Edition Beta"] = "212", ["Unlimited Edition"] = "211",
        ["Revised Edition"] = "210", ["Fourth Edition"] = "282", ["Fifth Edition"] = "318", ["Eighth Edition"] = "28",
    };
    private static readonly IReadOnlyDictionary<string, string> TriggerSources = Slots.Keys.Select(IdForEdition)
        .ToDictionary(id => id + TriggerSuffix, StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "karma|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Slots.ContainsKey(edition);

    private static bool Matches(string id, string name, string? edition, string? number, string? cost, string rarity,
        IReadOnlyList<string> types, string text) =>
        name == Name && edition is not null && Slots.TryGetValue(edition, out var slot)
        && (id, number, cost, rarity, text) == (IdForEdition(edition), slot, PrintedCost, "U", Text)
        && types is [MagicCardTypes.Enchantment];

    internal static bool Matches(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.ManaCost, card.Rarity, card.Types, card.OracleText)
        && card.Power == "" && card.Toughness == "" && card.Loyalty is null;

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.PrintedManaCost, card.Rarity, card.Types, card.OracleText)
        && card.RulesText == Text && card.ManaValue == 2 && card.ManaColors is ["White", "White"]
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card)
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnTurnStart, [], [],
            [new UpkeepDamage()], Text, step: nameof(MagicPhase.Upkeep))], [], [])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", Name, [new MagicManaCost(Price)], [], [], Text)
        : null;

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
    {
        Text: Text, Trigger: TriggerType.OnTurnStart, Step: nameof(MagicPhase.Upkeep),
        NeedsOnBattlefield: true, Costs.Count: 0, Conditions.Count: 0, Targets.Count: 0, Effects: [UpkeepDamage],
    } && TriggerSources.TryGetValue(ability.Id, out var id) ? id : null;

    internal static bool IsUpkeep(ICardAbility? ability) => Source(ability) is not null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card) && Source(ability) == card.Id;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.Costs is [MagicManaCost { Cost: var definitionCost }] && IsPrice(definitionCost)
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && Source(trigger) == card.Id
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: var registeredCost }] && IsPrice(registeredCost)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var castCost }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Text && IsPrice(castCost) && IsPrice(pool.GetManaCost(card));

    private static bool IsPrice(MagicMana.ManaCost cost) => cost is { Value: 2, Colors: [MagicColors.White, MagicColors.White] };

    private sealed class UpkeepDamage : EffectComponent
    {
        public override string Id => "karma-upkeep-damage";
        public override string Describe() => "deal damage to the upkeep player equal to the number of Swamps they control";
        public override void Resolve(EffectContext context)
        {
            if (!EachPlayerUpkeep.HasUpkeepPlayer(context.Resolution.EventController))
                throw new InvalidOperationException("Karma has no captured upkeep player.");
            var player = context.Resolution.EventController!.Player;
            var amount = MagicRules.CountCurrentLands(context.State, player, MagicBasicLands.Swamp);
            if (amount == 0) return;
            var dealt = context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, player, amount));
            if (dealt > 0) context.Log($"Deal {dealt} damage to {player}.");
        }
    }
}
