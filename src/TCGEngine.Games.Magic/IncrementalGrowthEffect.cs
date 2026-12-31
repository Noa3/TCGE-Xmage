// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Put a +1/+1 counter on target creature, two +1/+1 counters on another
/// target creature, and three +1/+1 counters on a third target creature."
/// (Incremental Growth; Incremental Blight is the -1/-1 mirror): each of the
/// three target slots takes its own count (the PumpPair pattern, with counters).
/// </summary>
internal sealed class IncrementalGrowthEffect(string counterType = MagicCounters.PlusOnePlusOne) : EffectComponent
{
    internal string CounterType { get; } = counterType;

    public override string Id => CounterType == MagicCounters.PlusOnePlusOne
        ? "incremental-growth:counters-1-2-3"
        : "incremental-blight:counters-1-2-3";
    public override string Describe() =>
        $"put a {CounterType} counter on target creature, two on another target creature, and three on a third target creature";

    public override void Resolve(EffectContext context)
    {
        for (var slot = 0; slot < 3; slot++)
        {
            if (context.TargetOrNull(slot) is not { } target) continue;
            if (context.State.Cards.TryGet(target.Id) is not { Zone.Kind: ZoneKind.Battlefield }) continue;
            context.Runtime.AddCounter(target.Id, CounterType, slot + 1);
            context.Log($"{MagicCardNames.Name(context, target)} gets {slot + 1} {CounterType} counter(s).");
        }
    }
}
