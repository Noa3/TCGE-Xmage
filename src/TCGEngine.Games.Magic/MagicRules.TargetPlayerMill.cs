// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private void CompleteDepartedTargetPlayerMills(MatchState state, IEffectRuntime runtime)
    {
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return;
        foreach (var request in state.PendingDecisions.ToArray())
        {
            if (!TargetPlayerMillRequest.IsContinuation(entry, request)
                || !state.TryGetPlayer(request.Player, out var chooser) || !chooser.HasLost) continue;
            // The departed owner's graveyard left too; there is no surviving group to order.
            state.RemovePendingDecision(request.Id);
            state.PopStack();
            CompleteResolution(state, entry, runtime);
            return;
        }
    }

    private void CompleteTargetPlayerMillResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = TargetPlayerMillRequest.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        CompleteResolution(state, entry, runtime);
    }
}
