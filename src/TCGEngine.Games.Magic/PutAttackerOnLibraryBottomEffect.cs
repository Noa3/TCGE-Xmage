// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Puts one target creature on the bottom of its owner's library; its controller gains life equal to
/// the toughness it last had on the battlefield (CR 608.2h, 400.7).
/// </summary>
internal sealed class PutAttackerOnLibraryBottomEffect : EffectComponent
{
    public override string Id => "put_creature_on_library_bottom_with_toughness_life";
    public override string Describe() => "put target creature on the bottom of its owner's library; its controller gains life equal to its toughness";

    public override void Resolve(EffectContext ctx) => Resolve(ctx, replacedByCommanderZone: false);

    /// <summary>A commander replacement changes only the destination; the life instruction still follows.</summary>
    internal void Resolve(EffectContext ctx, bool replacedByCommanderZone)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
            || !MagicRules.HasCurrentType(ctx.State, target.Id, MagicCardTypes.Creature)) return;
        // Read the controller and toughness while the card is still the battlefield object.
        var controller = target.Controller;
        var gain = MagicRules.ToughnessOf(ctx.State, target);
        if (!replacedByCommanderZone)
        {
            ctx.Runtime.MoveCard(target.Id, ZoneId.Of(ZoneKind.Library, target.Owner));
            ctx.Log($"Put the target creature on the bottom of {target.Owner}'s library.");
        }
        // A negative toughness does not turn a life gain instruction into a loss (CR 107.1b).
        if (gain > 0 && !ctx.State.Player(controller).HasLost) ctx.Runtime.GainLife(controller, gain);
    }
}
