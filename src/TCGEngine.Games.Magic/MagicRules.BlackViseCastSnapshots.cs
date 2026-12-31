// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string BlackViseCastQuestionCounter = "magic.black-vise.cast-question";
    private const string BlackViseCastPaymentCounter = "magic.black-vise.cast-payment";

    private void CaptureBlackViseCastSnapshot(MatchState state, IDictionary<string, long> counters)
    {
        if (state.Stack.LastOrDefault() is not { Resolution.SuspendedDecision: { } id } entry
            || state.FindPendingDecision(id) is not { } request || !MatchesBlackViseEntryRequest(entry, request)
            || BlackViseEntrySource(state, entry) is null) return;

        // Capture the suspension independently of the editable request and resolution rows.
        counters[BlackViseCastQuestionCounter] = id.Value;
        CaptureFixedSpellPayment(entry, counters, BlackViseCastPaymentCounter);
    }

    private bool TryValidateBlackViseCastSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var hasQuestion = state.ModuleCounters.TryGetValue(BlackViseCastQuestionCounter, out var question);
        var hasPayment = state.ModuleCounters.TryGetValue(BlackViseCastPaymentCounter, out var payment);
        var requests = state.PendingDecisions.Where(request => IsBlackViseEntry(request.AbilityId)).ToArray();
        if (!hasQuestion && !hasPayment && requests.Length == 0) return true;

        error = "The Magic snapshot contains an invalid Black Vise cast-entry choice.";
        try
        {
            if (!hasQuestion || !hasPayment || payment != 0 || question <= 0 || question >= state.NextDecisionId
                || state.PendingDecisions.Count != 1 || requests is not [var request]
                || state.Stack.LastOrDefault() is not { Id: > 0, Kind: StackItemKind.Spell, Countered: false } entry
                || state.Stack.Count(other => other.Id == entry.Id || other.Ability == entry.Ability) != 1
                || state.Cards.Where(card => card.Id == entry.SourceCard).ToArray() is not [var source]
                || source.IsToken || source.IsFaceDown || source.Controller != entry.Controller
                || source.TurnBound is null || source.TurnBound.Any(effect => effect?.Kind == BlackViseRecipe.ChoiceKind)
                || !SavedPhysicalSpellPlacementMatches(state, source)
                || _pool.Find(source.DefinitionId) is not { } definition || !BlackViseRecipe.Matches(definition)
                || ParseCardAbility(entry.AbilityJson) is not ActivatedAbility ability
                || ability.Id != _pool.AsSpellAbility(definition).Id || ability.Text != definition.OracleText
                || ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default) is not
                    { Id.Value: > 0, Source.Value: > 0, ChosenModes.Count: 0, EventController: null, TriggerObject: null } run
                || run.Id.Value != entry.Ability || run.Source.Value != source.Id || run.Controller != entry.Controller
                || !VariableEntryCreatureRecipe.HasNoTargets(run.Targets, run.StackTargets, run.PlayerTargets)
                || run.SuspendedDecisionId != question || !HasValidFixedSpellPayment(state, entry, definition, BlackViseCastPaymentCounter)
                || request.Id != question || request.Player != entry.Controller || request.AbilityId != BlackViseEntryKey(entry.Id)
                || request.Kind != nameof(DecisionKind.ChooseOne) || request.Prompt != BlackViseRecipe.EntryPrompt
                || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
                || request.MoveToZone is not null || request.TapOnArrival
                || state.Players.Count(player => player.Id == source.Owner.Value && !player.HasLost) != 1
                || state.Players.Count(player => player.Id == entry.Controller.Value && !player.HasLost) != 1
                || !state.TurnOrder.Contains(entry.Controller.Value)
                || !SavedBlackViseOpponentOptionsMatch(state, request)) return false;
        }
        catch (JsonException) { return false; }
        error = null;
        return true;
    }

    private bool SavedBlackViseOpponentOptionsMatch(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotDecision request)
    {
        var team = Teams.FirstOrDefault(group => group.Contains(request.Player));
        if (Teams.Count != 0 && team is null) return false;
        var options = state.Players.Where(player => !player.HasLost && player.Id != request.Player.Value
                && (team is null || !team.Contains(new PlayerId(player.Id))))
            .Select(player => new DecisionOption(new PlayerId(player.Id).ToString(), player.DisplayName)).ToArray();
        return options.Length > 0 && request.OptionsJson is not null
            && JsonSerializer.Deserialize<DecisionOption[]>(request.OptionsJson) is { } saved && saved.SequenceEqual(options);
    }
}
