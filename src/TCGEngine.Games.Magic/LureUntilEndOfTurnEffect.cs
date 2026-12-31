// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "All creatures able to block target creature this turn do so." (CR 509.1c): until end of turn the creature carries the
/// same blocking requirement as a printed lure (LureRequirement.Applies), checked by MagicRules.PlanRequiredBlocks.
/// </summary>
public sealed class LureUntilEndOfTurnEffect : EffectComponent
{
    internal const string Kind = "magic.lure-this-turn";
    public override string Id => "lure_target_until_eot";
    public override string Describe() => "all creatures able to block target creature this turn do so";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var entry = new TurnBoundEffect(Kind, null, ctx.State.TurnNumber);
        if (!target.TurnBound.Contains(entry)) target.TurnBound.Add(entry);
        ctx.Log("All creatures able to block the target creature this turn do so.");
    }
}
