// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool TryValidateTerrainPlacementSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var top = state.Stack.LastOrDefault();
        long? boundQuestion = null;
        try
        {
            foreach (var saved in state.Stack)
            {
                if (ParseCardAbility(saved.AbilityJson) is not { Effects: [OptionalLandFromHandEffect { BasicTapped: true }] } ability)
                    continue;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                var sources = state.Cards.Where(card => card.Id == saved.SourceCard).ToArray();
                if (saved.Kind != StackItemKind.ActivatedAbility || saved.SourceCard <= 0 || plain is null
                    || plain.Id.Value <= 0 || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard
                    || plain.Controller != saved.Controller || plain.Targets is not { Count: 0 }
                    || plain.StackTargets is not { Count: 0 } || plain.PlayerTargets is not { Count: 0 }
                    || plain.ChosenModes is not { Count: 0 } || !TerrainGeneratorRecipe.IsPlacement(ability)
                    || sources.Length > 1 || sources.Length == 1 && (_pool.Find(sources[0].DefinitionId) is not { } source
                        || !TerrainGeneratorRecipe.Accept(_pool, source) || !TerrainGeneratorRecipe.MatchesSource(source, ability)))
                    return InvalidTerrainPlacementSnapshot(out error);
                if (plain.SuspendedDecisionId is not { } decision) continue;
                if (!ReferenceEquals(saved, top) || saved.Countered || decision <= 0)
                    return InvalidTerrainPlacementSnapshot(out error);
                boundQuestion = decision;
            }
            var questions = state.PendingDecisions.Where(question => question.Id == boundQuestion || OptionalLandRequest.IsTerrainPlacement(question.AbilityId)
                || question.Prompt == OptionalLandFromHandEffect.BasicTappedPrompt).ToArray();
            if (questions.Length == 0 && boundQuestion is null) return true;
            if (questions.Length != 1 || state.PendingDecisions.Count != 1 || top is null || boundQuestion is null)
                return InvalidTerrainPlacementSnapshot(out error);
            var question = questions[0];
            if (question.Id != boundQuestion || question.Player != top.Controller
                || question.AbilityId != OptionalLandFromHandEffect.BasicTappedKeyPrefix + top.Ability
                || question.Kind != DecisionKind.ChooseCard.ToString()
                || question.Prompt != OptionalLandFromHandEffect.BasicTappedPrompt || question.MinSelections != 0
                || question.MaxSelections != 1 || question.RequiresOrdering || question.MoveToZone != ZoneId.Battlefield
                || !question.TapOnArrival || question.OptionsJson is null
                || !state.Players.Any(player => player.Id == question.Player.Value && !player.HasLost))
                return InvalidTerrainPlacementSnapshot(out error);
            var hands = state.Zones.Where(zone => zone.Kind == ZoneKind.Hand && zone.Owner == question.Player && zone.Slot == 0).ToArray();
            var projected = EntryTargetProjection(state);
            if (hands.Length != 1 || projected is null || hands[0].Order.Distinct().Count() != hands[0].Order.Count
                || ParseCardAbility(top.AbilityJson)?.Effects is not [OptionalLandFromHandEffect effect])
                return InvalidTerrainPlacementSnapshot(out error);
            var expected = effect.OptionsFor(projected, question.Player, hands[0].Order.Select(id => new CardInstanceId(id)));
            var actual = JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson);
            if (expected.Length == 0 || actual is null || !expected.SequenceEqual(actual))
                return InvalidTerrainPlacementSnapshot(out error);
        }
        catch (JsonException) { return InvalidTerrainPlacementSnapshot(out error); }
        return true;
    }

    private static bool InvalidTerrainPlacementSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an invalid Terrain Generator placement binding.";
        return false;
    }
}
