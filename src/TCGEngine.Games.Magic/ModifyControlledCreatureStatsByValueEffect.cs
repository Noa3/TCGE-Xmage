// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Evaluates one current amount, then applies equal temporary stats to the current creature group.</summary>
public sealed class ModifyControlledCreatureStatsByValueEffect : EffectComponent
{
    public ModifyControlledCreatureStatsByValueEffect(IDynamicValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
    }

    public IDynamicValue Value { get; }
    public override string Id => $"controlled_creature_stats:dynamic:{Value.Describe()}:until_eot";
    public override string Describe() => $"creatures you control get +X/+X until end of turn, where X is {Value.Describe()}";

    public override void Resolve(EffectContext ctx)
    {
        var amount = Value.Amount(ctx.State, ctx.Resolution);
        new ModifyControlledCreatureStatsEffect(amount, amount).Resolve(ctx);
    }
}
