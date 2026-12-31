// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool TryGetUnityChoice(MatchState state, DecisionRequest question, out StackEntry entry,
        out UnityLibraryChoice.Candidate[] prefix, out CardInstanceId? commander)
    {
        entry = state.Stack.LastOrDefault()!; prefix = []; commander = null;
        if (entry is not { Countered: false } || entry.Controller != question.Player
            || entry.Resolution.Source != entry.SourceCard || entry.Resolution.Controller != question.Player
            || entry.Resolution.SuspendedDecision != question.Id || !UnityLibraryChoice.MatchesEntry(entry.Kind, entry.Resolution.Ability)
            || entry.Resolution.Targets.Count != 0 || entry.Resolution.StackTargets.Count != 0
            || entry.Resolution.PlayerTargets.Count != 0 || entry.Resolution.ChosenModes.Count != 0
            || !state.TryGetPlayer(question.Player, out var player) || player.HasLost
            || question.MinSelections != 1 || question.MaxSelections != 1 || question.RequiresOrdering
            || question.MoveToZone is not null || question.TapOnArrival) return false;
        prefix = UnityLibraryChoice.PrefixOf(state, question.Player);
        var library = ZoneId.Of(ZoneKind.Library, question.Player);
        return prefix.All(candidate => state.Cards.Get(candidate.Id) is { IsToken: false } card && card.Owner == question.Player && card.Zone == library)
            && UnityLibraryChoice.Matches(entry.Resolution.Id.Value, prefix, question.AbilityId, question.Prompt, question.Kind,
                question.Options, Commander is null ? null : Commander.IsDesignatedCommander, out commander);
    }

    private DecisionValidation ValidateUnityAnswer(MatchState state, DecisionRequest question, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(question, answer);
        if (!validation.Success) return validation;
        return TryGetUnityChoice(state, question, out _, out _, out _) ? DecisionValidation.Ok
            : DecisionValidation.Fail("The resolving library choice or looked-at cards are no longer available.");
    }

    private DecisionValidation ApplyUnityAnswer(MatchState state, DecisionRequest question, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = DecisionValidator.Validate(question, answer);
        if (!validation.Success) return validation;
        if (!TryGetUnityChoice(state, question, out var entry, out var prefix, out var commander))
            return DecisionValidation.Fail("The resolving library choice or looked-at cards are no longer available.");
        var selection = answer.SelectedOptionIds[0];
        var hand = ZoneId.Of(ZoneKind.Hand, question.Player);
        CardInstanceId? chosen = commander;
        var destination = commander.HasValue && selection == UnityLibraryChoice.CommanderOption
            ? ZoneId.Of(ZoneKind.CommandZone, question.Player) : hand;
        state.RemovePendingDecision(question.Id);
        runtime.Emit(new DecisionMadeEvent(question.Id, question.Player, question.Kind.ToString()));
        if (!commander.HasValue && selection != DecisionOptions.Decline)
        {
            var candidate = question.Options.Single(option => option.Id == selection).Card!.Value;
            chosen = candidate;
            // A reveal is public, but it does not give the opponent a lasting view of the library or hand.
            var definition = state.Cards.GetDefinition(candidate);
            runtime.Log($"{question.Player} reveals {definition.Name} [{candidate}; {CardManaCost.FromDefinition(definition)}; "
                + $"{string.Join(" ", definition.Types)}; {definition.Stats.Power}/{definition.Stats.Toughness}; {definition.OracleText}].");
            if (Commander?.IsDesignatedCommander(candidate) == true)
            {
                var replacement = new DecisionRequest(runtime.NewDecisionId(), question.Player, DecisionKind.YesNo,
                    UnityLibraryChoice.CommanderPrompt, UnityLibraryChoice.CommanderOptions(candidate),
                    abilityId: UnityLibraryChoice.CommanderKey(entry.Resolution.Id.Value, prefix, candidate));
                entry.Resolution.SuspendForDecision(replacement.Id);
                runtime.CreateDecision(replacement);
                return DecisionValidation.Ok;
            }
        }
        if (chosen is { } id) runtime.MoveCard(id, destination);
        var remaining = prefix.Where(card => card.Id != chosen).Select(card => card.Id).ToArray();
        if (remaining.Length != 0)
        {
            var bottom = (CardInstanceId[])remaining.Clone();
            for (var i = bottom.Length - 1; i > 0; i--)
            {
                var j = runtime.Rng.NextInt(i + 1);
                (bottom[i], bottom[j]) = (bottom[j], bottom[i]);
            }
            runtime.ReorderLibraryPrefix(question.Player, remaining, [], bottom);
        }
        state.PopStack();
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private bool TryValidateUnitySnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var questions = state.PendingDecisions.Where(q => q.AbilityId?.StartsWith(UnityLibraryChoice.Prefix, StringComparison.Ordinal) == true
            || q.Prompt == UnityLibraryChoice.LookPrompt).ToArray();
        var top = state.Stack.LastOrDefault();
        var found = false;
        try
        {
            foreach (var saved in state.Stack)
            {
                if (ParseCardAbility(saved.AbilityJson) is not { Effects: [UnityLibraryChoiceEffect] } ability) continue;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                if (!UnityLibraryChoice.MatchesEntry(saved.Kind, ability) || plain is null
                    || plain.Id.Value <= 0 || plain.Id.Value != saved.Ability || plain.Source.Value <= 0
                    || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || plain.Targets is not { Count: 0 } || plain.StackTargets is not { Count: 0 }
                    || plain.PlayerTargets is not { Count: 0 } || plain.ChosenModes is not { Count: 0 })
                    return InvalidUnitySnapshot(out error);
                var source = state.Cards.Where(card => card.Id == saved.SourceCard).ToArray();
                if (source.Length > 1 || source.Length == 1 && ability.Id != source[0].DefinitionId + ":memorial_sacrifice")
                    return InvalidUnitySnapshot(out error);
                if (plain.SuspendedDecisionId is not { } pending) continue;
                if (found || !ReferenceEquals(saved, top) || saved.Countered || pending <= 0 || questions is not [var question]
                    || state.PendingDecisions.Count != 1 || question.Id != pending || question.Player != saved.Controller
                    || question.MinSelections != 1 || question.MaxSelections != 1 || question.RequiresOrdering
                    || question.MoveToZone is not null || question.TapOnArrival || question.OptionsJson is null
                    || !Enum.TryParse<DecisionKind>(question.Kind, out var kind) || kind.ToString() != question.Kind
                    || !state.Players.Any(player => player.Id == question.Player.Value && !player.HasLost))
                    return InvalidUnitySnapshot(out error);
                var zones = state.Zones.Where(zone => zone.Kind == ZoneKind.Library && zone.Owner == question.Player && zone.Slot == 0).ToArray();
                if (zones is not [var zone]) return InvalidUnitySnapshot(out error);
                var prefix = new List<UnityLibraryChoice.Candidate>();
                var library = ZoneId.Of(ZoneKind.Library, question.Player);
                foreach (var id in zone.Order.Take(UnityLibraryChoiceEffect.LookCount))
                {
                    var cards = state.Cards.Where(card => card.Id == id).ToArray();
                    if (cards is not [var card] || card.IsToken || card.Zone != library || card.Owner != question.Player
                        || _pool.Find(card.DefinitionId) is not { } definition) return InvalidUnitySnapshot(out error);
                    prefix.Add(new(new CardInstanceId(id), definition));
                }
                var options = JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson);
                if (options is null || !UnityLibraryChoice.Matches(saved.Ability, prefix.ToArray(), question.AbilityId, question.Prompt, kind,
                    options, Commander is null ? null : id => state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(id)) == 1, out _))
                    return InvalidUnitySnapshot(out error);
                found = true;
            }
        }
        catch (JsonException) { return InvalidUnitySnapshot(out error); }
        return found == (questions.Length == 1) && questions.Length <= 1 || InvalidUnitySnapshot(out error);
    }

    private static bool InvalidUnitySnapshot(out string? error)
    {
        error = "The Magic snapshot contains an invalid Unity library decision binding.";
        return false;
    }
}
