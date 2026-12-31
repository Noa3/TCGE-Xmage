// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Untaps the controller's current creatures through the ordinary replacement-aware runtime.</summary>
public sealed class UntapControlledCreaturesEffect : EffectComponent
{
    public override string Id => "untap_controlled_creatures";
    public override string Describe() => "untap all creatures you control";

    public override void Resolve(EffectContext ctx)
    {
        var recipients = ctx.State.Battlefields.Where(card => card.Controller == ctx.Controller
            && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        // Snapshot the group and attempt each untap once. Stun can replace it without untapping.
        foreach (var id in recipients)
            ctx.Runtime.Untap(id);
    }
}
