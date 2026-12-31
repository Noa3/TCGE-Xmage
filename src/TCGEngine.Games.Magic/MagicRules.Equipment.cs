// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EquipmentTargetLockPrefix = "magic.equipment.lock:";
    private readonly Dictionary<AbilityInstanceId, (long Source, long Target)> _equipmentTargetLocks = new();

    private void RecordEquipmentTargetLock(MatchState state, AbilityResolution resolution)
    {
        SweepEquipmentTargetLocks(state, resolution.Id);
        if (resolution.Ability.Effects.OfType<EquipEffect>().Any() && resolution.Targets.Count == 1)
            _equipmentTargetLocks[resolution.Id] = (IncarnationOf(resolution.Source), IncarnationOf(resolution.Targets[0]));
    }

    private void SweepEquipmentTargetLocks(MatchState state, AbilityInstanceId keep)
    {
        if (_equipmentTargetLocks.Count == 0)
            return;
        var live = state.Stack.Select(entry => entry.Resolution.Id).Append(keep).ToHashSet();
        foreach (var id in _equipmentTargetLocks.Keys.Where(id => !live.Contains(id)).ToArray())
            _equipmentTargetLocks.Remove(id);
    }

    private bool ConsumeEquipmentTargetLock(MatchState state, StackEntry entry, out bool sameSource)
    {
        sameSource = true;
        SweepEquipmentTargetLocks(state, entry.Resolution.Id);
        if (!_equipmentTargetLocks.Remove(entry.Resolution.Id, out var locked))
            return true;
        // CR 400.7 / 701.3: neither a returned target nor a returned Equipment is the old object.
        sameSource = locked.Source == IncarnationOf(entry.SourceCard);
        return entry.Resolution.Targets.Count == 1
            && locked.Target == IncarnationOf(entry.Resolution.Targets[0]);
    }

    private bool CanResolveEquipmentTarget(MatchState state, StackEntry entry)
    {
        var source = state.Cards.TryGet(entry.SourceCard);
        var abilityId = entry.Resolution.Ability.Id;
        var definition = source is not null ? state.Cards.GetDefinition(source.Id)
            : abilityId.EndsWith(":equip", StringComparison.Ordinal) ? _pool.Find(abilityId[..^6]) : null;
        return definition is not null && entry.Resolution.Targets.Count == 1
            && entry.Resolution.Targets[0] != entry.SourceCard
            && state.Cards.TryGet(entry.Resolution.Targets[0])?.Controller == entry.Controller
            && AuraAttachment.CanTargetHost(state, entry.Controller, entry.Resolution.Targets[0], definition)
            // CR 702.6c, 608.2b: a qualified equip ability's target must still have the quality as it resolves.
            && entry.Resolution.Ability.Effects.OfType<EquipEffect>().All(equip => equip.Admits(state, entry.Resolution.Targets[0]));
    }

    private void ApplyRetargetedEquipmentLock(MatchState state, StackEntry entry, RetargetStackEffect retarget)
    {
        if (entry.Resolution.StackTargets.Count == 0 || retarget.NewTargets.Count == 0
            || retarget.NewTargets[0].Count == 0)
            return;
        var targeted = state.Stack.FirstOrDefault(item => item.Id == entry.Resolution.StackTargets[0]);
        if (targeted is not null && targeted.Resolution.Targets.Count == 1
            && _equipmentTargetLocks.TryGetValue(targeted.Resolution.Id, out var locked))
            _equipmentTargetLocks[targeted.Resolution.Id] = (locked.Source, IncarnationOf(targeted.Resolution.Targets[0]));
    }

    private static bool HasLegalEquipmentHost(MatchState state, CardInstance equipment) =>
        !HasCurrentType(state, equipment.Id, MagicCardTypes.Creature)
        && AuraAttachment.HasLegalHost(state, equipment);

    private static void RetireEquipmentAttachmentsOnZoneChange(MatchState state, CardInstanceId moved,
        ZoneId from, ZoneId to)
    {
        if (from.Kind != ZoneKind.Battlefield || to.Kind == ZoneKind.Battlefield)
            return;
        if (state.Cards.TryGet(moved) is { } source
            && EquipmentAttachment.IsEquipment(state.Cards.GetDefinition(source.Id)))
            source.AttachedTo = null;
        foreach (var equipment in state.Battlefields.Where(card => card.AttachedTo == moved).ToArray())
            if (EquipmentAttachment.IsEquipment(state.Cards.GetDefinition(equipment.Id)))
                equipment.AttachedTo = null;
    }

    private static void RetireIllegalEquipmentAttachments(MatchState state, ICollection<string> applied)
    {
        foreach (var card in state.Battlefields.Where(card => card.AttachedTo is not null))
            if (EquipmentAttachment.IsEquipment(state.Cards.GetDefinition(card.Id))
                && !HasLegalEquipmentHost(state, card))
            {
                card.AttachedTo = null; // CR 704.5n: Equipment remains, unlike an illegal Aura.
                applied.Add("Equipment became unattached.");
            }
    }

    private static string EquipmentLockKey(AbilityInstanceId id, string slot) =>
        FormattableString.Invariant($"{EquipmentTargetLockPrefix}{id.Value}:{slot}");

    private void CaptureEquipmentTargetCounters(IDictionary<string, long> counters)
    {
        foreach (var (id, locked) in _equipmentTargetLocks.OrderBy(item => item.Key.Value))
        {
            counters[EquipmentLockKey(id, "source")] = locked.Source;
            counters[EquipmentLockKey(id, "target")] = locked.Target;
        }
    }

    private static bool TryReadEquipmentTargetCounters(IReadOnlyDictionary<string, long> counters,
        out Dictionary<AbilityInstanceId, (long Source, long Target)> locks, out string? error)
    {
        locks = new();
        error = null;
        counters.TryGetValue(AuraIncarnationSequenceCounter, out var sequence);
        var sources = new Dictionary<AbilityInstanceId, long>();
        var targets = new Dictionary<AbilityInstanceId, long>();
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(EquipmentTargetLockPrefix, StringComparison.Ordinal))
                continue;
            var parts = key[EquipmentTargetLockPrefix.Length..].Split(':');
            if (parts.Length != 2
                || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0
                || parts[1] is not ("source" or "target")
                || key != EquipmentLockKey(new AbilityInstanceId(id), parts[1])
                || value < 0 || value > sequence)
            {
                error = "The snapshot contains an invalid Equipment incarnation lock.";
                return false;
            }
            (parts[1] == "source" ? sources : targets).Add(new AbilityInstanceId(id), value);
        }
        if (!sources.Keys.ToHashSet().SetEquals(targets.Keys))
        {
            error = "The snapshot contains an incomplete Equipment incarnation lock.";
            return false;
        }
        foreach (var (id, source) in sources)
            locks.Add(id, (source, targets[id]));
        return true;
    }

    private void RestoreEquipmentTargetCounters(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadEquipmentTargetCounters(counters, out var locks, out var error))
            throw new ArgumentException(error, nameof(counters));
        _equipmentTargetLocks.Clear();
        foreach (var (id, locked) in locks)
            _equipmentTargetLocks.Add(id, locked);
    }
}
