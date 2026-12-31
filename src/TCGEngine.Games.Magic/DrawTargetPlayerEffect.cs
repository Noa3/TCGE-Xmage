// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Draw instruction for the explicitly selected player, never an inferred opponent.</summary>
public sealed class DrawTargetPlayerEffect : EffectComponent
{
    public DrawTargetPlayerEffect(int count)
        : this(new StaticValue(count))
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
    }

    public DrawTargetPlayerEffect(IDynamicValue count)
    {
        ArgumentNullException.ThrowIfNull(count);
        Value = count;
    }

    /// <summary>The fixed count, or zero for a dynamic instruction; use Value during resolution.</summary>
    public int Count => Value is StaticValue fixedValue ? fixedValue.Value : 0;
    public IDynamicValue Value { get; }
    public override string Id => Value is StaticValue ? $"draw-target-player:{Count}" : $"draw-target-player:{Value.Describe()}";
    public override string Describe() => $"Target player draws {Value.Describe()} card(s).";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } player) return;
        var count = Math.Max(0, Value.Amount(ctx.State, ctx.Resolution));
        // Intent is public; actual drawn identities remain in the runtime's authorized view channels.
        ctx.Log($"{player.Id} is instructed to draw {count} card(s).");
        ctx.Runtime.DrawCard(player.Id, count);
    }
}
