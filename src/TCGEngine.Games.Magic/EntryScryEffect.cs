// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One private complete placement for a bounded Scry ability.</summary>
internal sealed class EntryScryEffect : EffectComponent
{
    public EntryScryEffect(int count, bool forActivation = false)
    {
        if (count is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(count));
        Count = count;
        ForActivation = forActivation;
    }
    public int Count { get; }
    public bool ForActivation { get; }
    public override string Id => $"entry-scry:{Count}";
    public override string Describe() => $"scry {Count}";
    public override void Resolve(EffectContext context)
    {
        var cards = EntryScryRequest.Look(context.State, context.Controller, this, context.Resolution.Ability);
        context.Log($"{context.Controller} scries {Count}.");
        // "Whenever you scry" (PlayerActionTriggers).
        context.Runtime.ReportPlayerAction(context.Controller, "scry");
        if (cards.Length == 0) return;
        var request = new DecisionRequest(context.Runtime.NewDecisionId(), context.Controller, DecisionKind.ChooseOne,
            EntryScryRequest.Prompt(context.State, cards, Count, ForActivation), EntryScryRequest.Options(cards),
            abilityId: EntryScryRequest.KeyFor(context.Resolution));
        context.Resolution.SuspendForDecision(request.Id);
        context.Runtime.CreateDecision(request);
    }
}
