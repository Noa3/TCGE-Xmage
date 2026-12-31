// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // Keep the published Stream of Life keys; Howl additionally binds its battlefield target's incarnation.
    private const string StreamOfLifeSnapshotPrefix = "magic.stream-of-life:";
    private const string HowlSnapshotPrefix = "magic.howl-from-beyond:";

    private static string TargetedXSpellKey(string prefix, long id, string field) =>
        FormattableString.Invariant($"{prefix}{id}:{field}");

    private void CaptureTargetedXSpellSnapshots(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack)
        {
            var resolution = entry.Resolution;
            var howl = HowlFromBeyondRecipe.IsProgram(resolution.Ability);
            if ((!howl && !StreamOfLifeRecipe.IsProgram(resolution.Ability)) || !XValue.TryRead(resolution.ChosenModes, out var x)) continue;
            string Key(string field) => TargetedXSpellKey(howl ? HowlSnapshotPrefix : StreamOfLifeSnapshotPrefix, entry.Id.Value, field);
            counters[Key("x")] = x;
            counters[Key("target")] = howl ? resolution.Targets[0].Value : resolution.PlayerTargets[0].Value;
            if (howl && _auraTargetLocks.TryGetValue(resolution.Id, out var locks) && locks is [var incarnation])
                counters[Key("incarnation")] = incarnation; // Not the current, possibly recast target.
            CaptureFixedSpellPayment(entry, counters, Key("payment"));
            counters[Key("generic")] = _unpaidSpells.Values
                .Where(payment => payment.Entry == entry.Id).Select(payment => payment.Cost.Value).DefaultIfEmpty(-1).Single();
        }
    }

    private bool TryValidateTargetedXSpellSnapshots(MatchSnapshot.SnapshotState state, bool howl, out string? error)
    {
        var prefix = howl ? HowlSnapshotPrefix : StreamOfLifeSnapshotPrefix;
        bool IsPrinting(string id) => howl ? HowlFromBeyondRecipe.IsKnownPrinting(id) : StreamOfLifeRecipe.IsKnownPrinting(id);
        bool IsSpellId(string id) => howl ? HowlFromBeyondRecipe.IsSpellId(id) : StreamOfLifeRecipe.IsSpellId(id);
        error = howl ? "The Magic snapshot contains an invalid Howl from Beyond announcement or payment."
            : "The Magic snapshot contains an invalid Stream of Life announcement or payment.";
        var keys = state.ModuleCounters.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var physical = state.Cards.Where(card => IsPrinting(card.DefinitionId) && card.Zone.Kind == ZoneKind.Stack)
            .Select(card => card.Id).ToHashSet();
        try
        {
            foreach (var saved in state.Stack)
            {
                var ability = ParseCardAbility(saved.AbilityJson);
                if ((ability is null || !IsSpellId(ability.Id)) && !physical.Contains(saved.SourceCard)) continue;
                var sources = state.Cards.Where(card => card.Id == saved.SourceCard).Take(2).ToArray();
                string Key(string field) => TargetedXSpellKey(prefix, saved.Id, field);
                bool Matches(string field, long value) => keys.Remove(Key(field)) && state.ModuleCounters[Key(field)] == value;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                var generic = state.ModuleCounters.GetValueOrDefault(Key("generic"), -2);
                if (saved.Kind != StackItemKind.Spell || saved.Id <= 0 || saved.Ability <= 0 || saved.SourceCard <= 0
                    || state.Stack.Count(entry => entry.Id == saved.Id || entry.Ability == saved.Ability || entry.SourceCard == saved.SourceCard) != 1
                    || sources is not [{ IsToken: false, IsFaceDown: false } card] || !IsPrinting(card.DefinitionId)
                    || card.Controller != saved.Controller || !SavedPhysicalSpellPlacementMatches(state, card)
                    || _pool.Find(card.DefinitionId) is not { } definition
                    || !(howl ? HowlFromBeyondRecipe.Accept(_pool, definition) : StreamOfLifeRecipe.Accept(_pool, definition))
                    || !ReferenceEquals(ability, _pool.SpellEntryOf(definition.Id))
                    || plain is not { StackTargets.Count: 0, SuspendedDecisionId: null, EventController: null, TriggerObject: null }
                    || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || !XValue.TryRead(plain.ChosenModes, out var x) || saved.Description != XValue.StackLabel(definition.Name, x) || !Matches("x", x)
                    || generic < -1 || generic > x || !keys.Remove(Key("generic")) || !keys.Remove(Key("payment"))
                    || !HasValidFixedSpellPayment(state, saved, definition, Key("payment"), (int)generic)
                    || !physical.Remove(saved.SourceCard)) return false;
                if (howl)
                {
                    if (plain is not { Targets: [{ Value: > 0 } target], PlayerTargets.Count: 0 } || !Matches("target", target.Value)
                        || !state.ModuleCounters.TryGetValue(AuraTargetLockKey(plain.Id, 0), out var incarnation)
                        || !Matches("incarnation", incarnation) || state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 1))) return false;
                }
                else if (plain is not { Targets.Count: 0, PlayerTargets: [var player] }
                    || !state.Players.Any(p => p.Id == player.Value) || !Matches("target", player.Value)) return false;
            }
        }
        catch (JsonException) { return false; }
        if (keys.Count != 0 || physical.Count != 0) return false;
        error = null;
        return true;
    }
}
