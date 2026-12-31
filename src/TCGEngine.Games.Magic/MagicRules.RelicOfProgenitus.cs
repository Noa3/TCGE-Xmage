// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string RelicChoiceCounter = "magic.relic-graveyard-exile.question";

    private static string? GraveyardChoiceOrRelicDefinitionId(ICardAbility ability) =>
        RelicOfProgenitusRecipe.DefinitionId(ability) ?? ScrabblingClawsRecipe.ChoiceDefinitionId(ability);

    private bool SupportsRegisteredGraveyardChoiceOrRelic(ICardAbility ability, string? physicalDefinitionId)
    {
        var id = GraveyardChoiceOrRelicDefinitionId(ability);
        return id is not null && (physicalDefinitionId is null || physicalDefinitionId == id)
            && _pool.Find(id) is { } definition
            && (RelicOfProgenitusRecipe.Accept(_pool, definition)
                && (RelicOfProgenitusRecipe.SupportsChoice(definition, ability) || RelicOfProgenitusRecipe.SupportsSweep(definition, ability))
                || ScrabblingClawsRecipe.Accept(_pool, definition) && ScrabblingClawsRecipe.SupportsChoice(definition, ability));
    }

    private bool TrySelectRelicGraveyardCard(MatchState state, DecisionRequest request, DecisionAnswer answer,
        out StackEntry entry, out CardInstanceId selected)
    {
        entry = state.Stack.LastOrDefault()!;
        selected = default;
        if (entry is null || !RelicGraveyardChoice.IsContinuation(entry, request)
            || !SupportsRegisteredGraveyardChoiceOrRelic(entry.Resolution.Ability, state.Cards.TryGet(entry.SourceCard)?.DefinitionId)
            || !state.TryGetPlayer(request.Player, out var chooser) || chooser.HasLost
            || !DecisionValidator.Validate(request, answer).Success) return false;
        var options = RelicGraveyardChoice.Options(state, request.Player);
        if (options.Length == 0 || !options.SequenceEqual(request.Options)) return false;
        var option = options.SingleOrDefault(o => o.Id == answer.SelectedOptionIds[0]);
        if (option?.Card is not { } card) return false;
        selected = card;
        return true;
    }

    private DecisionValidation ApplyRelicGraveyardChoice(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime)
    {
        if (!TrySelectRelicGraveyardCard(state, request, answer, out var entry, out var card))
            return DecisionValidation.Fail("The resolving Relic graveyard choice is no longer available.");
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        runtime.MoveCard(card, ZoneId.Of(ZoneKind.Exile, request.Player));
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private void CompleteDepartedRelicChoice(MatchState state, IEffectRuntime runtime)
    {
        var entry = state.Stack.LastOrDefault();
        if (entry is null || entry.Resolution.SuspendedDecision is not { } id
            || state.FindPendingDecision(id) is not { } request || !RelicGraveyardChoice.IsContinuation(entry, request)
            || !state.TryGetPlayer(request.Player, out var chooser) || !chooser.HasLost) return;
        // A departed participant's graveyard is gone. There is no card to move or answer to invent.
        state.RemovePendingDecision(id);
        state.PopStack();
        CompleteResolution(state, entry, runtime);
    }

    private static void CaptureRelicChoice(MatchState state, IDictionary<string, long> counters)
    {
        var top = state.Stack.LastOrDefault();
        if (top is not null && RelicGraveyardChoice.IsProgram(top.Resolution.Ability)
            && top.Resolution.SuspendedDecision is { } id) counters[RelicChoiceCounter] = id.Value;
    }

    private bool TryValidateRelicSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var bound = state.ModuleCounters.GetValueOrDefault(RelicChoiceCounter);
        if (bound < 0 || state.PendingDecisions.Any(q => q is null)) return InvalidRelicSnapshot(out error);
        var requests = state.PendingDecisions.Where(q => bound > 0 && q.Id == bound
            || RelicGraveyardChoice.IsChoice(q.AbilityId) || q.Prompt == RelicGraveyardChoice.Prompt).ToArray();
        var found = false;
        try
        {
            foreach (var saved in state.Stack)
            {
                var ability = ParseCardAbility(saved.AbilityJson);
                if (ability is null || GraveyardChoiceOrRelicDefinitionId(ability) is null) continue;
                var choice = RelicGraveyardChoice.IsProgram(ability);
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                var physical = state.Cards.SingleOrDefault(card => card.Id == saved.SourceCard);
                if (!SupportsRegisteredGraveyardChoiceOrRelic(ability, physical?.DefinitionId)
                    || saved.Kind != StackItemKind.ActivatedAbility || plain is null || plain.Id.Value <= 0
                    || plain.Id.Value != saved.Ability || plain.Source.Value <= 0 || plain.Source.Value != saved.SourceCard
                    || plain.Controller != saved.Controller || plain.Targets is not { Count: 0 } || plain.StackTargets is not { Count: 0 }
                    || plain.ChosenModes is not { Count: 0 } || plain.PlayerTargets is null || plain.PlayerTargets.Count != (choice ? 1 : 0)
                    || plain.PlayerTargets.Any(p => !state.Players.Any(seat => seat.Id == p.Value))
                    || !state.Players.Any(p => p.Id == saved.Controller.Value && (!p.HasLost || choice && plain.SuspendedDecisionId is not null)))
                    return InvalidRelicSnapshot(out error);
                if (plain.SuspendedDecisionId is null) continue;
                if (!choice || !ReferenceEquals(saved, state.Stack.LastOrDefault()) || saved.Countered
                    || bound <= 0 || plain.SuspendedDecisionId != bound || state.NextDecisionId <= bound
                    || requests is not [var q] || state.PendingDecisions.Count != 1 || q.Id != bound
                    || q.Player != plain.PlayerTargets[0] || !state.Players.Any(p => p.Id == q.Player.Value && !p.HasLost)
                    || q.Kind != nameof(DecisionKind.ChooseCard) || q.Prompt != RelicGraveyardChoice.Prompt
                    || q.AbilityId != RelicGraveyardChoice.Key(plain.Id) || q.MinSelections != 1 || q.MaxSelections != 1
                    || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival || q.OptionsJson is null)
                    return InvalidRelicSnapshot(out error);
                var graveyard = ZoneId.Of(ZoneKind.Graveyard, q.Player);
                var zone = state.Zones.SingleOrDefault(z => z.Kind == graveyard.Kind && z.Owner == graveyard.Owner && z.Slot == graveyard.Slot);
                if (zone is null || zone.Order.Count == 0 || zone.Order.Distinct().Count() != zone.Order.Count
                    || JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { Length: > 0 } options)
                    return InvalidRelicSnapshot(out error);
                var cards = state.Cards.Where(card => card.Owner == q.Player && card.Zone == graveyard && !card.IsToken)
                    .ToDictionary(card => card.Id);
                var expected = new List<DecisionOption>();
                foreach (var id in zone.Order)
                {
                    if (!cards.TryGetValue(id, out var card) || _pool.Find(card.DefinitionId) is not { } definition)
                        return InvalidRelicSnapshot(out error);
                    expected.Add(RelicGraveyardChoice.Option(new CardInstanceId(id), definition.Name));
                }
                if (cards.Count != expected.Count || !options.SequenceEqual(expected)) return InvalidRelicSnapshot(out error);
                found = true;
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
        { return InvalidRelicSnapshot(out error); }
        return (found || bound == 0 && requests.Length == 0) || InvalidRelicSnapshot(out error);
    }

    private static bool InvalidRelicSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an invalid Relic graveyard choice binding.";
        return false;
    }
}
