// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string BeaconPrefix = "magic.command-beacon:";
    private const string BeaconSelectPrompt = "Choose one of your commanders in the command zone.";
    private const string BeaconReplacementPrompt = "Put your chosen commander into the command zone instead of your hand? (CR 903.9b)";

    private readonly record struct BeaconCandidate(CardInstanceId Card, string Name, long Version);

    private static string BeaconSelectKey(long resolution) => FormattableString.Invariant($"{BeaconPrefix}select:{resolution}");
    private static string BeaconMoveKey(long resolution, BeaconCandidate card) =>
        FormattableString.Invariant($"{BeaconPrefix}move:{resolution}:{card.Card.Value}:{card.Version}");
    private static bool IsBeaconQuestion(DecisionRequest request) => request.AbilityId?.StartsWith(BeaconPrefix, StringComparison.Ordinal) == true;

    private BeaconCandidate[] BeaconCandidates(MatchState state, PlayerId actor) => Commander is null ? []
        : state.Cards.InZone(ZoneId.Of(ZoneKind.CommandZone, actor))
            .Where(card => card.Owner == actor && !card.IsFaceDown && Commander.IsDesignatedCommander(card.Id))
            .OrderBy(card => card.Id.Value).Select(card => new BeaconCandidate(card.Id,
                state.Cards.GetDefinition(card.Id).Name, _commanderReturnMoves.GetValueOrDefault(card.Id))).ToArray();

    private static DecisionRequest BeaconSelect(long question, PlayerId chooser, long resolution, BeaconCandidate[] candidates) =>
        new(new DecisionId(question), chooser, DecisionKind.ChooseCard, BeaconSelectPrompt, candidates.Select(card => new DecisionOption(
            FormattableString.Invariant($"card:{card.Card.Value}:{card.Version}"), card.Name, card.Card)).ToArray(), 1, 1,
            BeaconSelectKey(resolution));

    private static DecisionRequest BeaconMove(long question, PlayerId chooser, long resolution, BeaconCandidate card) =>
        new(new DecisionId(question), chooser, DecisionKind.YesNo, BeaconReplacementPrompt,
            [new DecisionOption(CommanderHandReplacementOption, "Put into command zone instead", card.Card),
             new DecisionOption(DecisionOptions.Decline, "Put into owner's hand", card.Card)], 1, 1, BeaconMoveKey(resolution, card));

    private void BeginBeaconResolution(EffectContext context, StackEntry entry)
    {
        var candidates = BeaconCandidates(context.State, context.Controller);
        if (candidates.Length == 0) return;
        var id = context.Runtime.NewDecisionId();
        var resolution = entry.Resolution.Id.Value;
        var request = candidates is [var single] ? BeaconMove(id.Value, entry.Controller, resolution, single)
            : BeaconSelect(id.Value, entry.Controller, resolution, candidates);
        entry.Resolution.SuspendForDecision(id);
        context.State.PushStack(entry);
        context.Runtime.CreateDecision(request);
    }

    private static DecisionRequest? ExpectedBeaconRequest(long id, PlayerId chooser, long resolution, string? key, BeaconCandidate[] candidates)
    {
        if (candidates.Length > 1 && key == BeaconSelectKey(resolution)) return BeaconSelect(id, chooser, resolution, candidates);
        foreach (var card in candidates)
            if (key == BeaconMoveKey(resolution, card)) return BeaconMove(id, chooser, resolution, card);
        return null;
    }

    private DecisionValidation ValidateBeaconAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (state.Stack.LastOrDefault() is not { Kind: StackItemKind.ActivatedAbility, Countered: false } entry
            || entry.Controller != request.Player || entry.Resolution.SuspendedDecision != request.Id
            || !CommandBeaconRecipe.IsMove(entry.Resolution.Ability) || state.Player(request.Player).HasLost
            || ExpectedBeaconRequest(request.Id.Value, request.Player, entry.Resolution.Id.Value, request.AbilityId,
                BeaconCandidates(state, request.Player)) is not { } expected
            || request.Kind != expected.Kind || request.Prompt != expected.Prompt || request.MinSelections != 1
            || request.MaxSelections != 1 || request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected.Options))
            return DecisionValidation.Fail("The resolving Command Beacon choice is no longer available.");
        return DecisionValidation.Ok;
    }

    private DecisionValidation ApplyBeaconAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateBeaconAnswer(state, request, answer);
        if (!validation.Success) return validation;
        var entry = state.Stack.Last();
        var selected = request.Options.Single(o => o.Id == answer.SelectedOptionIds[0]);
        var card = BeaconCandidates(state, request.Player).Single(c => c.Card == selected.Card);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (request.Kind == DecisionKind.ChooseCard)
        {
            var next = BeaconMove(runtime.NewDecisionId().Value, request.Player, entry.Resolution.Id.Value, card);
            entry.Resolution.SuspendForDecision(next.Id);
            runtime.CreateDecision(next);
        }
        else
        {
            state.PopStack();
            if (selected.Id == DecisionOptions.Decline)
                runtime.MoveCard(card.Card, ZoneId.Of(ZoneKind.Hand, request.Player));
            else
                // CR 400.10: a new command-zone incarnation without a zone change.
                RecordCommanderReturnArrival(card.Card, ZoneId.Of(ZoneKind.CommandZone, request.Player));
            CompleteResolution(state, entry, runtime);
        }
        return DecisionValidation.Ok;
    }

    private bool TryValidateBeaconSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid Command Beacon choice.";
        var top = state.Stack.LastOrDefault();
        long? bound = null;
        try
        {
            foreach (var saved in state.Stack)
            {
                if (ParseCardAbility(saved.AbilityJson) is not { Effects: [CommandBeaconEffect] } ability) continue;
                var resolution = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                var sources = state.Cards.Where(card => card.Id == saved.SourceCard).ToArray();
                if (!CommandBeaconRecipe.IsMove(ability) || saved.Kind != StackItemKind.ActivatedAbility
                    || resolution is null || saved.SourceCard <= 0 || resolution.Id.Value <= 0 || saved.Ability != resolution.Id.Value
                    || saved.Controller != resolution.Controller || saved.SourceCard != resolution.Source.Value
                    || resolution.Targets is not { Count: 0 } || resolution.StackTargets is not { Count: 0 }
                    || resolution.PlayerTargets is not { Count: 0 } || resolution.ChosenModes is not { Count: 0 }
                    || sources.Length > 1 || sources is [var source] && (_pool.Find(source.DefinitionId) is not { } definition
                        || ability.Id != definition.Id + CommandBeaconRecipe.Suffix || !CommandBeaconRecipe.Accept(_pool, definition))) return false;
                if (resolution.SuspendedDecisionId is not { } id) continue;
                if (!ReferenceEquals(saved, top) || saved.Countered || id <= 0) return false;
                bound = id;
            }
            var questions = state.PendingDecisions.Where(q => q.Id == bound || q.AbilityId?.StartsWith(BeaconPrefix, StringComparison.Ordinal) == true
                || q.Prompt is BeaconSelectPrompt or BeaconReplacementPrompt).ToArray();
            if (bound is null && questions.Length == 0) { error = null; return true; }
            if (bound is null || top is null || questions is not [var question] || state.PendingDecisions.Count != 1
                || question.Id != bound || question.Player != top.Controller || Commander is null
                || !state.Players.Any(p => p.Id == question.Player.Value && !p.HasLost)
                || !TryReadCommanderDamageCounters(state.ModuleCounters, out _, out var designations, out _)
                || !TryReadCommanderReturnCounters(state.ModuleCounters, out _, out var moves, out _, out _)) return false;
            var ownZone = ZoneId.Of(ZoneKind.CommandZone, question.Player);
            var candidates = new List<BeaconCandidate>();
            foreach (var card in state.Cards.Where(c => c.Owner == question.Player && c.Zone == ownZone && !c.IsFaceDown).OrderBy(c => c.Id))
            {
                var id = new CardInstanceId(card.Id);
                if (!designations.Contains(id)) continue;
                if (_pool.Find(card.DefinitionId) is not { } definition) return false;
                candidates.Add(new(id, definition.Name, moves.GetValueOrDefault(id)));
            }
            if (ExpectedBeaconRequest(question.Id, question.Player, top.Ability, question.AbilityId, candidates.ToArray()) is not { } expected
                || question.Kind != expected.Kind.ToString() || question.Prompt != expected.Prompt || question.MinSelections != 1
                || question.MaxSelections != 1 || question.RequiresOrdering || question.MoveToZone is not null || question.TapOnArrival
                || question.OptionsJson is null || JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson) is not { } options
                || !options.SequenceEqual(expected.Options)) return false;
            error = null;
            return true;
        }
        catch (JsonException) { return false; }
    }
}
