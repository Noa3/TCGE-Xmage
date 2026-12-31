// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool IsBatch49SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.Count == 1;

    private static bool TryReadBatch49Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch49SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (text == "Add one mana of any color.")
        {
            ability = Program([], [new AddAnyColorManaEffect(1)]);
            return true;
        }
        if (text == "Double the power of target creature until end of turn.")
        {
            ability = Program([MagicTargets.Creature], [new DoubleTargetPowerUntilEndOfTurnEffect()]);
            return true;
        }
        if (text == "Distribute two +1/+1 counters among one or two target creatures.")
        {
            ability = Program([new DividedCountersAmongSpec(MagicCounters.PlusOnePlusOne, 2, 2, MagicTargets.Creature)],
                [new DividedCountersAmongEffect(MagicCounters.PlusOnePlusOne, 2)]);
            return true;
        }
        if (text == "Distribute two -1/-1 counters among one or two target creatures.")
        {
            ability = Program([new DividedCountersAmongSpec(MagicCounters.MinusOneMinusOne, 2, 2, MagicTargets.Creature)],
                [new DividedCountersAmongEffect(MagicCounters.MinusOneMinusOne, 2)]);
            return true;
        }
        if (text == "Distribute three +1/+1 counters among one, two, or three target creatures you control.")
        {
            ability = Program([new DividedCountersAmongSpec(MagicCounters.PlusOnePlusOne, 3, 3, MagicTargets.CreatureYouControl)],
                [new DividedCountersAmongEffect(MagicCounters.PlusOnePlusOne, 3)]);
            return true;
        }
        if (text == "Distribute three +1/+1 counters among one, two, or three target creatures, then double the number of +1/+1 counters on each of those creatures.")
        {
            ability = Program([new DividedCountersAmongSpec(MagicCounters.PlusOnePlusOne, 3, 3, MagicTargets.Creature)],
                [new DividedCountersThenDoubleEffect(MagicCounters.PlusOnePlusOne, 3)]);
            return true;
        }
        return false;
    }
}

/// <summary>"Double the power of target creature until end of turn." (Unleash Fury): adds the target's current power
/// again as a turn-bound modifier, so later pumps and counters are not folded into the doubling (CR 613.4c).</summary>
internal sealed class DoubleTargetPowerUntilEndOfTurnEffect : EffectComponent
{
    public override string Id => "double-target-power";
    public override string Describe() => "double target creature's power until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var power = MagicRules.PowerOf(context.State, target);
        if (power == 0) return;
        var origin = context.Resolution.Source.IsValid ? context.Resolution.Source.ToString() : "effect";
        context.Runtime.AddCounterModifier(target.Id, new StatModifier("power", power, origin, context.State.TurnNumber));
        context.Log($"{MagicCardNames.Name(context, target)}'s power is doubled until end of turn.");
    }
}

/// <summary>"Distribute N counters among ... target creatures, then double the number of those counters on each of those
/// creatures." (Biogenic Upgrade): each recipient gets its shared counters, then the total counters of that kind on it
/// are doubled.</summary>
internal sealed class DividedCountersThenDoubleEffect(string counter, int amount) : EffectComponent
{
    internal string Counter { get; } = counter;
    internal int Amount { get; } = amount;
    public override string Id => FormattableString.Invariant($"divided-counters-then-double:{Counter}:{Amount}");
    public override string Describe() => $"put {Amount} {Counter} counters divided among the targets, then double those counters on each";

    public override void Resolve(EffectContext context)
    {
        var spec = context.Resolution.Ability.Targets.OfType<DividedCountersAmongSpec>().FirstOrDefault();
        foreach (var group in context.Resolution.Targets.GroupBy(id => id))
        {
            if (context.State.Cards.TryGet(group.Key) is not { Zone.Kind: ZoneKind.Battlefield } card) continue;
            if (spec is not null && !spec.IsLegalPermanentTarget(context.State, group.Key, context.Controller)) continue;
            context.Runtime.AddCounter(card.Id, Counter, group.Count());
            var total = card.CounterTotal(Counter);
            if (total > 0) context.Runtime.AddCounter(card.Id, Counter, total);
        }
    }
}
