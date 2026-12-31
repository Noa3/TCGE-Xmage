// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Ordered owner-library movement; the recipe supplies its current permanent-domain target predicate.</summary>
public sealed class PutPermanentOnOwnersLibraryEffect : EffectComponent
{
    public override string Id => "putPermanentOnOwnersLibraryTop";
    public override string Describe() => "put target permanent on top of its owner's library";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null || target.Zone.Kind != ZoneKind.Battlefield) return;
        var owner = target.Owner;
        ctx.Runtime.MoveCardToLibraryTop(target.Id, owner);
        ctx.Log($"Put the target permanent on top of {owner}'s library.");
    }
}
