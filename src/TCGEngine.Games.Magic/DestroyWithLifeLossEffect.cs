// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Destroys the target, then applies the spell's unconditional life-loss instruction.</summary>
internal sealed class DestroyWithLifeLossEffect(bool targetController) : EffectComponent
{
    public override string Id => targetController ? "destroy_with_life_loss:target_controller" : "destroy_with_life_loss:self";

    public override string Describe() => targetController
        ? "Destroy target. Its controller loses 2 life."
        : "Destroy target. You lose 2 life.";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        // Moving the permanent may reset its controller. Regeneration or indestructible does not prevent life loss.
        var recipient = targetController ? target.Controller : ctx.Controller;
        ctx.Runtime.DestroyPermanent(target.Id, "destroy target");
        ctx.Runtime.LoseLife(recipient, 2);
    }
}
