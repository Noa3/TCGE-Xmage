// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string TwiddleChoicePrefix = "magic.twiddle-choice:";
    private const string TwiddleSnapshotPrefix = "magic.twiddle:";
    private const string TwiddlePrompt = "Twiddle: What do you want to do to the targeted permanent?";
    private const string TwiddleTap = "tap";
    private const string TwiddleUntap = "untap";

    private static bool IsTwiddleQuestion(string? key) => key?.StartsWith(TwiddleChoicePrefix, StringComparison.Ordinal) == true;
    private static string TwiddleKey(AbilityInstanceId ability) => FormattableString.Invariant($"{TwiddleChoicePrefix}{ability.Value}");
    private static string TwiddleSnapshotKey(long entry, string field) => FormattableString.Invariant($"{TwiddleSnapshotPrefix}{entry}:{field}");

    private static DecisionOption[] TwiddleOptions(CardInstance target) =>
        [target.IsTapped ? new(TwiddleUntap, "Untap it.", target.Id) : new(TwiddleTap, "Tap it.", target.Id),
            new(DecisionOptions.Decline, "Do nothing.")];

    private void BeginTwiddleChoice(EffectContext context, StackEntry entry)
    {
        // The ordinary targeted-spell resolver has already checked CR 608.2b. CR 608.2d
        // now permits only the action possible on that object, or declining the instruction.
        var state = context.State;
        var target = state.Cards.Get(entry.Resolution.Targets[0]);
        var id = context.Runtime.NewDecisionId();
        entry.Resolution.SuspendForDecision(id);
        state.PushStack(entry);
        state.PriorityPlayer = PlayerId.None;
        context.Runtime.CreateDecision(new DecisionRequest(id, entry.Controller, DecisionKind.ChooseOne,
            TwiddlePrompt, TwiddleOptions(target), 1, 1, TwiddleKey(entry.Resolution.Id)));
    }

    private static StackEntry? TwiddleEntryFor(MatchState state, DecisionRequest request) =>
        state.Stack.LastOrDefault() is { Kind: StackItemKind.Spell, Countered: false } entry
        && TwiddleRecipe.IsProgram(entry.Resolution.Ability) && entry.Resolution.SuspendedDecision == request.Id
        && entry.Controller == request.Player && request.AbilityId == TwiddleKey(entry.Resolution.Id) ? entry : null;

    private bool TwiddleTargetIsLegal(MatchState state, AbilityResolution resolution) =>
        resolution.Targets is [var target] && _auraTargetLocks.ContainsKey(resolution.Id)
        && AuraTargetsHoldTheirIncarnation(resolution)
        && ValidateTargets(state, resolution.Ability.Targets, resolution.Targets, [], resolution.Controller).Accepted
        && !HasColorProtectedSpellTarget(state, resolution.Source, [target]);

    private bool IsValidTwiddleChoice(MatchState state, DecisionRequest request) =>
        TwiddleEntryFor(state, request) is { } entry && !IsMatchConcluded(state)
        && TwiddleTargetIsLegal(state, entry.Resolution)
        && request.Options.SequenceEqual(TwiddleOptions(state.Cards.Get(entry.Resolution.Targets[0])));

    private DecisionValidation ApplyTwiddleChoice(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var entry = TwiddleEntryFor(state, request)!; // Bound and validated before execution.
        var target = entry.Resolution.Targets[0];
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        switch (answer.SelectedOptionIds[0])
        {
            case TwiddleTap: runtime.Tap(target); break;
            case TwiddleUntap: runtime.Untap(target); break;
        }
        CompleteResolution(state, entry, runtime);
        GivePriority(state, state.PriorityChainStart, runtime);
        return DecisionValidation.Ok;
    }

    private void ReconcileTwiddleDeparture(MatchState state, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault() is not { } entry || entry.Resolution.SuspendedDecision is not { } id
            || state.FindPendingDecision(id) is not { } request || TwiddleEntryFor(state, request) != entry) return;
        var terminal = IsMatchConcluded(state);
        var chooserLost = state.Player(entry.Controller).HasLost;
        var spell = state.Cards.TryGet(entry.SourceCard);
        var sourceOwnerLost = spell is not null && state.Player(spell.Owner).HasLost;
        var target = state.Cards.TryGet(entry.Resolution.Targets[0]);
        if (!terminal && !chooserLost && !sourceOwnerLost && target is not null && !state.Player(target.Owner).HasLost) return;

        state.RemovePendingDecision(id);
        state.PopStack();
        if (terminal || chooserLost || sourceOwnerLost)
        {
            ForgetAuraTargetLock(entry.Resolution.Id);
            if (spell is { Zone.Kind: ZoneKind.Stack }) RemoveDepartedCardFromGame(state, spell);
        }
        else CompleteResolution(state, entry, runtime); // The only object to act on is leaving the game.
        if (terminal) _terminalResolutionDeparture = state;
        else GivePriority(state, state.ActivePlayer, runtime);
    }

    private void CaptureTwiddleState(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack.Where(entry => TwiddleRecipe.IsProgram(entry.Resolution.Ability)))
        {
            counters[TwiddleSnapshotKey(entry.Id.Value, "target")] = entry.Resolution.Targets[0].Value;
            counters[TwiddleSnapshotKey(entry.Id.Value, "choice")] = entry.Resolution.SuspendedDecision?.Value ?? 0;
            CaptureFixedSpellPayment(entry, counters, TwiddleSnapshotKey(entry.Id.Value, "payment"));
        }
    }

    private bool TryValidateTwiddleState(MatchSnapshot.SnapshotState state, out string? error)
    {
        if (HasValidTwiddleState(state)) { error = null; return true; }
        error = "The Magic snapshot contains an invalid Twiddle target, payment or continuation.";
        return false;
    }

    private bool HasValidTwiddleState(MatchSnapshot.SnapshotState state)
    {
        var keys = state.ModuleCounters.Keys.Where(key => key.StartsWith(TwiddleSnapshotPrefix, StringComparison.Ordinal)).ToHashSet();
        var questions = state.PendingDecisions.Where(question => IsTwiddleQuestion(question.AbilityId)).ToArray();
        var foundChoice = false;
        try
        {
            foreach (var entry in state.Stack)
            {
                var source = state.Cards.FirstOrDefault(card => card.Id == entry.SourceCard);
                var ability = ParseCardAbility(entry.AbilityJson);
                if (!TwiddleRecipe.IsPrinting(source?.DefinitionId) && !TwiddleRecipe.IsProgram(ability)) continue;
                var id = new AbilityInstanceId(entry.Ability);
                if (source is not { IsFaceDown: false, IsToken: false } || !TwiddleRecipe.IsPrinting(source.DefinitionId)
                    || source.Controller != entry.Controller || !HasUniqueSavedPhysicalSpell(state, entry, source)
                    || _pool.Find(source.DefinitionId) is not { } definition || !TwiddleRecipe.Accept(_pool, definition)
                    || !ReferenceEquals(_pool.SpellEntryOf(source.DefinitionId), ability)
                    || !HasSingleLockedCardTarget(entry, id, StackItemKind.Spell, requireSourceBinding: true, allowSuspension: true)
                    || !state.ModuleCounters.TryGetValue(AuraTargetLockKey(id, 0), out var incarnation)
                    || state.ModuleCounters.ContainsKey(AuraTargetLockKey(id, 1))) return false;

                var saved = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default)!;
                var target = saved.Targets[0];
                var choice = saved.SuspendedDecisionId ?? 0;
                var payment = TwiddleSnapshotKey(entry.Id, "payment");
                bool Matches(string field, long value) => keys.Remove(TwiddleSnapshotKey(entry.Id, field))
                    && state.ModuleCounters[TwiddleSnapshotKey(entry.Id, field)] == value;
                if (!Matches("target", target.Value) || !Matches("choice", choice) || !keys.Remove(payment)
                    || !HasValidFixedSpellPayment(state, entry, definition, payment)) return false;
                if (saved.SuspendedDecisionId is null) continue; // Legitimately stale queued targets still restore.

                if (foundChoice || questions is not [var q] || state.PendingDecisions.Count != 1
                    || !ReferenceEquals(entry, state.Stack.LastOrDefault()) || entry.Countered || state.ModuleCounters[payment] != 0
                    || choice <= 0 || choice >= state.NextDecisionId || q.Id != choice || q.Player != entry.Controller
                    || q.Kind != nameof(DecisionKind.ChooseOne) || q.AbilityId != TwiddleKey(id) || q.Prompt != TwiddlePrompt
                    || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival
                    || state.PriorityPlayer != PlayerId.None
                    || !state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                    || !state.Players.Any(player => player.Id == source.Owner.Value && !player.HasLost)
                    || state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(target)) != incarnation
                    || PlacementCount(state, target.Value) != 1
                    || !state.Zones.Any(zone => zone is { Kind: ZoneKind.Battlefield, Owner: null, Slot: 0 } && zone.Order.Contains(target.Value))
                    || EntryTargetProjection(state) is not { } projected || IsMatchConcluded(projected)
                    || projected.Cards.TryGet(target) is not { } card
                    || !projected.TryGetPlayer(card.Owner, out var owner) || owner.HasLost
                    || !ValidateTargets(projected, ability!.Targets, [target], [], entry.Controller).Accepted
                    || HasColorProtectedSpellTarget(projected, new CardInstanceId(entry.SourceCard), [target])
                    || q.OptionsJson is null || JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options
                    || !options.SequenceEqual(TwiddleOptions(card))) return false;
                foundChoice = true;
            }
        }
        catch (JsonException) { return false; }
        return keys.Count == 0 && questions.Length == (foundChoice ? 1 : 0);
    }
}
