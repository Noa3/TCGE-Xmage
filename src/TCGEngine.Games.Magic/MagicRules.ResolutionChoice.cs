// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private DecisionValidation ApplyResolutionChoice(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ResolutionChoice.Validate(state, request, answer);
        if (!validation.Success) return validation;
        var entry = ResolutionChoice.EntryFor(state, request)!;
        var effect = ResolutionChoice.WaitingIn(state, entry, request)!;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        effect.Apply(state, runtime, request.Player, answer.SelectedOptionIds);
        if (effect is CascadeEffect) CastCascadeChoice(state, request, entry, answer.SelectedOptionIds, runtime);
        if (effect is EtaliExileCastEffect) CastEtaliChoice(state, request, entry, answer.SelectedOptionIds, runtime);
        if (effect is MadnessEffect) CastMadnessChoice(state, request, entry, answer.SelectedOptionIds, runtime);
        if (effect is SuspendCastEffect) CastSuspendChoice(state, request, entry, answer.SelectedOptionIds, runtime);
        if (effect is ReboundCastEffect) CastReboundChoice(state, request, entry, answer.SelectedOptionIds, runtime);
        if (effect is HideawayPlayEffect) CastHideawayChoice(state, request, entry, answer.SelectedOptionIds, runtime);
        if (effect is BeseechSearchEffect) ExileBeseechChoice(state, entry, answer.SelectedOptionIds, runtime);
        if (effect is BeseechCastEffect) CastBeseechChoice(state, request, entry, answer.SelectedOptionIds, runtime);
        // "If you do, ..." and whatever the program says after the choice.
        ContinueWith(state, entry, [.. effect.FollowUp(answer.SelectedOptionIds),
            .. NestedProgram.After(entry.Resolution.Ability.Effects, effect)], runtime);
        return DecisionValidation.Ok;
    }
}
