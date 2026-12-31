// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Fixed life loss for the explicitly selected player, not damage or a payment.</summary>
public sealed class LoseLifeTargetPlayerEffect : EffectComponent
{
    public LoseLifeTargetPlayerEffect(int amount)
        : this(new StaticValue(amount))
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
    }

    public LoseLifeTargetPlayerEffect(IDynamicValue amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        Value = amount;
    }

    /// <summary>The fixed amount, or zero for a dynamic instruction; use Value during resolution.</summary>
    public int Amount => Value is StaticValue fixedValue ? fixedValue.Value : 0;
    public IDynamicValue Value { get; }
    public override string Id => Value is StaticValue ? $"lose-target-player-life:{Amount}" : $"lose-target-player-life:{Value.Describe()}";
    public override string Describe() => $"Target player loses {Value.Describe()} life.";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } player) return;
        var amount = Math.Max(0, Value.Amount(ctx.State, ctx.Resolution));
        if (amount > 0) ctx.Runtime.LoseLife(player.Id, amount);
    }
}
