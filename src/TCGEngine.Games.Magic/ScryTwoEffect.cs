// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One grouped private placement choice for the bounded flat draw/scry-two programs.</summary>
internal sealed class ScryTwoEffect : EffectComponent
{
    public override string Id => "scry:2";
    public override string Describe() => "scry 2";

    internal static DecisionOption[] Options(CardInstanceId[] cards) => cards.Length == 1
            ? new[] { new DecisionOption("top", "Keep on top", cards[0]), new DecisionOption("bottom", "Put on bottom", cards[0]) }
            : new[] {
                new DecisionOption("keep-12", "Keep 1, then 2 on top", cards[0]),
                new DecisionOption("keep-21", "Keep 2, then 1 on top", cards[1]),
                new DecisionOption("split-12", "Keep 1 on top; put 2 on bottom", cards[0]),
                new DecisionOption("split-21", "Keep 2 on top; put 1 on bottom", cards[1]),
                new DecisionOption("bottom-12", "Put 1, then 2 on bottom", cards[0]),
                new DecisionOption("bottom-21", "Put 2, then 1 on bottom", cards[1]),
            };
    internal static string FormatCards(IEnumerable<string> names) =>
        string.Join("; ", names.Select((name, index) => $"{index + 1} — {name}"));

    public override void Resolve(EffectContext ctx)
    {
        var cards = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller)).Order.Take(2).ToArray();
        ctx.Log($"{ctx.Controller} scries 2.");
        // "Whenever you scry" (PlayerActionTriggers).
        ctx.Runtime.ReportPlayerAction(ctx.Controller, "scry");
        if (cards.Length == 0) return;
        var counterScry = SpellRestrictionRecipe.CounterScryCount(ctx.Resolution.Ability) == 2;
        var prefix = counterScry ? "Scry 2: "
            : ScryTwoRequest.IsDrawTwoLifeLossProgram(ctx.Resolution.Ability)
            ? "Scry 2 before drawing two and losing two life: "
            : ScryTwoRequest.InstructionIndex(ctx.Resolution.Ability) == 1 ? "Scry 2 after drawing: " : "Scry 2: ";
        var decision = ctx.Runtime.NewDecisionId();
        if (counterScry) ctx.Resolution.SuspendForDecision(decision);
        ctx.Runtime.CreateDecision(new DecisionRequest(decision, ctx.Controller, DecisionKind.ChooseOne,
            prefix + FormatCards(cards.Select(card => ctx.State.Cards.GetDefinition(card).Name)), Options(cards),
            abilityId: ScryTwoRequest.KeyFor(ctx.Resolution)));
    }
}
