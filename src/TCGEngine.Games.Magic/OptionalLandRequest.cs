// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Snapshot-local validation and completion of the flat optional land choice.</summary>
internal static class OptionalLandRequest
{
    internal static bool IsLand(DecisionRequest request) => IsTerrainPlacement(request.AbilityId)
        || request.AbilityId?.StartsWith(OptionalLandFromHandEffect.AnyLandKeyPrefix, StringComparison.Ordinal) == true;
    internal static bool IsTerrainPlacement(string? key) =>
        key?.StartsWith(OptionalLandFromHandEffect.BasicTappedKeyPrefix, StringComparison.Ordinal) == true;
    internal static StackEntry? EntryFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Kind: StackItemKind.ActivatedAbility, Countered: false }
            && entry.Controller == request.Player && request.AbilityId == OptionalLandFromHandEffect.KeyFor(entry.Resolution)
            && state.TryGetPlayer(request.Player, out var player) && !player.HasLost
            && entry.Resolution.Ability is ActivatedAbility { IsManaAbility: false }
            && entry.Resolution.Ability.Effects is [OptionalLandFromHandEffect effect]
            && entry.Resolution.Ability.Targets.Count == 0 && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0
            && (!effect.BasicTapped || entry.Resolution.SuspendedDecision == request.Id && entry.Resolution.Source == entry.SourceCard
                && entry.Resolution.Controller == request.Player && entry.Resolution.PlayerTargets.Count == 0
                && entry.Resolution.ChosenModes.Count == 0 && TerrainGeneratorRecipe.IsPlacement(entry.Resolution.Ability)
                && (state.Cards.TryGet(entry.SourceCard) is not { } source
                    || TerrainGeneratorRecipe.MatchesSource(state.Cards.GetDefinition(source.Id), entry.Resolution.Ability)))
                ? entry : null;
    }
    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var general = DecisionValidator.Validate(request, answer);
        if (!general.Success) return general;
        if (EntryFor(state, request)?.Resolution.Ability.Effects is not [OptionalLandFromHandEffect effect]
            || request.Kind != DecisionKind.ChooseCard
            || request.MinSelections != 0 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone != (effect.BasicTapped ? ZoneId.Battlefield : (ZoneId?)null)
            || request.TapOnArrival != effect.BasicTapped || (effect.BasicTapped && request.Prompt != effect.Prompt)
            || !request.Options.SequenceEqual(effect.OptionsFor(state, request.Player)))
            return DecisionValidation.Fail("The resolving optional land choice or its hand cards are no longer available.");
        return DecisionValidation.Ok;
    }
    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        if (answer.SelectedOptionIds.Count == 1)
        {
            var id = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
            if (request.TapOnArrival) runtime.MoveCardToBattlefieldTapped(id);
            else runtime.MoveCard(id, ZoneId.Battlefield);
        }
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
