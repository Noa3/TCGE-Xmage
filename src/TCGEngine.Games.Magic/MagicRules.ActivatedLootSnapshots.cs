// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string ActivatedLootDecisionCounter = "magic.activated-loot.decision";
    private const string ActivatedLootPhasePrefix = "magic.activated-loot.phase:";
    private enum ActivatedLootPhase { Queued = 1, DrawReplacement = 2, Discard = 3 }
    private readonly Dictionary<long, ActivatedLootPhase> _activatedLootPhases = new();

    private static bool IsActivatedLoot(StackEntry entry) =>
        entry.Kind == StackItemKind.ActivatedAbility && IsActivatedLootProgram(entry.Resolution.Ability);

    private static bool IsActivatedLootProgram(ICardAbility ability) =>
        IsCommanderActivatedDrawDiscardProgram(ability) || IsTargetedActivatedDrawDiscardProgram(ability);

    private static bool HasSavedActivatedLootSource(MatchSnapshot.SnapshotState state, long source, int owner)
    {
        var cards = state.Cards.Where(card => card.Id == source).Take(2).ToArray();
        var placements = state.Zones.SelectMany(zone => zone.Order.Where(id => id == source)
            .Select(_ => new ZoneId(zone.Kind, zone.Owner, zone.Slot))).Take(2).ToArray();
        // All registered programs here are physical printings. Ordinary zone changes leave a
        // card and its placement; 800.4a removal leaves neither and requires the recorded owner.
        return state.Players.Any(player => player.Id == owner && player.HasLost)
            ? cards.Length == 0 && placements.Length == 0
            : cards is [var card] && card.Owner.Value == owner && placements is [var zone] && card.Zone == zone;
    }

    private void TrackActivatedLoot(AbilityResolution resolution)
    {
        if (IsActivatedLootProgram(resolution.Ability))
            _activatedLootPhases.Add(resolution.Id.Value, ActivatedLootPhase.Queued);
    }

    private void SuspendActivatedLoot(StackEntry entry, DecisionId question, ActivatedLootPhase phase)
    {
        _activatedLootPhases[entry.Resolution.Id.Value] = phase;
        entry.Resolution.SuspendForDecision(question);
    }

    private void SweepActivatedLootPhases(MatchState state)
    {
        if (_activatedLootPhases.Count == 0) return;
        var live = state.Stack.Select(entry => entry.Resolution.Id.Value).ToHashSet();
        foreach (var id in _activatedLootPhases.Keys.Where(id => !live.Contains(id)).ToArray())
            _activatedLootPhases.Remove(id);
    }

    private static string ActivatedLootPhaseKey(long id) => FormattableString.Invariant($"{ActivatedLootPhasePrefix}{id}");

    private void CaptureActivatedLootDecision(MatchState state, IDictionary<string, long> counters)
    {
        SweepActivatedLootPhases(state);
        // A missing question and suspension must not turn an in-flight effect back into a queued activation.
        foreach (var (id, phase) in _activatedLootPhases)
            counters[ActivatedLootPhaseKey(id)] = (long)phase;
        if (state.Stack.LastOrDefault() is { } top && IsActivatedLoot(top)
            && top.Resolution.SuspendedDecision is { } question)
            counters[ActivatedLootDecisionCounter] = question.Value;
    }

    private static bool TryReadActivatedLootPhases(IReadOnlyDictionary<string, long> counters,
        out Dictionary<long, ActivatedLootPhase> phases)
    {
        phases = new();
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(ActivatedLootPhasePrefix, StringComparison.Ordinal)) continue;
            if (!long.TryParse(key.AsSpan(ActivatedLootPhasePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || id <= 0 || key != ActivatedLootPhaseKey(id)
                || value is not ((long)ActivatedLootPhase.Queued or (long)ActivatedLootPhase.DrawReplacement or (long)ActivatedLootPhase.Discard)
                || !phases.TryAdd(id, (ActivatedLootPhase)value)) return false;
        }
        return true;
    }

    private void RestoreActivatedLootPhases(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadActivatedLootPhases(counters, out var phases))
            throw new ArgumentException("Invalid activated draw-discard phases.", nameof(counters));
        _activatedLootPhases.Clear();
        foreach (var (id, phase) in phases) _activatedLootPhases.Add(id, phase);
    }

    private bool TryValidateActivatedLootSnapshot(MatchSnapshot.SnapshotState state,
        IReadOnlyDictionary<long, CommanderAbilityDrawSource> drawSources, out string? error)
    {
        if (HasValidSavedActivatedLoot(state, drawSources)) { error = null; return true; }
        error = "The snapshot contains an invalid suspended activated draw-discard decision.";
        return false;
    }

    private bool HasValidSavedActivatedLoot(MatchSnapshot.SnapshotState state,
        IReadOnlyDictionary<long, CommanderAbilityDrawSource> drawSources)
    {
        var expected = state.ModuleCounters.GetValueOrDefault(ActivatedLootDecisionCounter);
        if (expected < 0 || !TryReadActivatedLootPhases(state.ModuleCounters, out var phases)) return false;
        var top = state.Stack.LastOrDefault();
        var matched = false;
        try
        {
            foreach (var saved in state.Stack.Where(item => item.Kind == StackItemKind.ActivatedAbility))
            {
                if (ParseCardAbility(saved.AbilityJson) is not ActivatedAbility ability || !IsActivatedLootProgram(ability)) continue;
                // The ability can outlive its source, including after its owner leaves. If the card
                // is still present (in any zone), its printing must actually grant this program.
                if (state.Cards.Any(card => card.Id == saved.SourceCard
                    && (_pool.Find(card.DefinitionId) is not { } definition
                        || !_pool.GetAbilities(definition).Contains(ability, ReferenceEqualityComparer.Instance)))) return false;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is null || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard
                    || plain.Controller != saved.Controller || !phases.Remove(saved.Ability, out var phase)
                    || plain.ChosenModes is not { Count: 0 } || plain.Targets is not { Count: 0 }
                    || plain.StackTargets is not { Count: 0 }
                    || (IsTargetedActivatedDrawDiscardProgram(ability)
                        ? plain.PlayerTargets is not [var recipient] || !state.Players.Any(player => player.Id == recipient.Value)
                        : plain.PlayerTargets is not { Count: 0 })) return false;
                var discardKey = FormattableString.Invariant($"discard:{saved.Ability}");
                var replacementKey = FormattableString.Invariant($"{CommanderDrawReplacementPrefix}{saved.Ability}:");
                var related = state.PendingDecisions.Where(question => question.AbilityId == discardKey
                    || question.AbilityId?.StartsWith(replacementKey, StringComparison.Ordinal) == true).ToArray();
                if (plain.SuspendedDecisionId is not { } id)
                {
                    if (phase != ActivatedLootPhase.Queued || related.Length != 0) return false;
                    continue;
                }
                if (matched || id <= 0 || expected != id || saved != top || saved.Countered
                    || related is not [var question] || question.Id != id || question.OptionsJson is null
                    || !state.Players.Any(player => player.Id == question.Player.Value && !player.HasLost)
                    || !Enum.TryParse<DecisionKind>(question.Kind, out var kind)
                    || (phase, kind) is not ((ActivatedLootPhase.DrawReplacement, DecisionKind.YesNo)
                        or (ActivatedLootPhase.Discard, DecisionKind.ChooseCard)))
                    return false;
                var options = JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson);
                if (options is null || options.Any(option => option is null)) return false;
                var request = new DecisionRequest(new DecisionId(id), question.Player, kind, question.Prompt,
                    options, question.MinSelections, question.MaxSelections, question.AbilityId)
                {
                    MoveToZone = question.MoveToZone, RequiresOrdering = question.RequiresOrdering, TapOnArrival = question.TapOnArrival,
                };
                var resolution = new AbilityResolution(plain.Id, ability, plain.Source, plain.Controller,
                    plain.Targets, plain.ChosenModes, plain.StackTargets, plain.PlayerTargets);
                resolution.SuspendForDecision(request.Id);
                var entry = new StackEntry(new StackItemId(saved.Id), plain.Source, plain.Id, saved.Description,
                    plain.Controller, resolution, saved.Kind);
                matched = IsCommanderDrawDiscardContinuation(entry, request)
                    && HasTargetedDiscardSnapshotOptions(state, request, ((DiscardEffect)ability.Effects[1]).Count)
                    || Commander is not null && request.Kind == DecisionKind.YesNo && request.Prompt == CommanderHandReplacementPrompt
                    && request.MinSelections == 1 && request.MaxSelections == 1 && request.MoveToZone is null
                    && !request.RequiresOrdering && !request.TapOnArrival
                    && TryReadCommanderDrawReplacement(entry, request, out var card, out var move, out var owner, out _, out _)
                    && drawSources.TryGetValue(saved.Ability, out var source) && source.Owner == owner.Value
                    && HasSavedCommanderDrawLibraryObject(state, request.Player, card, move)
                    && options.SequenceEqual(CommanderDrawReplacementOptions(card));
                if (!matched) return false;
            }
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return false;
        }
        return phases.Count == 0 && matched == (expected > 0);
    }
}
