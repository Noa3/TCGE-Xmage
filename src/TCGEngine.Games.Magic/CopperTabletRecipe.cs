// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class CopperTabletRecipe
{
    private const string Name = "Copper Tablet";
    private const string TriggerSuffix = ":upkeep";
    private const string Text = "At the beginning of each player's upkeep, Copper Tablet deals 1 damage to that player.";
    private const string ZetaText = "At the beginning of each player's upkeep, this artifact deals 1 damage to that player.";
    private const string Zeta = "The Zeta Set";
    private static readonly MagicMana.ManaCost Price = new(2, []);

    private sealed record Printing(string Edition, string Slot, string Rarity, string RulesText);
    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Dictionary<string, Printing>(StringComparer.Ordinal)
    {
        ["copper-tablet|limited-edition-alpha"] = new("Limited Edition Alpha", "238", "U", Text),
        ["copper-tablet|limited-edition-beta"] = new("Limited Edition Beta", "240", "U", Text),
        ["copper-tablet|unlimited-edition"] = new("Unlimited Edition", "239", "U", Text),
        ["copper-tablet|masters-edition"] = new("Masters Edition", "154", "U", Text),
        // The bundled order is significant: each generated ID must match its exact slot.
        ["copper-tablet|the-zeta-set"] = new(Zeta, "101", "M", ZetaText),
        ["copper-tablet|the-zeta-set#1"] = new(Zeta, "222", "M", ZetaText),
        ["copper-tablet|the-zeta-set#2"] = new(Zeta, "343", "M", ZetaText),
    };

    internal static bool IsCandidate(string name, string? edition) => name == Name
        && Printings.Values.Any(printing => printing.Edition == edition);

    private static bool Matches(string id, string name, string? edition, string? number, string? rarity, string? cost,
        IReadOnlyList<string> types, string text) =>
        name == Name && cost == "{2}" && types is [MagicCardTypes.Artifact]
        && Printings.TryGetValue(id, out var printing)
        && (edition, number, rarity, text) == (printing.Edition, printing.Slot, printing.Rarity, printing.RulesText);

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == card.OracleText && card.ManaValue == 2 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.Power == "" && card.Toughness == "" && card.Loyalty is null
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnTurnStart, [], [],
            [new UpkeepDamage()], card.OracleText, step: nameof(MagicPhase.Upkeep))], [], [])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", Name, [new MagicManaCost(Price)], [], [], card.OracleText)
        : null;

    internal static string? Source(ICardAbility? ability)
    {
        if (ability is not TriggeredAbility
        {
            Id: var key, Trigger: TriggerType.OnTurnStart, Step: nameof(MagicPhase.Upkeep),
            NeedsOnBattlefield: true, Costs.Count: 0, Conditions.Count: 0, Targets.Count: 0, Effects: [UpkeepDamage],
        } || !key.EndsWith(TriggerSuffix, StringComparison.Ordinal)) return null;
        var source = key[..^TriggerSuffix.Length];
        return Printings.TryGetValue(source, out var printing) && ability.Text == printing.RulesText ? source : null;
    }

    internal static bool IsUpkeep(ICardAbility? ability) => Source(ability) is not null;
    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card) && Source(ability) == card.Id;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && Source(trigger) == card.Id
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var castCost }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && IsPrice(castCost) && IsPrice(pool.GetManaCost(card));

    private static bool IsPrice(MagicMana.ManaCost cost) => cost is { Value: 2, Colors.Count: 0 };

    private sealed class UpkeepDamage : EffectComponent
    {
        public override string Id => "copper-tablet-upkeep-damage";
        public override string Describe() => "deal 1 damage to the upkeep player";

        public override void Resolve(EffectContext context)
        {
            if (!EachPlayerUpkeep.HasUpkeepPlayer(context.Resolution.EventController))
                throw new InvalidOperationException("Copper Tablet has no captured upkeep player.");
            var player = context.Resolution.EventController!.Player;
            var dealt = context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, player, 1));
            if (dealt > 0) context.Log($"Deal {dealt} damage to {player}.");
        }
    }
}
