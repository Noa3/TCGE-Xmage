// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string DiskActivationPrefix = "magic.disk-sweep:";
    private readonly Dictionary<AbilityInstanceId, DiskActivation> _diskActivations = new();

    private sealed record DiskActivation(CardInstanceId Source, PlayerId Owner, PlayerId Activator, string Definition, bool Swept = false)
    {
        internal string Key(AbilityInstanceId id) => FormattableString.Invariant($"{DiskActivationPrefix}{id.Value}:{Source.Value}:{Owner.Value}:{Activator.Value}:{Definition}");
    }

    private void CaptureDiskActivation(AbilityResolution resolution, CardInstance source) =>
        _diskActivations.Add(resolution.Id, new(source.Id, source.Owner, resolution.Controller, source.DefinitionId));

    private void MarkDiskSweep(AbilityInstanceId id) => _diskActivations[id] = _diskActivations[id] with { Swept = true };

    private void RetireTerminalDiskOrder(MatchState state)
    {
        if (_graveyardOrderResolution == 0 || _graveyardOrderQuestion is not { } question
            || state.Stack.LastOrDefault() is not { Kind: StackItemKind.ActivatedAbility } entry
            || entry.Resolution.Id.Value != _graveyardOrderResolution || entry.Resolution.SuspendedDecision != question
            || !_diskActivations.TryGetValue(entry.Resolution.Id, out var activation) || !activation.Swept
            || !IsMatchConcluded(state)) return;

        // The sweep already happened. Ending the match abandons ordering; it does not finish
        // the activation or expose its controller to a new state-based-action round (CR 104.1).
        state.RemovePendingDecision(question);
        state.PopStack();
        _graveyardOrders.Clear();
        _graveyardOrderQuestion = null;
        _graveyardOrderResolution = 0;
        _diskActivations.Remove(entry.Resolution.Id);
        _terminalResolutionDeparture = state;
    }

    private void SweepRetiredDiskActivations(MatchState state)
    {
        if (_diskActivations.Count == 0) return;
        var active = state.Stack.Select(entry => entry.Resolution.Id).ToHashSet();
        foreach (var id in _diskActivations.Keys.Where(id => !active.Contains(id)).ToArray()) _diskActivations.Remove(id);
    }

    private void CaptureDiskActivations(MatchState state, IDictionary<string, long> counters)
    {
        SweepRetiredDiskActivations(state);
        foreach (var (id, activation) in _diskActivations.OrderBy(pair => pair.Key.Value))
            counters.Add(activation.Key(id), activation.Swept ? 2 : 1);
    }

    private static Dictionary<AbilityInstanceId, DiskActivation>? ReadDiskActivations(IReadOnlyDictionary<string, long> counters)
    {
        Dictionary<AbilityInstanceId, DiskActivation> result = new();
        foreach (var (key, phase) in counters)
        {
            if (!key.StartsWith(DiskActivationPrefix, StringComparison.Ordinal)) continue;
            var parts = key[DiskActivationPrefix.Length..].Split(':', 5);
            if (parts.Length != 5 || phase is not (1 or 2)
                || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0
                || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var source) || source <= 0
                || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var owner)
                || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var controller)) return null;
            var activation = new DiskActivation(new(source), new(owner), new(controller), parts[4], phase == 2);
            if (activation.Key(new(id)) != key || !result.TryAdd(new(id), activation)) return null;
        }
        return result;
    }

    private void RestoreDiskActivations(IReadOnlyDictionary<string, long> counters)
    {
        var restored = ReadDiskActivations(counters) ?? throw new ArgumentException("Invalid Disk activation bindings.", nameof(counters));
        _diskActivations.Clear();
        foreach (var (id, activation) in restored) _diskActivations.Add(id, activation);
    }

    private bool TryValidateDiskActivations(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid Nevinyrral's Disk activation.";
        if (ReadDiskActivations(state.ModuleCounters) is not { } bindings) return false;
        foreach (var entry in state.Stack)
        {
            if (NevinyrralsDiskRecipe.Source(ParseCardAbility(entry.AbilityJson)) is not { } printing) continue;
            if (!bindings.Remove(new(entry.Ability), out var binding) || binding.Definition != printing
                || binding.Source.Value != entry.SourceCard || binding.Source.Value >= state.NextCardId
                || binding.Activator != entry.Controller || entry.Ability >= state.ModuleCounters.GetValueOrDefault(AbilityCounter)
                || !state.TurnOrder.Contains(binding.Activator.Value)
                || state.Players.Count(player => player.Id == binding.Activator.Value && !player.HasLost) != 1
                || _pool.Find(printing) is not { } definition || !NevinyrralsDiskRecipe.Accept(_pool, definition)
                || !IsValidCapturedActivation(entry, 0, canSuspend: binding.Swept)
                || binding.Swept != (state.ModuleCounters.GetValueOrDefault(GraveyardOrderResolution) == entry.Ability)
                || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)
                || state.Players.Where(player => player.Id == binding.Owner.Value).ToArray() is not [var owner]
                || !SavedTriggerSourcePlacementMatches(state, entry.SourceCard)) return false;
            if (!(state.Cards.Where(card => card.Id == entry.SourceCard).ToArray() switch
            {
                [] => owner.HasLost && binding.Owner != binding.Activator,
                [{ IsToken: false } card] => !owner.HasLost && card.Owner == binding.Owner && card.DefinitionId == printing,
                _ => false,
            })) return false;
        }
        if (bindings.Count != 0) return false;
        error = null;
        return true;
    }
}
