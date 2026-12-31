// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A bounded resolution-time type choice followed by one draw per matching controlled permanent.</summary>
internal sealed class ChooseCreatureTypeDrawEffect : EffectComponent
{
    public override string Id => "choose-creature-type-draw";
    public override string Describe() => "choose a creature type, then draw for each permanent you control of that type";

    public override void Resolve(EffectContext ctx) => ctx.Runtime.CreateDecision(new DecisionRequest(
        ctx.Runtime.NewDecisionId(), ctx.Controller, DecisionKind.ChooseOne, CreatureTypeDrawRequest.Prompt,
        CreatureTypeDrawRequest.Options(), minSelections: 1, maxSelections: 1,
        abilityId: CreatureTypeDrawRequest.KeyFor(ctx.Resolution)));
}
