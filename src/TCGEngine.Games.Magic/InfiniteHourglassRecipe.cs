// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class InfiniteHourglassRecipe
{
    internal const string Name = "Infinite Hourglass";
    private const string CounterType = "time";
    private const string UpkeepSuffix = ":hourglass-add-time", RemovalSuffix = ":hourglass-remove-time";
    private static string Upkeep(string subject) => $"At the beginning of your upkeep, put a time counter on {subject}.";
    private static string Bonus(string subject) => $"All creatures get +1/+0 for each time counter on {subject}.";
    private static string Removal(string subject) => $"{{3}}: Remove a time counter from {subject}. Any player may activate this ability but only during any upkeep step.";
    private static string Text(string subject) => $"{Upkeep(subject)}${Bonus(subject)}${Removal(subject)}";

    private static bool Matches(string id, string set, string number, string? mana, IReadOnlyList<string> types, string text) =>
        ((id, set, number) is ("infinite-hourglass|fifth-edition", "Fifth Edition", "378")
            or ("infinite-hourglass|ice-age", "Ice Age", "298"))
        && mana == "{4}" && types is [MagicCardTypes.Artifact] && (text == Text(Name) || text == Text("this artifact"));

    private static bool Matches(CardDefinition card) => card.Name == Name && Matches(card.Id, card.SetCode, card.CollectorNumber,
        card.PrintedManaCost, card.Types, card.OracleText) && card.OracleText == card.RulesText && card.ManaValue == 4
        && card.ManaColors.Count == 0 && card.Keywords.Count == 0 && card.Stats.Power == 0 && card.Stats.Toughness == 0
        && card.Stats.Extra.Count == 0;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || !Matches(card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        var fields = card.OracleText.Split('$');
        return new([
            new TriggeredAbility(card.Id + UpkeepSuffix, "Put a time counter on this artifact", TriggerType.OnTurnStart,
                [], [], [new AddTimeEffect()], fields[0], needsOnBattlefield: true, step: nameof(MagicPhase.Upkeep)),
            new ActivatedAbility(card.Id + RemovalSuffix, "Remove a time counter from this artifact",
                [new MagicManaCost(new(3, []))], [], [new RemoveTimeEffect()], fields[2]),
        ], [], []);
    }

    internal static string? UpkeepSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnTurnStart, NeedsOnBattlefield: true, Step: nameof(MagicPhase.Upkeep),
        Costs.Count: 0, Targets.Count: 0, Effects: [AddTimeEffect], Conditions.Count: 0,
    } && ability.Id.EndsWith(UpkeepSuffix, StringComparison.Ordinal) ? ability.Id[..^UpkeepSuffix.Length] : null;

    internal static string? ActivationSource(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 3, Colors.Count: 0 } }], Effects: [RemoveTimeEffect],
    } && ability.Id.EndsWith(RemovalSuffix, StringComparison.Ordinal) ? ability.Id[..^RemovalSuffix.Length] : null;

    internal static bool SupportsUpkeep(CardDefinition card, TriggeredAbility ability) =>
        Matches(card) && UpkeepSource(ability) == card.Id && ability.Text == card.OracleText.Split('$')[0];

    internal static bool SupportsActivation(CardDefinition card, ICardAbility ability) =>
        Matches(card) && ActivationSource(ability) == card.Id && ability.Text == card.OracleText.Split('$')[2];

    private static bool CastCost(MagicMana.ManaCost cost) => cost.Value == 4 && cost.Colors.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(new(4, []))], [], [new TimePowerBonus()], card.OracleText)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && CastCost(pool.GetManaCost(card))
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card) is [TimePowerBonus]
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects: [TimePowerBonus], Costs: [MagicManaCost cast] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && CastCost(cast.Cost)
        && pool.GetAbilities(card) is [TriggeredAbility trigger, ActivatedAbility activation]
        && SupportsUpkeep(card, trigger) && SupportsActivation(card, activation);

    internal static decimal PowerBonus(MatchState state, CardInstance card)
    {
        if (state is null || card.Zone.Kind != ZoneKind.Battlefield
            || !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)) return 0;
        decimal total = 0;
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown) continue;
            var definition = state.Cards.GetDefinition(source.Id);
            if (definition.Name == Name && MagicCardPool.StaticEffectsOf(definition) is [TimePowerBonus])
                total += source.CounterTotal(CounterType);
        }
        return total;
    }

    // The static component is consumed by live power reads, not by the spell's resolution.
    private sealed class TimePowerBonus : EffectComponent
    {
        public override string Id => "hourglass-time-power";
        public override string Describe() => "all creatures get +1/+0 for each time counter on this artifact";
        public override void Resolve(EffectContext context) { }
    }

    private sealed class AddTimeEffect : EffectComponent
    {
        public override string Id => "hourglass-add-time";
        public override string Describe() => "put a time counter on this artifact";
        public override void Resolve(EffectContext context)
        {
            var source = context.State.Cards.Get(context.Resolution.Source);
            if (source.CounterTotal(CounterType) < int.MaxValue)
                context.Runtime.AddCounter(source.Id, CounterType, 1);
        }
    }

    private sealed class RemoveTimeEffect : EffectComponent
    {
        public override string Id => "hourglass-remove-time";
        public override string Describe() => "remove a time counter from this artifact";
        public override void Resolve(EffectContext context)
        {
            var source = context.State.Cards.Get(context.Resolution.Source);
            var counter = source.CountersOfType(CounterType).FirstOrDefault(item => item.Amount > 0);
            if (counter is null) return;
            counter.Add(-1);
            if (counter.Amount == 0) source.Counters.Remove(counter);
            context.Log("Removed a time counter from " + Name + ".");
        }
    }
}
