// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static bool IsTerminalTargetPlayerDiscardSpell(StackItemKind kind, ICardAbility? ability) =>
        kind == StackItemKind.Spell && ability is { Effects: [DiscardEffect { Whom: "target player", Count: 2 or 3 }],
            Targets: [PlayerTargetSpec] };

    private static bool IsTimedTargetPlayerDiscard(StackEntry entry) => entry.Kind == StackItemKind.ActivatedAbility
        && (PublicTimedActivationRecipe.IsMonger(entry.Resolution.Ability) || PublicTimedActivationRecipe.IsScepter(entry.Resolution.Ability));

    private static bool IsTargetPlayerDiscardContinuation(StackEntry entry, DecisionRequest request) =>
        !entry.Countered && (IsTerminalTargetPlayerDiscardSpell(entry.Kind, entry.Resolution.Ability)
            || entry.Kind == StackItemKind.TriggeredAbility && OpponentDiscardEntryRecipe.Source(entry.Resolution.Ability) is not null
            || IsTimedTargetPlayerDiscard(entry))
        && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0
        && entry.Resolution.PlayerTargets is [var recipient] && recipient == request.Player
        && (!PublicTimedActivationRecipe.IsScepter(entry.Resolution.Ability) || entry.Resolution.SuspendedDecision == request.Id)
        && request.AbilityId == $"discard:{entry.Resolution.Id.Value}"
        && request.Kind == DecisionKind.ChooseCard
        && request.MoveToZone == ZoneId.Of(ZoneKind.Graveyard, recipient);

    private bool RetireTerminalTimedDiscard(MatchState state)
    {
        if (state.Stack.LastOrDefault() is not { } entry || !IsTimedTargetPlayerDiscard(entry)
            || state.PendingDecisions.FirstOrDefault(request => IsTargetPlayerDiscardContinuation(entry, request)) is not { } choice
            || !IsMatchConcluded(state)) return false;

        // The game ended while the activation was resolving. Neither seat answers and the ability
        // does not resolve. The physical source is independent and follows normal departure rules.
        state.RemovePendingDecision(choice.Id);
        state.RemoveFromStack(entry.Id);
        _counterSources.Remove(CounterSourceStackKey(entry.Resolution.Id));
        return true;
    }

    private const string ScepterDiscardPrefix = "magic.scepter-discard:";
    private static string ScepterDiscardKey(long resolutionId, PlayerId target) =>
        FormattableString.Invariant($"{ScepterDiscardPrefix}{resolutionId}:{target.Value}");

    private static void CaptureScepterDiscards(MatchState state, IDictionary<string, long> counters)
    {
        // Keep the announced target and phase independently of the editable decision and resolution payloads.
        foreach (var entry in state.Stack)
            if (PublicTimedActivationRecipe.IsScepter(entry.Resolution.Ability) && entry.Resolution.PlayerTargets is [var target])
                counters.Add(ScepterDiscardKey(entry.Resolution.Id.Value, target), entry.Resolution.SuspendedDecision?.Value ?? 0);
    }

    private bool TryValidateScepterDiscards(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        if (ValidSavedScepterDiscards(state)) return true;
        error = "The Magic snapshot contains an invalid Disrupting Scepter activation or discard continuation.";
        return false;
    }

    private bool ValidSavedScepterDiscards(MatchSnapshot.SnapshotState state)
    {
        var bindings = state.ModuleCounters.Keys.Where(key => key.StartsWith(ScepterDiscardPrefix, StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        try
        {
            foreach (var entry in state.Stack)
            {
                if (PublicTimedActivationRecipe.ScepterSource(ParseCardAbility(entry.AbilityJson)) is not { } printing) continue;
                if (state.Cards.Any(card => card.Id == entry.SourceCard && card.DefinitionId != printing)) return false;
                // Stack preflight already checked the kind, identities and target shape.
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (plain?.PlayerTargets is not [var target]) return false;
                var key = ScepterDiscardKey(entry.Ability, target);
                if (!bindings.Remove(key) || state.ModuleCounters[key] != (plain.SuspendedDecisionId ?? 0)
                    || state.Stack.Count(other => other.Id == entry.Id || other.Ability == entry.Ability) != 1
                    || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)) return false;

                if (plain.SuspendedDecisionId is not { } decision)
                {
                    if (state.PendingDecisions.Any(request => request.AbilityId == $"discard:{entry.Ability}")) return false;
                    continue;
                }

                if (decision <= 0 || decision >= state.NextDecisionId || entry.Countered || state.PendingPayments.Count != 0
                    || state.Stack.LastOrDefault()?.Id != entry.Id
                    || state.PendingDecisions is not [var question] || question.Id != decision || question.AbilityId != $"discard:{entry.Ability}"
                    || !IsValidSingleTargetDiscardChoice(state, question, target)) return false;
                var survivors = state.Players.Where(player => !player.HasLost).Select(player => new PlayerId(player.Id)).ToArray();
                if (MatchResolver.Resolve(state.Players.Count, survivors, Seating, Teams).Concluded) return false;
            }
        }
        catch (JsonException) { return false; }
        return bindings.Count == 0;
    }

    private bool IsValidOpponentDiscardEntryChoice(MatchSnapshot.SnapshotState state, long stackId, long resolutionId, PlayerId recipient)
    {
        var requests = state.PendingDecisions.Where(request => request.AbilityId == $"discard:{resolutionId}").ToArray();
        return requests.Length == 0 || state.Stack.LastOrDefault()?.Id == stackId && requests is [var question]
            && IsValidSingleTargetDiscardChoice(state, question, recipient);
    }

    private bool IsValidSingleTargetDiscardChoice(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotDecision question, PlayerId recipient)
    {
        if (question.Player != recipient || question.Kind != nameof(DecisionKind.ChooseCard)
            || question.MinSelections != 1 || question.MaxSelections != 1 || question.RequiresOrdering || question.TapOnArrival
            || question.MoveToZone != ZoneId.Of(ZoneKind.Graveyard, recipient)
            || !state.Players.Any(player => player.Id == recipient.Value && !player.HasLost)
            || question.OptionsJson is null || JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson) is not { Length: > 0 } options)
            return false;

        var expected = state.Cards.Where(card => card.Zone == ZoneId.Of(ZoneKind.Hand, recipient)).Select(card =>
            new DecisionOption(card.Id.ToString(), _pool.Find(card.DefinitionId)?.Name ?? "?", new CardInstanceId(card.Id)));
        return options.OrderBy(option => option.Id, StringComparer.Ordinal)
            .SequenceEqual(expected.OrderBy(option => option.Id, StringComparer.Ordinal));
    }

    private void CompleteDepartedTargetPlayerDiscards(MatchState state, IEffectRuntime runtime)
    {
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return;
        foreach (var request in state.PendingDecisions.ToArray())
        {
            if (!IsTargetPlayerDiscardContinuation(entry, request)
                || !state.TryGetPlayer(request.Player, out var player) || !player.HasLost) continue;
            // CR 800.4a removed this player's hand. There is no remaining card selection to delegate
            // under CR 800.4g; finish this terminal instruction without an invented answer or move.
            state.RemovePendingDecision(request.Id);
            state.PopStack();
            CompleteResolution(state, entry, runtime);
            return;
        }
    }
}
