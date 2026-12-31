// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EntryLootPhasePrefix = "magic.entry-loot.phase:";
    private enum EntryLootPhase { Queued = 1, DrawReplacement = 2, Discard = 3 }
    private readonly Dictionary<long, EntryLootPhase> _entryLootPhases = new();

    internal void TrackEntryLoot(AbilityResolution resolution)
    {
        if (EntryLootRecipe.Source(resolution.Ability) is not null)
            _entryLootPhases.Add(resolution.Id.Value, EntryLootPhase.Queued);
    }

    private void SuspendEntryLoot(StackEntry entry, DecisionId question, EntryLootPhase phase)
    {
        _entryLootPhases[entry.Resolution.Id.Value] = phase;
        entry.Resolution.SuspendForDecision(question);
    }

    private void SweepEntryLootPhases(MatchState state)
    {
        if (_entryLootPhases.Count == 0) return;
        var live = state.Stack.Select(entry => entry.Resolution.Id.Value).ToHashSet();
        foreach (var id in _entryLootPhases.Keys.Where(id => !live.Contains(id)).ToArray())
            _entryLootPhases.Remove(id);
    }

    private static string EntryLootPhaseKey(long id) => FormattableString.Invariant($"{EntryLootPhasePrefix}{id}");

    private void CaptureEntryLootPhases(MatchState state, IDictionary<string, long> counters)
    {
        SweepEntryLootPhases(state);
        // An in-flight trigger must not become queued if its question, marker and suspension are missing.
        foreach (var (id, phase) in _entryLootPhases)
            counters[EntryLootPhaseKey(id)] = (long)phase;
    }

    private static bool TryReadEntryLootPhases(IReadOnlyDictionary<string, long> counters, out Dictionary<long, EntryLootPhase> phases)
    {
        phases = new();
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(EntryLootPhasePrefix, StringComparison.Ordinal)) continue;
            if (!long.TryParse(key.AsSpan(EntryLootPhasePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || id <= 0 || key != EntryLootPhaseKey(id)
                || value is not ((long)EntryLootPhase.Queued or (long)EntryLootPhase.DrawReplacement or (long)EntryLootPhase.Discard)
                || !phases.TryAdd(id, (EntryLootPhase)value)) return false;
        }
        return true;
    }

    private void RestoreEntryLootPhases(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadEntryLootPhases(counters, out var phases))
            throw new ArgumentException("Invalid entry draw-discard phases.", nameof(counters));
        _entryLootPhases.Clear();
        foreach (var (id, phase) in phases) _entryLootPhases.Add(id, phase);
    }

    private static bool InvalidEntryLootPhase(out string? error)
    {
        error = "The Magic snapshot contains an invalid entry draw-discard phase.";
        return false;
    }
}