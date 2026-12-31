// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool TryValidateBrackishBlunderSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid Brackish Blunder continuation.";
        var questions = state.PendingDecisions.Where(q => q.AbilityId?.StartsWith(CommanderMapReplacementPrefix, StringComparison.Ordinal) == true).ToArray();
        var found = false;
        try
        {
            foreach (var saved in state.Stack)
            {
                if (ParseCardAbility(saved.AbilityJson) is not { } ability || !BrackishBlunderRecipe.IsProgram(ability)) continue;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                if (saved.Kind != StackItemKind.Spell || plain is not
                    { Id.Value: > 0, Source.Value: > 0, Targets: [{ Value: > 0 }], StackTargets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0 }
                    || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || !state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 0))
                    || state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 1))) return false;
                var sources = state.Cards.Where(card => card.Id == saved.SourceCard).ToArray();
                if (sources is [var source] && (source.Zone.Kind != ZoneKind.Stack || _pool.Find(source.DefinitionId) is not { } def
                    || !BrackishBlunderRecipe.CreatesMap(def))) return false;
                if (plain.SuspendedDecisionId is not { } suspended)
                {
                    if (sources.Length != 1) return false;
                    continue;
                }
                if (found || !ReferenceEquals(saved, state.Stack.LastOrDefault()) || saved.Countered
                    || questions is not [var q] || state.PendingDecisions.Count != 1 || q.Id != suspended
                    || q.Prompt != CommanderHandReplacementPrompt || q.Kind != DecisionKind.YesNo.ToString()
                    || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival
                    || !state.Players.Any(player => player.Id == q.Player.Value && !player.HasLost)) return false;
                var resolution = new AbilityResolution(plain.Id, ability, plain.Source, plain.Controller, plain.Targets);
                resolution.SuspendForDecision(new DecisionId(suspended));
                var entry = new StackEntry(new StackItemId(saved.Id), plain.Source, plain.Id, saved.Description, saved.Controller, resolution);
                if (q.OptionsJson is null || JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options
                    || !options.SequenceEqual(CommanderBattlefieldOptions(entry, plain.Targets[0]))) return false;
                var request = new DecisionRequest(new DecisionId(q.Id), q.Player, DecisionKind.YesNo, q.Prompt, options, abilityId: q.AbilityId);
                if (!TryReadCommanderBattlefieldReplacementContinuation(entry, request, out var sourceOwner, out _)
                    || !(sources is [var present] && present.Owner == sourceOwner
                        || sources is [] && state.Players.Any(player => player.Id == sourceOwner.Value && player.HasLost))) return false;
                var targetId = plain.Targets[0];
                var targets = state.Cards.Where(card => card.Id == targetId.Value).ToArray();
                if (targets is not [var target] || target.Owner != q.Player || target.Zone.Kind != ZoneKind.Battlefield
                    || state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(targetId)) != 1
                    || !TryReadCommanderReturnCounters(state.ModuleCounters, out _, out var moves, out _, out _)
                    || q.AbilityId != CommanderMapReplacementKey(plain.Id, targetId, moves.GetValueOrDefault(targetId), sourceOwner, target.IsTapped))
                    return false;
                found = true;
            }
        }
        catch (JsonException) { return false; }
        if (!found && questions.Length != 0) return false;
        error = null;
        return true;
    }
}
