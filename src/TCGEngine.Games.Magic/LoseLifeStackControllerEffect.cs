// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Fixed life loss for the actual targeted spell's controller, never an inferred opponent.</summary>
public sealed class LoseLifeStackControllerEffect : EffectComponent
{
    public LoseLifeStackControllerEffect(int amount, int slot = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        Amount = amount; Slot = slot;
    }
    public int Amount { get; }
    public int Slot { get; }
    public override string Id => $"lose-stack-controller-life:{Slot}:{Amount}";
    public override string Describe() => $"Its controller loses {Amount} life.";
    public override void Resolve(EffectContext ctx)
    {
        // The existing counter marks its target; priority cleanup retires it after this program.
        if (ctx.StackTargetOrNull(Slot) is { } target) ctx.Runtime.LoseLife(target.Controller, Amount);
    }
}
