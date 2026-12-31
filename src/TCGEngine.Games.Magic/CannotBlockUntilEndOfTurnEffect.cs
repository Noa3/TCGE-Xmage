// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>An object-local blocking restriction, not a granted creature ability.</summary>
public sealed class CannotBlockUntilEndOfTurnEffect : EffectComponent
{
    internal const string Kind = "magic.cannot-block-this-turn";
    public override string Id => "cannot_block_target_until_eot";
    public override string Describe() => "target creature can't block this turn";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var entry = new TurnBoundEffect(Kind, null, ctx.State.TurnNumber);
        if (!target.TurnBound.Contains(entry)) target.TurnBound.Add(entry);
        ctx.Log("The target creature can't block this turn.");
    }
}
