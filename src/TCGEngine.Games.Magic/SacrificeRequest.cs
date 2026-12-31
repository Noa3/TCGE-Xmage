// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Completes the existing single-permanent sacrifice component through normal zone movement.</summary>
public static class SacrificeRequest
{
    public static bool IsSacrifice(DecisionRequest request) => request.AbilityId?.StartsWith("sacrifice:", StringComparison.Ordinal) == true;

    public static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        // One permanent, or exactly N of them when an effect makes the player sacrifice several at once.
        if (request.Kind != DecisionKind.ChooseCard || request.MinSelections < 1 || request.MinSelections != request.MaxSelections
            || request.RequiresOrdering || answer.SelectedOptionIds.Count != request.MinSelections
            || answer.SelectedOptionIds.Distinct(StringComparer.Ordinal).Count() != answer.SelectedOptionIds.Count)
            return DecisionValidation.Fail("The sacrifice request has an unsupported selection shape.");
        foreach (var selected in answer.SelectedOptionIds)
        {
            var matches = request.Options.Where(option => option.Id == selected).Take(2).ToArray();
            if (matches.Length != 1 || matches[0].Card is not { } id || state.Cards.TryGet(id) is not { } card
                || card.Zone.Kind != ZoneKind.Battlefield || !state.Zone(ZoneId.Battlefield).Order.Contains(id)
                || card.Controller != request.Player || !card.Owner.IsValid || !state.Players.Any(player => player.Id == card.Owner))
                return DecisionValidation.Fail("The offered permanent is no longer controlled by the sacrificing player.");
        }
        return DecisionValidation.Ok;
    }

    public static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        var chosen = answer.SelectedOptionIds
            .Select(selected => request.Options.Single(option => option.Id == selected).Card!.Value).ToArray();
        // CR 701.21a/400.3: sacrifice is not destruction and goes to the owner's graveyard.
        if (chosen.Length == 1) Sacrifices.One(runtime, chosen[0]);
        else Sacrifices.Together(runtime, chosen);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
