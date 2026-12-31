// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EntrySurveilDecisionCounter = "magic.entry-surveil.question";

    private bool TryValidateEntrySurveilSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var marked = state.ModuleCounters.TryGetValue(EntrySurveilDecisionCounter, out var marker);
        if (marked && marker <= 0) return InvalidEntrySurveil(out error);
        var top = state.Stack.LastOrDefault();
        var questions = state.PendingDecisions.Where(q => (marked && q.Id == marker)
            || q.Prompt.StartsWith(SurveilOneRequest.EntryPromptPrefix, StringComparison.Ordinal)
            || q.Prompt.StartsWith(SurveilOneRequest.ActivationPromptPrefix, StringComparison.Ordinal)).ToArray();
        var found = false;
        try
        {
            foreach (var saved in state.Stack)
            {
                if (ParseCardAbility(saved.AbilityJson) is not { Effects: [SurveilOneEffect { IsTerminal: true } effect] } ability) continue;
                if (SurveilOneRequest.TerminalSourceSuffix(saved.Kind, ability) is not { } suffix)
                    return InvalidEntrySurveil(out error);
                var resolution = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                if (resolution is null || resolution.Id.Value <= 0 || resolution.Id.Value != saved.Ability
                    || resolution.Source.Value <= 0 || resolution.Source.Value != saved.SourceCard || resolution.Controller != saved.Controller
                    || resolution.Targets is not { Count: 0 } || resolution.StackTargets is not { Count: 0 }
                    || resolution.PlayerTargets is not { Count: 0 } || resolution.ChosenModes is not { Count: 0 })
                    return InvalidEntrySurveil(out error);
                var sources = state.Cards.Where(card => card.Id == saved.SourceCard).ToArray();
                // A living controller's ability can outlast its source. Bind that case to the exact registered recipe.
                var definitionId = sources.Length == 1 ? sources[0].DefinitionId : ability.Id[..^suffix.Length];
                if (sources.Length > 1 || _pool.Find(definitionId) is not { } definition
                    || !SurveilOneRequest.MatchesTerminalSource(saved.Kind, definition, ability))
                    return InvalidEntrySurveil(out error);
                if (resolution.SuspendedDecisionId is not { } suspended) continue;
                if (found || !ReferenceEquals(saved, top) || saved.Countered || !marked || marker != suspended
                    || questions.Length != 1 || state.PendingDecisions.Count != 1) return InvalidEntrySurveil(out error);
                var q = questions[0];
                if (q.Id != suspended || saved.Controller != q.Player || q.OptionsJson is null
                    || q.Kind != DecisionKind.ChooseOne.ToString() || q.MinSelections != 1 || q.MaxSelections != 1
                    || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival
                    || q.AbilityId != SurveilOneRequest.KeyPrefix + resolution.Id.Value
                    || !state.Players.Any(player => player.Id == q.Player.Value && !player.HasLost))
                    return InvalidEntrySurveil(out error);
                var library = ZoneId.Of(ZoneKind.Library, q.Player);
                var zones = state.Zones.Where(zone => zone.Kind == library.Kind && zone.Owner == library.Owner && zone.Slot == library.Slot).ToArray();
                if (zones.Length != 1 || zones[0].Order is not { Count: > 0 } order) return InvalidEntrySurveil(out error);
                var lookedAt = order[0];
                var cards = state.Cards.Where(card => card.Id == lookedAt && !card.IsToken && card.Owner == q.Player && card.Zone == library).ToArray();
                if (cards.Length != 1 || _pool.Find(cards[0].DefinitionId) is not { } candidate
                    || q.Prompt != SurveilOneRequest.Prompt(candidate.Name, effect.Origin)
                    || JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options
                    || !options.SequenceEqual(SurveilOneRequest.Options(new CardInstanceId(lookedAt))))
                    return InvalidEntrySurveil(out error);
                found = true;
            }
        }
        catch (JsonException) { return InvalidEntrySurveil(out error); }
        return (found || !marked && questions.Length == 0) || InvalidEntrySurveil(out error);
    }

    private static bool InvalidEntrySurveil(out string? error)
    {
        error = "The Magic snapshot contains an invalid entry-surveil decision binding.";
        return false;
    }
}
