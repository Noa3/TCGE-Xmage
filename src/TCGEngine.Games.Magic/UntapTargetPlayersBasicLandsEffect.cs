// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Target player untaps all basic lands they control." They untap together, so replacements apply to each.</summary>
internal sealed class UntapTargetPlayersBasicLandsEffect : EffectComponent
{
    public override string Id => "untap_target_players_basic_lands";
    public override string Describe() => "target player untaps all basic lands they control";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } target)
        {
            ctx.Log("The target player is gone.");
            return;
        }
        var lands = ctx.State.Battlefields.Where(card => card.Controller == target.Id && card.IsTapped
            && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Land)
            && MagicRules.HasCurrentSupertype(ctx.State, card.Id, "Basic")).Select(card => card.Id).ToArray();
        if (lands.Length > 0) ctx.Runtime.UntapTogether(lands);
    }
}
