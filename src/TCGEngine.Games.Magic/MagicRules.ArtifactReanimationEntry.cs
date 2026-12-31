// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string ArtifactEntryPrefix = "magic.chosen-type-artifact-return:";
    private const string ViseArtifactEntryPrefix = "magic.black-vise.artifact-return:";
    private const string ArtifactEntryTargetCounter = "magic.artifact-reanimation.entry-target";

    private static bool IsArtifactEntryQuestion(string? key) => key?.StartsWith(ArtifactEntryPrefix, StringComparison.Ordinal) == true
        || IsViseArtifactEntryQuestion(key);
    private static bool IsViseArtifactEntryQuestion(string? key) => key?.StartsWith(ViseArtifactEntryPrefix, StringComparison.Ordinal) == true;
    private static string ArtifactEntryKey(AbilityInstanceId resolution, CardInstanceId target, bool chooseOpponent = false) =>
        FormattableString.Invariant($"{(chooseOpponent ? ViseArtifactEntryPrefix : ArtifactEntryPrefix)}{resolution.Value}:{target.Value}");
    private static string ArtifactEntryQuestionKey(long entry) =>
        FormattableString.Invariant($"magic.artifact-reanimation.entry-question:{entry}");
    private static string ArtifactReanimationPaymentKey(long entry) =>
        FormattableString.Invariant($"magic.artifact-reanimation-payment:{entry}");

    private CardInstance? ArtifactEntryTarget(MatchState state, StackEntry entry)
    {
        var resolution = entry.Resolution;
        if (entry is not { Kind: StackItemKind.Spell, Countered: false }
            || entry.SourceCard != resolution.Source || entry.Controller != resolution.Controller
            || !ArtifactReanimationRecipe.IsProgram(resolution.Ability)
            || !SpellRestrictionRecipe.HasPrintedTargets(resolution.Ability, resolution.Targets, resolution.StackTargets, resolution.PlayerTargets)
            || resolution.ChosenModes.Count != 0
            || state.Cards.TryGet(entry.SourceCard) is not { Zone.Kind: ZoneKind.Stack, IsFaceDown: false } source
            || source.Controller != entry.Controller || !ReferenceEquals(_pool.SpellEntryOf(source.DefinitionId), resolution.Ability)
            || !state.TryGetPlayer(entry.Controller, out var controller) || controller.HasLost
            || _unpaidSpells.Values.Any(payment => payment.Entry == entry.Id)
            || !_auraTargetLocks.ContainsKey(resolution.Id) || !AuraTargetsHoldTheirIncarnation(resolution)) return null;

        var target = resolution.Targets[0];
        var graveyard = ZoneId.Of(ZoneKind.Graveyard, entry.Controller);
        return state.Cards.TryGet(target) is { IsToken: false, IsFaceDown: false } card && card.Owner == entry.Controller
            && card.Zone == graveyard && state.TryGetZone(graveyard, out var pile) && pile.Order.Contains(target) ? card : null;
    }

    private (string Key, string Prompt, DecisionOption[] Options)? DescribeArtifactEntryChoice(MatchState state, StackEntry entry, CardInstance target)
    {
        var definition = state.Cards.GetDefinition(target.Id);
        if (ChosenTypeEntry.HasProgram(definition))
            return (ArtifactEntryKey(entry.Resolution.Id, target.Id), ChosenTypeEntry.Prompt, ChosenTypeEntry.Options(target.Id));
        if (BlackViseRecipe.Matches(definition))
            return (ArtifactEntryKey(entry.Resolution.Id, target.Id, chooseOpponent: true), BlackViseRecipe.EntryPrompt,
                BlackViseOpponents(state, entry.Controller));
        return null;
    }

    private bool OfferArtifactEntryChoice(EffectContext context, StackEntry entry)
    {
        if (ArtifactEntryTarget(context.State, entry) is not { } target
            || DescribeArtifactEntryChoice(context.State, entry, target) is not { Options.Length: > 0 } choice) return false;
        var question = context.Runtime.NewDecisionId();
        entry.Resolution.SuspendForDecision(question);
        context.State.PushStack(entry);
        context.Runtime.CreateDecision(new DecisionRequest(question, entry.Controller, DecisionKind.ChooseOne, choice.Prompt,
            choice.Options, abilityId: choice.Key));
        return true;
    }

    private DecisionValidation ValidateArtifactEntryChoice(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        return state.Stack.LastOrDefault() is { } entry && entry.Resolution.SuspendedDecision == request.Id
            && entry.Controller == request.Player && ArtifactEntryTarget(state, entry) is { } target
            && DescribeArtifactEntryChoice(state, entry, target) is { } choice && request.AbilityId == choice.Key
            && request.Kind == DecisionKind.ChooseOne && request.Prompt == choice.Prompt
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival && request.Options.SequenceEqual(choice.Options)
            ? DecisionValidation.Ok : DecisionValidation.Fail(IsViseArtifactEntryQuestion(request.AbilityId)
                ? "That Black Vise entry choice is no longer available."
                : "That artifact's creature-type entry choice is no longer available.");
    }

    private DecisionValidation ApplyArtifactEntryChoice(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateArtifactEntryChoice(state, request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        var entry = state.PopStack()!;
        var target = state.Cards.Get(entry.Resolution.Targets[0]);
        if (IsViseArtifactEntryQuestion(request.AbilityId)) BlackViseRecipe.ChooseOpponent(target, answer.SelectedOptionIds[0]);
        else CreatureTypeChoice.Choose(state, target.Id, answer.SelectedOptionIds[0]);
        target.Controller = entry.Controller;
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        // The choice is bound before the move publishes the new battlefield object. Execute only the return.
        EffectExecutor.Execute(entry.Resolution.Ability.Effects[0], new EffectContext(state, entry.Controller, entry.Resolution, runtime));
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private void ReconcileViseArtifactEntryChoice(MatchState state, IEffectRuntime runtime)
    {
        // A surviving caster still returns their own artifact, with the current opposing seats.
        // If the caster left, normal stack cleanup removes their spell and retires the question.
        if (state.Stack.LastOrDefault() is not { } entry || entry.Resolution.SuspendedDecision is not { } id
            || state.FindPendingDecision(id) is not { } request || !IsViseArtifactEntryQuestion(request.AbilityId)
            || request.Player != entry.Controller || ArtifactEntryTarget(state, entry) is not { } target
            || DescribeArtifactEntryChoice(state, entry, target) is not { } choice || choice.Key != request.AbilityId) return;
        if (choice.Options.Length == 0)
        {
            state.RemovePendingDecision(id);
            state.PopStack();
            CompleteResolution(state, entry, runtime);
        }
        else if (!request.Options.SequenceEqual(choice.Options))
            state.ReplacePendingDecisions(state.PendingDecisions.Select(other => other.Id == id
                ? new DecisionRequest(id, request.Player, DecisionKind.ChooseOne, choice.Prompt, choice.Options, abilityId: choice.Key)
                : other).ToArray());
    }

    private void RetireDepartedArtifactEntryChoice(MatchState state, StackEntry entry)
    {
        var resolution = entry.Resolution;
        // The graveyard has already been cleared for a departing owner. Bind cleanup to the
        // parked spell and its exact choice, without requiring the removed target or answering it.
        if (!ArtifactReanimationRecipe.IsProgram(resolution.Ability) || resolution.Targets is not [var target]
            || resolution.SuspendedDecision is not { } id || state.FindPendingDecision(id) is not { } request
            || request.Player != entry.Controller || request.Kind != DecisionKind.ChooseOne
            || !IsArtifactEntryQuestion(request.AbilityId)
            || request.AbilityId != ArtifactEntryKey(resolution.Id, target, IsViseArtifactEntryQuestion(request.AbilityId))) return;

        state.RemovePendingDecision(id);
        ForgetAuraTargetLock(resolution.Id);
    }

    private void CaptureArtifactReanimationState(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack.Where(entry => ArtifactReanimationRecipe.IsProgram(entry.Resolution.Ability)))
        {
            CaptureFixedSpellPayment(entry, counters, ArtifactReanimationPaymentKey(entry.Id.Value));
            // Save an explicit zero for a spell not in its entry phase, so deleting the continuation
            // rows cannot silently turn a suspended spell back into an ordinary queued spell.
            var resolution = entry.Resolution;
            counters[ArtifactEntryQuestionKey(entry.Id.Value)] = resolution.SuspendedDecision?.Value ?? 0;
            if (resolution.SuspendedDecision is not null)
                counters[ArtifactEntryTargetCounter] = resolution.Targets[0].Value;
        }
    }

    private bool HasValidArtifactReanimationResolution(MatchSnapshot.SnapshotState state,
        MatchSnapshot.SnapshotStackEntry entry, CardDefinition source, ICardAbility ability)
    {
        try
        {
            var saved = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            return saved is { Id.Value: > 0, Source.Value: > 0, ChosenModes.Count: 0, Targets: [var target] }
                && saved.Id.Value == entry.Ability && saved.Source.Value == entry.SourceCard && saved.Controller == entry.Controller
                && SpellRestrictionRecipe.HasPrintedTargets(ability, saved.Targets, saved.StackTargets, saved.PlayerTargets)
                && target.IsValid && SavedGraveyardTargetOrderMatches(state, target)
                && state.ModuleCounters.ContainsKey(AuraTargetLockKey(saved.Id, 0))
                && !state.ModuleCounters.ContainsKey(AuraTargetLockKey(saved.Id, 1))
                && state.ModuleCounters.TryGetValue(ArtifactEntryQuestionKey(entry.Id), out var question)
                && (saved.SuspendedDecisionId is null ? question == 0
                    : question > 0 && saved.SuspendedDecisionId == question && ReferenceEquals(entry, state.Stack.LastOrDefault()))
                && HasValidFixedSpellPayment(state, entry, source, ArtifactReanimationPaymentKey(entry.Id));
        }
        catch (JsonException) { return false; }
    }

    private bool TryValidateArtifactEntrySnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var top = state.Stack.LastOrDefault();
        var question = top is null ? 0 : state.ModuleCounters.GetValueOrDefault(ArtifactEntryQuestionKey(top.Id));
        var target = new CardInstanceId(state.ModuleCounters.GetValueOrDefault(ArtifactEntryTargetCounter));
        var requests = state.PendingDecisions.Where(row => IsArtifactEntryQuestion(row.AbilityId)).ToArray();
        if (question == 0 && target.Value == 0 && requests.Length == 0) return true;
        error = "The Magic snapshot contains an invalid artifact reanimation entry choice.";
        try
        {
            // Spell preflight has already bound the registered program, payment, target shape and graveyard order.
            if (question <= 0 || question >= state.NextDecisionId || !target.IsValid || requests is not [var request]
                || state.PendingDecisions.Count != 1 || top is not { Kind: StackItemKind.Spell, Countered: false } entry
                || ParseCardAbility(entry.AbilityJson) is not { } ability || !ArtifactReanimationRecipe.IsProgram(ability)
                || state.Cards.Where(card => card.Id == entry.SourceCard).ToArray() is not [var source]
                || source.IsToken || !SavedPhysicalSpellPlacementMatches(state, source)
                || ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default) is not
                    { SuspendedDecisionId: { } suspended, Targets: [var locked] } resolution
                || suspended != question || locked != target || state.ModuleCounters.GetValueOrDefault(ArtifactReanimationPaymentKey(entry.Id), -1) != 0
                || request.Id != question || request.Player != entry.Controller || request.Kind != nameof(DecisionKind.ChooseOne)
                || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival
                || !state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                || !state.ModuleCounters.TryGetValue(AuraTargetLockKey(resolution.Id, 0), out var incarnation)
                || incarnation != state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(target))
                || state.Cards.FirstOrDefault(card => card.Id == target.Value) is not { IsToken: false, IsFaceDown: false } artifact
                || artifact.Owner != entry.Controller || artifact.Zone != ZoneId.Of(ZoneKind.Graveyard, entry.Controller)
                || _pool.Find(artifact.DefinitionId) is not { } definition) return false;

            // Derive the type of question from the locked physical target, not the saved prompt or key.
            var chooseOpponent = BlackViseRecipe.Matches(definition);
            if (request.AbilityId != ArtifactEntryKey(resolution.Id, target, chooseOpponent)) return false;
            if (chooseOpponent)
            {
                if (request.Prompt != BlackViseRecipe.EntryPrompt || !SavedBlackViseOpponentOptionsMatch(state, request)) return false;
            }
            else if (!ChosenTypeEntry.HasProgram(definition) || request.Prompt != ChosenTypeEntry.Prompt
                || request.OptionsJson is null || JsonSerializer.Deserialize<DecisionOption[]>(request.OptionsJson) is not { } options
                || !options.SequenceEqual(ChosenTypeEntry.Options(target))) return false;
        }
        catch (JsonException) { return false; }
        error = null;
        return true;
    }
}
