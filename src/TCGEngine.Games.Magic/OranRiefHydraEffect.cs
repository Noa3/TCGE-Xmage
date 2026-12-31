// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a land enters the battlefield under your control, put a +1/+1 counter on ~.
/// If that land is a Forest, put two +1/+1 counters on ~ instead." (Oran-Rief Hydra):
/// one instruction whose instead-branch is evaluated against the land that entered —
/// carried on the waiting trigger as its event object (CollectLandEntryTriggers stamps
/// it for this effect), so a land that has since left reads as the plain amount.
/// </summary>
internal sealed class EnteredLandSubtypeCountersEffect(int normalAmount, int subtypeAmount, string subtype)
    : EffectComponent, IEventPlayerEffect
{
    internal int NormalAmount { get; } = normalAmount;
    internal int SubtypeAmount { get; } = subtypeAmount;
    internal string Subtype { get; } = subtype;

    public override string Id => $"landfall-counters:{NormalAmount}:{SubtypeAmount}:{Subtype}";
    public override string Describe() => SubtypeAmount == NormalAmount + 1 && NormalAmount == 1
        ? $"put a +1/+1 counter on this creature, or {SubtypeAmount} if that land is a {Subtype}"
        : $"put {NormalAmount} +1/+1 counter(s) on this creature, or {SubtypeAmount} if that land is a {Subtype}";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source)
            return;
        var amount = NormalAmount;
        if (ctx.Resolution.EventController is { Object: var landId } && landId.IsValid
            && ctx.State.Cards.TryGet(landId) is { Zone.Kind: ZoneKind.Battlefield }
            && MagicRules.HasCurrentSubtype(ctx.State, landId, Subtype))
            amount = SubtypeAmount;
        ctx.Runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, amount);
        ctx.Log(amount == SubtypeAmount
            ? $"{MagicCardNames.Name(ctx, source)} gets {amount} +1/+1 counters (that land is a {Subtype})."
            : $"{MagicCardNames.Name(ctx, source)} gets {amount} +1/+1 counter(s).");
    }
}
