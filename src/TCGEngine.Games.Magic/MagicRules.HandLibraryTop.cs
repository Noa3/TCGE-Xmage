// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private void CompleteHandLibraryTopResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = HandLibraryTopRequest.EntryFor(state, request);
        if (entry is null) return;
        if (state.PendingDecisions.Any(next => next.Id != request.Id && HandLibraryTopRequest.IsBoundTo(entry, next))) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        CompleteResolution(state, entry, runtime);
    }

    private static void RetireDepartedHandLibraryTopChoice(MatchState state, StackEntry entry)
    {
        if (!state.TryGetPlayer(entry.Controller, out var player) || !player.HasLost) return;
        foreach (var request in state.PendingDecisions.Where(request => HandLibraryTopRequest.IsBoundTo(entry, request)).ToArray())
            state.RemovePendingDecision(request.Id);
    }

    private void CompleteDepartedHandLibraryTopChoices(MatchState state, IEffectRuntime runtime)
    {
        foreach (var request in state.PendingDecisions.Where(HandLibraryTopRequest.IsChoice).ToArray())
        {
            var entry = state.Stack.LastOrDefault();
            if (entry is null || !HandLibraryTopRequest.IsBoundTo(entry, request)
                || !state.Player(entry.Controller).HasLost) continue;
            // All selected hand cards belong to the departed drawer; never invent a choice.
            state.RemovePendingDecision(request.Id);
            state.PopStack();
            CompleteResolution(state, entry, runtime);
        }
    }
}
