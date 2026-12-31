// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ExactActivationBody
{
    /// <summary>
    /// Two whole activation bodies read as they are printed: "You and target opponent each draw a card." (both players draw
    /// one, the active player first, CR 101.4) and "Tap another target creature." (the ability's own source is not a legal
    /// target, CR 115.10). Anything else in the sentence leaves the line unread.
    /// </summary>
    private static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadSharedDrawOrTapAnother(string body) =>
        body.Trim() switch
        {
            "You and target opponent each draw a card." => ([new PlayerTargetSpec(true)], [new YouAndTargetDrawEffect(1)]),
            "Tap another target creature." => ([new EntryPermanentTargetSpec("creature").AsAnother()], [new TapAnotherTargetEffect()]),
            _ => null,
        };
}

/// <summary>"Tap another target creature.": the source is excluded where the target is chosen and again on resolution.</summary>
internal sealed class TapAnotherTargetEffect : EffectComponent
{
    public override string Id => "tap_another_target";
    public override string Describe() => "tap another target creature";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { } target) return;
        if (ctx.Resolution.Source.IsValid && target.Id == ctx.Resolution.Source)
        {
            ctx.Log($"{MagicCardNames.Name(ctx, target)} taps another creature, not itself: the printed text says another.");
            return;
        }
        ctx.Runtime.Tap(target.Id);
        ctx.Log($"Tap {MagicCardNames.Name(ctx, target)}.");
    }
}
