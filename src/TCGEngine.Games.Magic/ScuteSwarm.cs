// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Landfall - Whenever a land enters the battlefield under your control, create a 1/1 green Insect
/// creature token. If you control six or more lands, create a token that's a copy of Scute Swarm instead."
/// (Scute Swarm): one instruction with the instead-branch evaluated at resolution.
/// </summary>
internal sealed class ScuteSwarmLandfallEffect(string insectTokenId) : EffectComponent
{
    public override string Id => "scute-swarm-landfall";
    public override string Describe() => "create a 1/1 Insect token, or a token that's a copy of Scute Swarm if you control six or more lands";

    public override void Resolve(EffectContext ctx)
    {
        if (MagicRules.CountCurrentLands(ctx.State, ctx.Controller, basicLandType: null) >= 6)
            new CreateTokenCopyEffect(target: false).Resolve(ctx);
        else
            new CreateTokenEffect(insectTokenId).Resolve(ctx);
    }
}
