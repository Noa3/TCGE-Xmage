// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Draws for the controller of the actual stack target, not an inferred opponent.</summary>
public sealed class DrawStackControllerEffect(int slot = 0) : EffectComponent
{
    public int Slot { get; } = slot;
    public override string Id => $"draw-stack-controller:{Slot}";
    public override string Describe() => "its controller draws a card";

    public override void Resolve(EffectContext ctx)
    {
        // Counter marks the target; existing priority cleanup retires it after these instructions.
        var target = ctx.StackTargetOrNull(Slot);
        if (target is null)
        {
            ctx.Log("Controller draw: the targeted stack object is no longer available.");
            return;
        }
        var player = target.Controller;
        ctx.Log($"{player} is instructed to draw 1 card(s).");
        ctx.Runtime.DrawCard(player, 1);
    }
}
