// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EntryRummageQuestionCounter = "magic.entry-rummage.question";
    private const string EntryRummagePhasePrefix = "magic.entry-rummage.phase:";
    private enum EntryRummagePhase { Queued = 1, Discard = 2, DrawReplacement = 3 }
    private readonly Dictionary<long, EntryRummagePhase> _entryRummagePhases = new();

    internal void TrackEntryRummage(AbilityResolution resolution)
    {
        if (EntryRummageRecipe.Source(resolution.Ability) is not null)
            _entryRummagePhases.Add(resolution.Id.Value, EntryRummagePhase.Queued);
    }

    private void SweepEntryRummagePhases(MatchState state)
    {
        if (_entryRummagePhases.Count == 0) return;
        var live = state.Stack.Select(entry => entry.Resolution.Id.Value).ToHashSet();
        foreach (var id in _entryRummagePhases.Keys.Where(id => !live.Contains(id)).ToArray())
            _entryRummagePhases.Remove(id);
    }

    private static string EntryRummagePhaseKey(long id) => FormattableString.Invariant($"{EntryRummagePhasePrefix}{id}");

    private void CaptureEntryRummagePhases(MatchState state, IDictionary<string, long> counters)
    {
        SweepEntryRummagePhases(state);
        // The discard may already have happened even if the saved question and suspension are missing.
        foreach (var (id, phase) in _entryRummagePhases)
            counters[EntryRummagePhaseKey(id)] = (long)phase;
    }

    private static bool TryReadEntryRummagePhases(IReadOnlyDictionary<string, long> counters,
        out Dictionary<long, EntryRummagePhase> phases)
    {
        phases = new();
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(EntryRummagePhasePrefix, StringComparison.Ordinal)) continue;
            if (!long.TryParse(key.AsSpan(EntryRummagePhasePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || id <= 0 || key != EntryRummagePhaseKey(id)
                || value is not ((long)EntryRummagePhase.Queued or (long)EntryRummagePhase.Discard or (long)EntryRummagePhase.DrawReplacement)
                || !phases.TryAdd(id, (EntryRummagePhase)value)) return false;
        }
        return true;
    }

    private void RestoreEntryRummagePhases(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadEntryRummagePhases(counters, out var phases))
            throw new ArgumentException("Invalid entry discard-draw phases.", nameof(counters));
        _entryRummagePhases.Clear();
        foreach (var (id, phase) in phases) _entryRummagePhases.Add(id, phase);
    }

    private static bool InvalidEntryRummagePhase(out string? error)
    {
        error = "The Magic snapshot contains an invalid entry discard-draw phase.";
        return false;
    }

    private DecisionValidation ApplyEntryRummage(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = EntryRummageRequest.Validate(state, request, answer);
        if (!validation.Success) return validation;
        var entry = state.PopStack()!;
        state.RemovePendingDecision(request.Id);
        var selected = answer.SelectedOptionIds.SingleOrDefault();
        if (selected is not null)
        {
            var card = request.Options.Single(option => option.Id == selected).Card!.Value;
            runtime.MoveCard(card, ZoneId.Of(ZoneKind.Graveyard, request.Player));
        }
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (selected is not null)
            ExecuteResolutionEffects(entry.Resolution.Ability.Effects.Skip(1), new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private bool ValidEntryRummageSnapshot(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotDecision question,
        AbilityInstanceId resolution, PlayerId controller, long marker)
    {
        if (marker <= 0 || question.Id != marker || question.Id >= state.NextDecisionId
            || question.Player != controller || question.AbilityId != EntryRummageRequest.Key(resolution)
            || question.Kind != nameof(DecisionKind.ChooseCard) || question.Prompt != EntryRummageRequest.Prompt
            || question.MinSelections != 0 || question.MaxSelections != 1 || question.RequiresOrdering || question.TapOnArrival
            || question.MoveToZone != ZoneId.Of(ZoneKind.Graveyard, controller) || question.OptionsJson is null
            || state.PendingDecisions.Count != 1 || state.PendingPayments.Count != 0
            || !state.Players.Any(player => player.Id == controller.Value && !player.HasLost)) return false;
        var hand = ZoneId.Of(ZoneKind.Hand, controller);
        var zones = state.Zones.Where(zone => new ZoneId(zone.Kind, zone.Owner, zone.Slot) == hand).Take(2).ToArray();
        if (zones is not [{ Order: { Count: > 0 } order }] || order.Distinct().Count() != order.Count
            || JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson) is not { } options || options.Length != order.Count) return false;
        var cards = state.Cards.Where(card => card.Zone == hand && card.Owner == controller && !card.IsToken).ToDictionary(card => card.Id);
        for (var i = 0; i < order.Count; i++)
            if (!cards.TryGetValue(order[i], out var card) || _pool.Find(card.DefinitionId) is not { } definition
                || options[i] != EntryRummageRequest.Option(new CardInstanceId(card.Id), definition.Name)) return false;
        return true;
    }
}
