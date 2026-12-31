// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Renown N (CR 702.112): "When this creature deals combat damage to a player, if it isn't renowned, put N +1/+1 counters on
/// it and it becomes renowned." Renowned is a TurnBound designation on the permanent, removed when it leaves the battlefield.
/// </summary>
internal sealed class RenownEffect(int amount) : EffectComponent
{
    internal const string Marker = "magic.renowned";
    internal int Amount { get; } = amount;
    public override string Id => string.Create(CultureInfo.InvariantCulture, $"renown:{Amount}");
    public override string Describe() => $"if it isn't renowned, put {Amount} +1/+1 counter(s) on it and it becomes renowned";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source
            || source.HasTurnBound(Marker)) return;
        ctx.Runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, Amount);
        source.TurnBound.Add(new TurnBoundEffect(Marker, null, null));
        ctx.Log($"{ctx.State.Cards.GetDefinition(source.Id).Name} becomes renowned.");
    }
}
