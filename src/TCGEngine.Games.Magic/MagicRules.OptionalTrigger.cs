// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private DecisionValidation ApplyOptionalTrigger(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = OptionalTriggerChoice.Validate(state, request, answer);
        if (!validation.Success) return validation;
        var entry = OptionalTriggerChoice.EntryFor(state, request)!;
        var effect = OptionalTriggerChoice.Of(entry.Resolution.Ability)!;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        // ExecuteResolutionEffects completes the resolution itself (or parks it again for a later question).
        if (answer.SelectedOptionIds is [OptionalTriggerChoice.Yes])
            ExecuteResolutionEffects(effect.Inner, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
        {
            runtime.Log($"{request.Player} declines: {effect.Describe()}.");
            CompleteResolution(state, entry, runtime);
        }
        return DecisionValidation.Ok;
    }
}
