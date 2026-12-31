// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool TryValidateAetherSpellbombSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid Aether Spellbomb activation or hand replacement.";
        var questions = state.PendingDecisions.Where(q =>
            q.AbilityId?.StartsWith(CommanderSpellbombReplacementPrefix, StringComparison.Ordinal) == true).ToArray();
        var found = false;
        try
        {
            foreach (var saved in state.Stack)
            {
                if (ParseCardAbility(saved.AbilityJson) is not { } ability || AetherSpellbombRecipe.Source(ability) is not { } printing)
                    continue;
                var bounce = AetherSpellbombRecipe.IsBounce(ability);
                if (!IsValidCapturedActivation(saved, 0, bounce ? 1 : 0, canSuspend: bounce)) return false;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default)!;
                var resolving = bounce && plain.SuspendedDecisionId is not null;
                // An unfinished replacement may outlive its activator (CR 608.2m). An ordinary
                // queued ability would already have left the stack when its controller departed.
                if (!state.TurnOrder.Contains(saved.Controller.Value)
                    || !state.Players.Any(player => player.Id == saved.Controller.Value && (resolving || !player.HasLost))
                    || !SavedTriggerSourcePlacementMatches(state, saved.SourceCard)
                    || !(HasSavedEntrySource(state, saved.SourceCard, printing)
                        || HasSavedEntryDeparture(state, saved.SourceCard, printing, saved.Controller, resolving))) return false;
                if (!bounce) continue;
                if (!state.ModuleCounters.TryGetValue(AuraTargetLockKey(plain.Id, 0), out var incarnation)
                    || state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 1))) return false;
                if (plain.SuspendedDecisionId is not { } suspended) continue;
                if (Commander is null || found || saved.Countered || !ReferenceEquals(saved, state.Stack.LastOrDefault())
                    || questions is not [var question] || state.PendingDecisions.Count != 1 || question.Id != suspended
                    || question.Kind != nameof(DecisionKind.YesNo) || question.Prompt != CommanderHandReplacementPrompt
                    || question.MinSelections != 1 || question.MaxSelections != 1 || question.RequiresOrdering
                    || question.MoveToZone is not null || question.TapOnArrival
                    || !state.Players.Any(player => player.Id == question.Player.Value && !player.HasLost)) return false;
                var target = plain.Targets[0];
                if (state.Cards.Where(card => card.Id == target.Value).ToArray() is not [var card]
                    || card.Owner != question.Player || card.Zone != ZoneId.Battlefield
                    || state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(target)) != 1
                    || state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(target)) != incarnation
                    || !TryReadCommanderReturnCounters(state.ModuleCounters, out _, out var moves, out _, out _)
                    || question.OptionsJson is null
                    || JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson) is not { } options) return false;
                var resolution = new AbilityResolution(plain.Id, ability, plain.Source, plain.Controller, plain.Targets);
                resolution.SuspendForDecision(new DecisionId(suspended));
                var entry = new StackEntry(new StackItemId(saved.Id), plain.Source, plain.Id, saved.Description,
                    saved.Controller, resolution, saved.Kind);
                if (question.AbilityId != CommanderBattlefieldReplacementKey(entry, target, moves.GetValueOrDefault(target), entry.Controller)
                    || !options.SequenceEqual(CommanderBattlefieldOptions(entry, target))) return false;
                found = true;
            }
        }
        catch (JsonException) { return false; }
        if (found != (questions.Length == 1) || questions.Length > 1) return false;
        error = null;
        return true;
    }
}
