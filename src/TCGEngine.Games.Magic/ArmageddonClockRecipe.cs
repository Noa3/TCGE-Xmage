// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ArmageddonClockRecipe
{
    internal const string Name = "Armageddon Clock";
    internal const string Doom = "doom";
    private const string Upkeep = ":clock-add-doom", Draw = ":clock-doom-damage", Remove = ":clock-remove-doom";

    private static string Text(string subject) => $"At the beginning of your upkeep, put a doom counter on {subject}."
        + $"$At the beginning of your draw step, {subject} deals damage equal to the number of doom counters on it to each player."
        + $"${{4}}: Remove a doom counter from {subject}. Any player may activate this ability but only during any upkeep step.";

    private static bool Matches(string id, string set, string number, string? mana, IReadOnlyList<string> types, string text) =>
        ((id, set, number) is ("armageddon-clock|antiquities", "Antiquities", "2")
            or ("armageddon-clock|fourth-edition", "Fourth Edition", "313")
            or ("armageddon-clock|masters-edition-iv", "Masters Edition IV", "180")
            or ("armageddon-clock|revised-edition", "Revised Edition", "234"))
        && mana == "{6}" && types is [MagicCardTypes.Artifact] && (text == Text(Name) || text == Text("this artifact"));

    private static bool Matches(CardDefinition card) => card.Name == Name && Matches(card.Id, card.SetCode, card.CollectorNumber,
        card.PrintedManaCost, card.Types, card.OracleText) && card.OracleText == card.RulesText && card.ManaValue == 6
        && card.ManaColors.Count == 0 && card.Keywords.Count == 0 && card.Stats.Power == 0 && card.Stats.Toughness == 0
        && card.Stats.Extra.Count == 0;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || !Matches(card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        var text = card.OracleText.Split('$');
        return new([
            new TriggeredAbility(card.Id + Upkeep, "Put a doom counter on this artifact", TriggerType.OnTurnStart,
                [], [], [new DoomCounterEffect(add: true)], text[0], needsOnBattlefield: true, step: nameof(MagicPhase.Upkeep)),
            new TriggeredAbility(card.Id + Draw, "Deal damage to each player for each doom counter", TriggerType.OnDrawStep,
                [], [], [new ClockDamageInstruction()], text[1], needsOnBattlefield: true, step: nameof(MagicPhase.Draw)),
            new ActivatedAbility(card.Id + Remove, "Remove a doom counter from this artifact",
                [new MagicManaCost(new(4, []))], [], [new DoomCounterEffect(add: false)], text[2]),
        ], [], []);
    }

    private static string? Source(ICardAbility ability, string suffix) =>
        ability.Id.EndsWith(suffix, StringComparison.Ordinal) ? ability.Id[..^suffix.Length] : null;

    internal static string? UpkeepSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnTurnStart, NeedsOnBattlefield: true, Step: nameof(MagicPhase.Upkeep),
        Costs.Count: 0, Targets.Count: 0, Effects: [DoomCounterEffect { Add: true }], Conditions.Count: 0,
    } ? Source(ability, Upkeep) : null;

    internal static string? DrawSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnDrawStep, NeedsOnBattlefield: true, Step: nameof(MagicPhase.Draw),
        Costs.Count: 0, Targets.Count: 0, Effects: [ClockDamageInstruction], Conditions.Count: 0,
    } ? Source(ability, Draw) : null;

    internal static string? ActivationSource(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 4, Colors.Count: 0 } }], Effects: [DoomCounterEffect { Add: false }],
    } ? Source(ability, Remove) : null;

    internal static bool SupportsTrigger(CardDefinition card, TriggeredAbility ability) => Matches(card)
        && (UpkeepSource(ability) == card.Id && ability.Text == card.OracleText.Split('$')[0]
            || DrawSource(ability) == card.Id && ability.Text == card.OracleText.Split('$')[1]);

    internal static bool SupportsActivation(CardDefinition card, ICardAbility ability) => Matches(card)
        && ActivationSource(ability) == card.Id && ability.Text == card.OracleText.Split('$')[2];

    private static bool CastCost(MagicMana.ManaCost cost) => cost.Value == 6 && cost.Colors.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(new(6, []))], [], [], card.OracleText) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && CastCost(pool.GetManaCost(card))
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && CastCost(cast.Cost)
        && pool.GetAbilities(card) is [TriggeredAbility upkeep, TriggeredAbility draw, ActivatedAbility activation]
        && UpkeepSource(upkeep) == card.Id && DrawSource(draw) == card.Id
        && SupportsTrigger(card, upkeep) && SupportsTrigger(card, draw) && SupportsActivation(card, activation);

    private sealed class DoomCounterEffect(bool add) : EffectComponent
    {
        internal bool Add { get; } = add;
        public override string Id => Add ? "clock-add-doom" : "clock-remove-doom";
        public override string Describe() => Add ? "put a doom counter on this artifact" : "remove a doom counter from this artifact";
        public override void Resolve(EffectContext context)
        {
            var source = context.State.Cards.Get(context.Resolution.Source);
            if (Add)
            {
                if (source.CounterTotal(Doom) < int.MaxValue) context.Runtime.AddCounter(source.Id, Doom, 1);
                return;
            }
            var counter = source.CountersOfType(Doom).FirstOrDefault(item => item.Amount > 0);
            if (counter is null) return;
            counter.Add(-1);
            if (counter.Amount == 0) source.Counters.Remove(counter);
            context.Log("Removed a doom counter from " + Name + ".");
        }
    }
}

internal sealed class ClockDamageInstruction : IEffect
{
    public string Id => "clock-doom-damage";
    public string Describe() => "deal damage equal to the number of doom counters to each player";
}
