// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Doubles counters already on a permanent (CR 122.1): each chosen kind gains the same number again.</summary>
internal static class CounterDoubling
{
    internal static string Kind(string word) => word is "+1/+1" or "-1/-1" ? word : word.ToLowerInvariant();

    internal static void Double(EffectContext context, CardInstanceId id, string? counterType = null)
    {
        if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        IEnumerable<string> types = counterType is { } specific
            ? [specific]
            : card.Counters.Select(counter => counter.Type).Distinct(StringComparer.Ordinal).ToArray();
        foreach (var type in types)
        {
            var current = card.CounterTotal(type);
            if (current <= 0) continue;
            var increase = (int)Math.Max(0, Math.Min(current, int.MaxValue - current));
            if (increase > 0) context.Runtime.AddCounter(card.Id, type, increase);
        }
    }
}

/// <summary>"double the number of [kind] counters on this creature/source". A null kind doubles every kind.</summary>
internal sealed class DoubleCountersOnSourceEffect(string? counterType) : EffectComponent
{
    internal string? CounterType { get; } = counterType;
    public override string Id => $"double-counters-on-source:{CounterType ?? "all"}";
    public override string Describe() => $"double the number of {(CounterType is null ? "each kind of counter" : CounterType + " counters")} on this permanent";

    public override void Resolve(EffectContext context) => CounterDoubling.Double(context, context.Resolution.Source, CounterType);
}

/// <summary>"double the number of [kind] counters on each creature you control".</summary>
internal sealed class DoubleCountersOnControlledCreaturesEffect(string? counterType) : EffectComponent
{
    internal string? CounterType { get; } = counterType;
    public override string Id => $"double-counters-on-controlled-creatures:{CounterType ?? "all"}";
    public override string Describe() => $"double the number of {(CounterType is null ? "each kind of counter" : CounterType + " counters")} on each creature you control";

    public override void Resolve(EffectContext context)
    {
        foreach (var id in context.State.Battlefields
                     .Where(card => card.Controller == context.Controller && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
                     .Select(card => card.Id).ToArray())
            CounterDoubling.Double(context, id, CounterType);
    }
}

/// <summary>"double the number of [kind] counters on enchanted/equipped creature".</summary>
internal sealed class DoubleCountersOnHostEffect(string? counterType) : EffectComponent
{
    internal string? CounterType { get; } = counterType;
    public override string Id => $"double-counters-on-host:{CounterType ?? "all"}";
    public override string Describe() => $"double the number of {(CounterType is null ? "each kind of counter" : CounterType + " counters")} on the enchanted or equipped creature";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield, AttachedTo: { } host }
            || context.State.Cards.TryGet(host) is not { Zone.Kind: ZoneKind.Battlefield }
            || !MagicRules.HasCurrentType(context.State, host, MagicCardTypes.Creature)) return;
        CounterDoubling.Double(context, host, CounterType);
    }
}

/// <summary>"double the number of each kind of counter on target permanent".</summary>
internal sealed class DoubleAllCountersOnTargetEffect : EffectComponent
{
    public override string Id => "double-all-counters-on-target";
    public override string Describe() => "double the number of each kind of counter on that permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is { } target) CounterDoubling.Double(context, target.Id);
    }
}
