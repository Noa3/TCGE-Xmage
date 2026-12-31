// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private DecisionValidation ApplySurveil(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = SurveilChoice.Validate(state, request, answer);
        if (!validation.Success) return validation;
        var entry = SurveilChoice.EntryFor(state, request)!;
        var cards = SurveilChoice.CurrentLook(state, request)!;
        var plan = SurveilChoice.Placements(cards.Length).Single(plan => plan.Id == answer.SelectedOptionIds[0]);
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        foreach (var index in plan.Graveyard)
            runtime.MoveCard(cards[index - 1], ZoneId.Of(ZoneKind.Graveyard, state.Cards.Get(cards[index - 1]).Owner));
        var kept = cards.Where((_, index) => plan.Top.Contains(index + 1)).ToArray();
        if (kept.Length > 0)
            runtime.ReorderLibraryPrefix(request.Player, kept, plan.Top.Select(index => cards[index - 1]).ToArray(), []);
        runtime.Log($"{request.Player} surveils: {plan.Graveyard.Length} to the graveyard, {plan.Top.Length} on top.");
        ContinueAfter<SurveilEffect>(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
