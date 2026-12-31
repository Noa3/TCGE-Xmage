// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Life gain for the explicitly selected player, evaluated when the instruction resolves.</summary>
public sealed class GainLifeTargetPlayerEffect : EffectComponent
{
    public GainLifeTargetPlayerEffect(int amount) : this(new StaticValue(amount))
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
    }

    public GainLifeTargetPlayerEffect(IDynamicValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
    }

    public IDynamicValue Value { get; }
    /// <summary>The fixed printed amount, or zero when the amount is dynamic.</summary>
    public int Amount => Value is StaticValue fixedValue ? fixedValue.Value : 0;
    public override string Id => Value is StaticValue ? $"gain-target-player-life:{Amount}" : $"gain-target-player-life:dynamic:{Value.Describe()}";
    public override string Describe() => Value is StaticValue ? $"Target player gains {Amount} life." : $"Target player gains life equal to {Value.Describe()}.";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is { } player)
            ctx.Runtime.GainLife(player.Id, Math.Max(0, Value.Amount(ctx.State, ctx.Resolution)));
    }
}
