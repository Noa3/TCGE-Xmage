// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The private one-card choice; the module resumes the bounded flat program after its answer.</summary>
internal sealed class ScryOneEffect : EffectComponent
{
    public override string Id => "scry:1";
    public override string Describe() => "scry 1";

    internal static DecisionOption[] Options(CardInstanceId top) =>
        [new DecisionOption("top", "Keep on top", top), new DecisionOption("bottom", "Put on bottom", top)];

    public override void Resolve(EffectContext ctx)
    {
        ctx.Log($"{ctx.Controller} scries 1.");
        // "Whenever you scry" (PlayerActionTriggers).
        ctx.Runtime.ReportPlayerAction(ctx.Controller, "scry");
        if (ScryOneRequest.CurrentTopCard(ctx.State, ctx.Controller) is not { } top) return;
        var name = ctx.State.Cards.GetDefinition(top).Name;
        var counterScry = SpellRestrictionRecipe.CounterScryCount(ctx.Resolution.Ability) == 1;
        var prefix = counterScry ? "Scry 1: "
            : ctx.Resolution.Ability.Effects is [ReturnToHandEffect { ToController: false }, ScryOneEffect]
            ? "Scry 1 after return: "
            : ctx.Resolution.Ability.Effects is [DestroyEffect, ScryOneEffect]
            ? "Scry 1 after destruction: "
            : ctx.Resolution.Ability.Effects is [ModifyAllCreatureStatsEffect { Power: -2, Toughness: -2 }, ScryOneEffect]
            ? "Scry 1 after stat reduction: "
            : ScryOneRequest.InstructionIndex(ctx.Resolution.Ability) == 2 ? "Scry 1 after first strike: "
            : ScryOneRequest.InstructionIndex(ctx.Resolution.Ability) == 1 ? "Scry 1 after library placement: " : "Scry 1: ";
        var decision = ctx.Runtime.NewDecisionId();
        if (counterScry) ctx.Resolution.SuspendForDecision(decision);
        ctx.Runtime.CreateDecision(new DecisionRequest(decision, ctx.Controller, DecisionKind.ChooseOne, prefix + name,
            Options(top), abilityId: ScryOneRequest.KeyFor(ctx.Resolution)));
    }
}
