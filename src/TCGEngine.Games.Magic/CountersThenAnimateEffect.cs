// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Put three +1/+1 counters on target artifact you control. If it isn't a creature, it becomes a
/// 0/0 Robot creature in addition to its other types." (Does Machines level 3): counters first, then
/// a lasting animation (no duration printed) keeping the permanent's other types.
/// </summary>
internal sealed class CountersThenAnimateEffect(int counters, int power, int toughness, string subtype) : EffectComponent
{
    internal int Counters { get; } = counters;
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal string Subtype { get; } = subtype;

    public override string Id => FormattableString.Invariant($"counters-then-animate:{Counters}:{Power}/{Toughness}:{Subtype}");

    public override string Describe() => $"put {Counters} +1/+1 counter(s) on target permanent; if it isn't a creature, it becomes a {Power}/{Toughness} {Subtype} creature in addition to its other types";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        context.Runtime.AddCounter(target.Id, MagicCounters.PlusOnePlusOne, Counters);
        if (MagicRules.HasCurrentType(context.State, target.Id, MagicCardTypes.Creature)) return;
        var animation = new SelfAnimation.Animation(Power, Toughness, [], [Subtype], Artifact: false, []);
        target.TurnBound.Add(new TurnBoundEffect(animation.Kind, null, null));
        context.Log($"{MagicCardNames.Name(context, target)} becomes a {Power}/{Toughness} {Subtype} creature in addition to its other types.");
    }
}
