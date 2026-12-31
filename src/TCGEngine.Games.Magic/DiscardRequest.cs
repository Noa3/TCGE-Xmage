// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Validates and completes the existing self-discard decision without choosing for the player.</summary>
public static class DiscardRequest
{
    public static bool IsDiscard(DecisionRequest request) =>
        request.AbilityId?.StartsWith("discard:", StringComparison.Ordinal) == true;

    public static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var hand = ZoneId.Of(ZoneKind.Hand, request.Player);
        if (request.Kind != DecisionKind.ChooseCard || request.MinSelections < 1
            || request.MinSelections != request.MaxSelections || request.RequiresOrdering
            || request.MoveToZone != ZoneId.Of(ZoneKind.Graveyard, request.Player)
            || !state.Players.Any(player => player.Id == request.Player))
            return DecisionValidation.Fail("The discard request has an unsupported selection shape.");
        var selected = new HashSet<CardInstanceId>();
        foreach (var optionId in answer.SelectedOptionIds)
        {
            var matches = request.Options.Where(option => option.Id == optionId).Take(2).ToArray();
            if (matches.Length != 1 || matches[0].Card is not { } id || !selected.Add(id)
                || state.Cards.TryGet(id) is not { } card || card.Owner != request.Player
                || card.Zone != hand || !state.Zone(hand).Order.Contains(id))
                return DecisionValidation.Fail("The offered discard is no longer in the player's hand.");
        }
        return DecisionValidation.Ok;
    }

    public static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        // Validate the entire selection before the first move; discard is not destruction.
        foreach (var optionId in answer.SelectedOptionIds)
        {
            var id = request.Options.Single(option => option.Id == optionId).Card!.Value;
            runtime.MoveCard(id, ZoneId.Of(ZoneKind.Graveyard, state.Cards.Get(id).Owner));
        }
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
