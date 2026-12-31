// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string VerduranChoicePrefix = "magic.verduran-enchantress.draw:";
    private const string SolemnChoicePrefix = "magic.solemn-simulacrum.draw:";
    private const string VerduranDecisionCounter = "magic.verduran-enchantress.question";
    private const string VerduranDrawPrompt = "Draw a card for Verduran Enchantress?";
    private const string SolemnDrawPrompt = "Draw a card for Solemn Simulacrum?";
    private static DecisionOption[] OptionalTriggerDrawOptions() => [new("draw", "Draw a card"), new(DecisionOptions.Decline, "Don't draw")];
    private static bool IsOptionalTriggerDrawChoice(string? key) => key?.StartsWith(VerduranChoicePrefix, StringComparison.Ordinal) == true
        || key?.StartsWith(SolemnChoicePrefix, StringComparison.Ordinal) == true;
    private static bool IsSolemnDraw(StackEntry entry) => SolemnSimulacrumRecipe.DeathSource(entry.Resolution.Ability) is not null;
    private static string OptionalTriggerDrawPrompt(StackEntry entry) => IsSolemnDraw(entry) ? SolemnDrawPrompt : VerduranDrawPrompt;
    private static string OptionalTriggerDrawKey(StackEntry entry) => FormattableString.Invariant(
        $"{(IsSolemnDraw(entry) ? SolemnChoicePrefix : VerduranChoicePrefix)}{entry.Resolution.Id.Value}");
    private static bool IsOptionalTriggerDraw(StackEntry entry) => entry is { Kind: StackItemKind.TriggeredAbility, Countered: false }
        && (VerduranEnchantressRecipe.IsTrigger(entry.Resolution.Ability) || IsSolemnDraw(entry));

    private static bool IsOptionalTriggerDrawContinuation(StackEntry entry, DecisionRequest q) => IsOptionalTriggerDraw(entry)
        && entry.Resolution.SuspendedDecision == q.Id && q.Player == entry.Controller
        && (q.AbilityId == OptionalTriggerDrawKey(entry) || IsCommanderDrawReplacementContinuation(entry, q));

    private static void BeginOptionalTriggerDrawChoice(EffectContext context, StackEntry entry)
    {
        var id = context.Runtime.NewDecisionId();
        entry.Resolution.SuspendForDecision(id);
        context.State.PushStack(entry);
        context.Runtime.CreateDecision(new DecisionRequest(id, entry.Controller, DecisionKind.YesNo, OptionalTriggerDrawPrompt(entry),
            OptionalTriggerDrawOptions(), abilityId: OptionalTriggerDrawKey(entry)));
    }

    private DecisionValidation ValidateOptionalTriggerDrawChoice(MatchState state, DecisionRequest q, DecisionAnswer answer)
    {
        if (state.Stack.LastOrDefault() is not { } entry || !IsOptionalTriggerDrawContinuation(entry, q)
            || !ValidOptionalTriggerDrawQuestionShape(q, OptionalTriggerDrawPrompt(entry)) || !q.Options.SequenceEqual(OptionalTriggerDrawOptions())
            || state.Player(q.Player).HasLost || IsMatchConcluded(state))
            return DecisionValidation.Fail("This optional trigger draw choice is no longer available.");
        return DecisionValidator.Validate(q, answer);
    }

    private DecisionValidation ApplyOptionalTriggerDrawChoice(MatchState state, DecisionRequest q, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateOptionalTriggerDrawChoice(state, q, answer);
        if (!validation.Success) return validation;
        var entry = state.PopStack()!;
        state.RemovePendingDecision(q.Id);
        runtime.Emit(new DecisionMadeEvent(q.Id, q.Player, q.Kind.ToString()));
        if (answer.SelectedOptionIds[0] == DecisionOptions.Decline) CompleteResolution(state, entry, runtime);
        else
        {
            var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
            // Start the ordinary one-draw continuation only after the controller opts in.
            if (Commander is not null) ContinueCommanderFixedDraws(context, entry, 1, physicalSourceOwner: null);
            else ExecuteResolutionEffects(entry.Resolution.Ability.Effects, context, entry);
        }
        return DecisionValidation.Ok;
    }

    private bool RetireDepartedOptionalTriggerDraw(MatchState state)
    {
        if (state.Stack.LastOrDefault() is not { } entry || entry.Resolution.SuspendedDecision is not { } id
            || state.FindPendingDecision(id) is not { } q || !IsOptionalTriggerDrawContinuation(entry, q)) return false;
        var terminal = IsMatchConcluded(state);
        if (!terminal && !state.Player(q.Player).HasLost) return false;
        state.RemovePendingDecision(id);
        state.PopStack();
        return terminal;
    }

    private static void CaptureOptionalTriggerDrawDecision(MatchState state, IDictionary<string, long> counters)
    {
        // There is only one resolving stack entry. Preserve the existing marker key for old saves.
        if (state.Stack.LastOrDefault() is { } entry && IsOptionalTriggerDraw(entry) && entry.Resolution.SuspendedDecision is { } id)
            counters[VerduranDecisionCounter] = id.Value;
    }

    private static bool ValidOptionalTriggerDrawQuestionShape(DecisionRequest request, string prompt) => request.Kind == DecisionKind.YesNo
        && request.Prompt == prompt && request.MinSelections == 1 && request.MaxSelections == 1
        && !request.RequiresOrdering && request.MoveToZone is null && !request.TapOnArrival;

    private bool TryValidateOptionalTriggerDrawSnapshot(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting)
    {
        bool ValidSource(string printing, long source, PlayerId controller) => source > 0 && source < state.NextCardId
            && _pool.Find(printing) is { } definition && (definition.Name == SolemnSimulacrumRecipe.Name
                ? SolemnSimulacrumRecipe.Accept(_pool, definition) : VerduranEnchantressRecipe.Accept(_pool, definition))
            && state.Players.Any(player => player.Id == controller.Value && !player.HasLost) && state.TurnOrder.Contains(controller.Value)
            && (HasSavedEntrySource(state, source, printing) || HasSavedEntryDeparture(state, source, printing, controller))
            && SavedTriggerSourcePlacementMatches(state, source);

        static string? DrawSource(ICardAbility ability) => VerduranEnchantressRecipe.TriggerSource(ability)
            ?? SolemnSimulacrumRecipe.DeathSource(ability);

        if (waiting.Any(p => DrawSource(p.Ability) is { } printing
            && (p.Targets.Count != 0 || p.EventSubjects.Count != 0 || p.TargetDecisionId is not null
                || p.EventController is not null || !ValidSource(printing, p.Source.Value, p.Controller)))) return false;
        var hasMarker = state.ModuleCounters.TryGetValue(VerduranDecisionCounter, out var marker);
        var found = false;
        try
        {
            foreach (var saved in state.Stack)
            {
                if (ParseCardAbility(saved.AbilityJson) is not { } ability
                    || DrawSource(ability) is not { } printing) continue;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is not { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0, EventController: null }
                    || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || saved.Kind != StackItemKind.TriggeredAbility || !ValidSource(printing, saved.SourceCard, saved.Controller)
                    || state.PendingPayments.Any(p => p.ResolutionId == saved.Ability)) return false;
                if (plain.SuspendedDecisionId is not { } id) continue;
                var survivors = state.Players.Where(p => !p.HasLost).Select(p => new PlayerId(p.Id)).ToArray();
                if (found || !hasMarker || marker != id || id <= 0 || id >= state.NextDecisionId || saved.Countered
                    || !ReferenceEquals(saved, state.Stack.LastOrDefault()) || state.PendingDecisions is not [var q]
                    || q.Id != id || q.Player != saved.Controller || q.Kind != nameof(DecisionKind.YesNo)
                    || state.PendingPayments.Count != 0 || MatchResolver.Resolve(state.Players.Count, survivors, Seating, Teams).Concluded)
                    return false;
                if (JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options) return false;
                var entry = ReadCommanderAbilityDrawEntry(saved, ability, plain);
                entry.Resolution.SuspendForDecision(new DecisionId(id));
                var request = new DecisionRequest(new DecisionId(id), q.Player, DecisionKind.YesNo, q.Prompt, options,
                    q.MinSelections, q.MaxSelections, q.AbilityId)
                    { MoveToZone = q.MoveToZone, RequiresOrdering = q.RequiresOrdering, TapOnArrival = q.TapOnArrival };
                if (IsOptionalTriggerDrawChoice(q.AbilityId))
                {
                    if (q.AbilityId != OptionalTriggerDrawKey(entry) || !ValidOptionalTriggerDrawQuestionShape(request, OptionalTriggerDrawPrompt(entry))
                        || !options.SequenceEqual(OptionalTriggerDrawOptions())) return false;
                }
                else if (Commander is null || !ValidOptionalTriggerDrawQuestionShape(request, CommanderHandReplacementPrompt)
                    || !TryReadCommanderDrawReplacement(entry, request, out var card, out var move, out _, out _, out _)
                    || !options.SequenceEqual(CommanderDrawReplacementOptions(card))
                    || !HasSavedCommanderDrawLibraryObject(state, q.Player, card, move)
                    || !SavedTriggerSourcePlacementMatches(state, card.Value)) return false;
                found = true;
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { return false; }
        return found || !hasMarker && !state.PendingDecisions.Any(q => IsOptionalTriggerDrawChoice(q.AbilityId)
            || q.Prompt is VerduranDrawPrompt or SolemnDrawPrompt);
    }
}
