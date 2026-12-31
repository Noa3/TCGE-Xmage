// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal enum SurveilOneOrigin { Spell, EntryTrigger, Activation }

/// <summary>A private top-card choice; its registered flat program resumes after the answer.</summary>
internal sealed class SurveilOneEffect : EffectComponent
{
    public SurveilOneEffect(SurveilOneOrigin origin = SurveilOneOrigin.Spell) => Origin = origin;
    internal SurveilOneOrigin Origin { get; }
    internal bool IsTerminal => Origin is SurveilOneOrigin.EntryTrigger or SurveilOneOrigin.Activation;
    public override string Id => Origin switch
    {
        SurveilOneOrigin.EntryTrigger => "entry-surveil:1",
        SurveilOneOrigin.Activation => "activated-surveil:1",
        _ => "surveil:1"
    };
    public override string Describe() => "surveil 1";

    public override void Resolve(EffectContext ctx)
    {
        var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller));
        ctx.Log($"{ctx.Controller} surveils 1.");
        // "Whenever you surveil" (PlayerActionTriggers).
        ctx.Runtime.ReportPlayerAction(ctx.Controller, "surveil");
        if (library.Order.Count == 0) return;
        var top = library.Order[0];
        var question = new DecisionRequest(ctx.Runtime.NewDecisionId(), ctx.Controller, DecisionKind.ChooseOne,
            SurveilOneRequest.Prompt(ctx.State.Cards.GetDefinition(top).Name, Origin), SurveilOneRequest.Options(top),
            abilityId: SurveilOneRequest.KeyFor(ctx.Resolution));
        if (IsTerminal) ctx.Resolution.SuspendForDecision(question.Id);
        ctx.Runtime.CreateDecision(question);
    }
}
