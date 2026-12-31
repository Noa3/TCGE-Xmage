// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The bounded, untapped, own-graveyard reanimation instruction.</summary>
public sealed class ReturnGraveyardCreatureToBattlefieldEffect : EffectComponent
{
    /// <summary>"... onto the battlefield tapped" (Deadly Plot).</summary>
    public bool Tapped { get; init; }

    public override string Id => "returnGraveyardCreatureToBattlefield";
    public override string Describe() => "return target creature card from your graveyard to the "
        + (Tapped ? "battlefield tapped" : "battlefield");

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null || target.Zone != ZoneId.Of(ZoneKind.Graveyard, ctx.Controller)
            || !ctx.State.Cards.GetDefinition(target.Id).HasType(MagicCardTypes.Creature)) return;
        if (Tapped) ctx.Runtime.MoveCardToBattlefieldTapped(target.Id);
        else ctx.Runtime.MoveCard(target.Id, ZoneId.Battlefield);
        ctx.Log($"Return {MagicCardNames.Name(ctx, target)} to the battlefield{(Tapped ? " tapped" : "")}.");
    }
}
