// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Activate this ability only during your turn." (Humble Defector): an activation limit on the active player.</summary>
internal sealed class YourTurnActivationCondition : ICondition
{
    public bool IsMet(EffectContext ctx) => ctx.Controller == ctx.State.ActivePlayer;
    public string Describe() => "only during your turn";
}

/// <summary>"Target opponent gains control of ~." (Humble Defector): the player target takes permanent
/// control of the ability's source.</summary>
internal sealed class TargetOpponentGainsControlOfSourceEffect : EffectComponent
{
    public override string Id => "target-opponent-gains-control-of-source";
    public override string Describe() => "target opponent gains control of this permanent";

    public override void Resolve(EffectContext ctx)
    {
        var thief = ctx.PlayerTargetOrNull(0)?.Id ?? PlayerId.None;
        if (!thief.IsValid || ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source)
        {
            ctx.Log("No opponent gains control of this permanent.");
            return;
        }
        source.Controller = thief;
        ctx.Log($"{thief} gains control of {MagicCardNames.Name(ctx, source)}.");
    }
}
