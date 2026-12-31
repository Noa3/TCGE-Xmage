// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EntryLandReturnDecisionCounter = "magic.entry-return-controlled-land.question";

    private void ReturnChosenLand(IEffectRuntime runtime, CardInstance land) =>
        runtime.MoveCard(land.Id, ZoneId.Of(ZoneKind.Hand, land.Owner));

    private DecisionValidation ApplyEntryLandReturn(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = EntryLandReturnChoice.Validate(state, request, answer);
        if (!validation.Success) return validation;
        var entry = EntryLandReturnChoice.EntryFor(state, request)!;
        var option = request.Options.Single(item => item.Id == answer.SelectedOptionIds[0]);
        var land = state.Cards.Get(option.Card!.Value);
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        ReturnChosenLand(runtime, land);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private bool TryValidateEntryLandReturnSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var bound = state.ModuleCounters.GetValueOrDefault(EntryLandReturnDecisionCounter);
        if (bound < 0 || state.PendingDecisions.Any(question => question is null))
            return InvalidLandReturnSnapshot(out error);
        var questions = state.PendingDecisions.Where(question => bound > 0 && question.Id == bound
            || question.AbilityId?.StartsWith(EntryLandReturnChoice.Prefix, StringComparison.Ordinal) == true
            || question.Prompt == EntryLandReturnChoice.Prompt).ToArray();
        try
        {
            var top = state.Stack.LastOrDefault();
            MatchSnapshot.SnapshotStackEntry? suspended = null;
            foreach (var saved in state.Stack)
            {
                if (ParseCardAbility(saved.AbilityJson) is not TriggeredAbility { Effects: [EntryLandReturnEffect] } ability) continue;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                var sources = state.Cards.Where(card => card.Id == saved.SourceCard).ToArray();
                if (saved.Kind != StackItemKind.TriggeredAbility || plain is null || plain.Id.Value <= 0
                    || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || plain.Targets is not { Count: 0 } || plain.StackTargets is not { Count: 0 } || plain.PlayerTargets is not { Count: 0 }
                    || sources.Length != 1 || _pool.Find(sources[0].DefinitionId) is not { } source
                    || !EntryBounceManaLandRecipe.Supports(source, ability)) return InvalidLandReturnSnapshot(out error);
                if (plain.SuspendedDecisionId is not { } decision) continue;
                if (!ReferenceEquals(saved, top) || saved.Countered || decision <= 0 || bound != decision)
                    return InvalidLandReturnSnapshot(out error);
                suspended = saved;
            }
            if (suspended is null) return bound == 0 && questions.Length == 0 || InvalidLandReturnSnapshot(out error);
            if (questions.Length != 1 || state.PendingDecisions.Count != 1) return InvalidLandReturnSnapshot(out error);
            var q = questions[0];
            if (q.Id != bound || q.Player != suspended.Controller || q.AbilityId != EntryLandReturnChoice.Prefix + suspended.Ability
                || q.Prompt != EntryLandReturnChoice.Prompt || q.Kind != DecisionKind.ChooseCard.ToString()
                || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering || q.TapOnArrival || q.MoveToZone is not null
                || q.OptionsJson is null || !state.Players.Any(player => player.Id == q.Player.Value && !player.HasLost))
                return InvalidLandReturnSnapshot(out error);
            var projected = EntryTargetProjection(state);
            var options = JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson);
            if (projected is null || options is not { Length: > 0 }
                || !options.SequenceEqual(EntryLandReturnChoice.Options(projected, q.Player))) return InvalidLandReturnSnapshot(out error);
        }
        catch (JsonException) { return InvalidLandReturnSnapshot(out error); }
        return true;
    }

    private static bool InvalidLandReturnSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an invalid land-return decision binding.";
        return false;
    }
}
