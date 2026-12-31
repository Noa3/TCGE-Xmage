// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EachOpponentDiscardPrefix = "magic.each-opponent-discard:";
    private const string EachOpponentDiscardChoicePrefix = "magic.each-opponent-discard.choice:";
    private const string EachOpponentDiscardPrompt = "Choose a card to discard.";
    private readonly Dictionary<PlayerId, CardInstanceId> _eachOpponentDiscards = new();

    private static string EachOpponentDiscardKey(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{EachOpponentDiscardPrefix}{resolution.Value}");
    private static string EachOpponentDiscardChoiceKey(PlayerId player) =>
        FormattableString.Invariant($"{EachOpponentDiscardChoicePrefix}{player.Value}");
    private static bool IsEachOpponentDiscardQuestion(string? id) => id?.StartsWith(EachOpponentDiscardPrefix, StringComparison.Ordinal) == true;

    private static IEnumerable<PlayerId> DiscardSeatOrder(IEnumerable<PlayerId> seats, PlayerId active) =>
        seats.SkipWhile(seat => seat != active).Concat(seats.TakeWhile(seat => seat != active));

    private static DecisionOption DiscardOption(CardInstanceId id, string name) =>
        new(id.Value.ToString(CultureInfo.InvariantCulture), name, id);

    private static DecisionOption[] OpponentDiscardHand(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Select(id =>
            DiscardOption(id, state.Cards.GetDefinition(id).Name)).ToArray();

    private PlayerId NextOpponentDiscardChooser(MatchState state, PlayerId controller) => DiscardSeatOrder(state.TurnOrder, state.ActivePlayer)
        .Where(OpponentsOf(state, controller).Contains).FirstOrDefault(player => !_eachOpponentDiscards.ContainsKey(player)
            && state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Count != 0, PlayerId.None);

    private void StartEachOpponentDiscard(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        _eachOpponentDiscards.Clear();
        if (NextOpponentDiscardChooser(state, entry.Controller) is { IsValid: true } next)
        {
            state.PushStack(entry);
            PromptEachOpponentDiscard(state, entry, next, runtime);
        }
        else CompleteResolution(state, entry, runtime);
    }

    private static void PromptEachOpponentDiscard(MatchState state, StackEntry entry, PlayerId player, IEffectRuntime runtime)
    {
        var id = runtime.NewDecisionId();
        entry.Resolution.SuspendForDecision(id);
        runtime.CreateDecision(new DecisionRequest(id, player, DecisionKind.ChooseCard, EachOpponentDiscardPrompt,
            OpponentDiscardHand(state, player), 1, 1, EachOpponentDiscardKey(entry.Resolution.Id)));
    }

    private DecisionValidation ApplyEachOpponentDiscard(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var entry = state.Stack.LastOrDefault();
        if (entry is not { Kind: StackItemKind.TriggeredAbility, Countered: false }
            || EachOpponentDiscardEntryRecipe.Source(entry.Resolution.Ability) is null
            || entry.Resolution.SuspendedDecision != request.Id || EachOpponentDiscardKey(entry.Resolution.Id) != request.AbilityId
            || request.Player != NextOpponentDiscardChooser(state, entry.Controller)
            || request.Kind != DecisionKind.ChooseCard || request.MinSelections != 1 || request.MaxSelections != 1
            || !request.Options.SequenceEqual(OpponentDiscardHand(state, request.Player)))
            return DecisionValidation.Fail("That discard choice is no longer available.");
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        _eachOpponentDiscards.Add(request.Player, request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        ContinueEachOpponentDiscard(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private void ContinueEachOpponentDiscard(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        if (NextOpponentDiscardChooser(state, entry.Controller) is { IsValid: true } next)
        {
            PromptEachOpponentDiscard(state, entry, next, runtime);
            return;
        }
        // CR 101.4/101.4a: seal all hidden choices before any card is revealed or moved.
        var selected = DiscardSeatOrder(state.TurnOrder, state.ActivePlayer).Where(_eachOpponentDiscards.ContainsKey)
            .Where(player => state.Cards.TryGet(_eachOpponentDiscards[player]) is { } card
                && card.Zone == ZoneId.Of(ZoneKind.Hand, player))
            .Select(player => _eachOpponentDiscards[player]).ToArray();
        _eachOpponentDiscards.Clear();
        state.PopStack();
        runtime.DiscardCardsTogether(selected);
        CompleteResolution(state, entry, runtime);
    }

    private void ReconcileDepartedOpponentDiscards(MatchState state, IEffectRuntime runtime)
    {
        var request = state.PendingDecisions.FirstOrDefault(question => IsEachOpponentDiscardQuestion(question.AbilityId));
        if (request is null) return;
        var entry = state.Stack.LastOrDefault();
        if (entry is null || EachOpponentDiscardEntryRecipe.Source(entry.Resolution.Ability) is null
            || entry.Resolution.SuspendedDecision != request.Id)
        {
            state.RemovePendingDecision(request.Id);
            _eachOpponentDiscards.Clear();
            return;
        }
        if (ResolveOutcome(state).Concluded)
        {
            // The game ends immediately; sealed choices never become public discards.
            state.RemovePendingDecision(request.Id);
            _eachOpponentDiscards.Clear();
            state.PopStack();
            return;
        }
        foreach (var player in _eachOpponentDiscards.Keys.Where(player => state.Player(player).HasLost).ToArray())
            _eachOpponentDiscards.Remove(player);
        if (!state.Player(request.Player).HasLost) return;
        state.RemovePendingDecision(request.Id);
        ContinueEachOpponentDiscard(state, entry, runtime);
    }

    private void CaptureEachOpponentDiscardCounters(IDictionary<string, long> counters)
    {
        foreach (var (player, card) in _eachOpponentDiscards.OrderBy(pair => pair.Key.Value))
            counters[EachOpponentDiscardChoiceKey(player)] = card.Value;
    }

    private static bool TryReadEachOpponentDiscardCounters(IReadOnlyDictionary<string, long> counters,
        Dictionary<PlayerId, CardInstanceId> choices)
    {
        foreach (var (key, card) in counters)
        {
            if (!key.StartsWith(EachOpponentDiscardChoicePrefix, StringComparison.Ordinal)) continue;
            if (!int.TryParse(key[EachOpponentDiscardChoicePrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
                || key != EachOpponentDiscardChoiceKey(new PlayerId(seat)) || card <= 0) return false;
            if (!choices.TryAdd(new PlayerId(seat), new CardInstanceId(card))) return false;
        }
        return true;
    }

    private void RestoreEachOpponentDiscardCounters(IReadOnlyDictionary<string, long> counters)
    {
        _eachOpponentDiscards.Clear();
        if (!TryReadEachOpponentDiscardCounters(counters, _eachOpponentDiscards))
            throw new ArgumentException("The snapshot contains invalid opponent-wide discard choices.", nameof(counters));
    }

    private bool TryValidateEachOpponentDiscardSnapshot(MatchSnapshot.SnapshotState snapshot,
        IReadOnlyList<TriggerEngine.Pending> waiting, out string? error)
    {
        error = "The Magic snapshot contains an invalid opponent-wide discard binding.";
        var choices = new Dictionary<PlayerId, CardInstanceId>();
        if (!TryReadEachOpponentDiscardCounters(snapshot.ModuleCounters, choices)) return false;
        var questions = snapshot.PendingDecisions.Where(question => IsEachOpponentDiscardQuestion(question.AbilityId)).ToArray();

        bool ValidSource(string id, long source, PlayerId controller, ICardAbility ability, bool resolving = false) => source > 0
            && _pool.Find(id) is { } definition && EachOpponentDiscardEntryRecipe.Supports(definition, ability)
            && ImportedTextCoverage.AcceptEachOpponentDiscard(_pool, definition)
            && (resolving || snapshot.TurnOrder.Contains(controller.Value))
            && snapshot.Players.Any(player => player.Id == controller.Value && (resolving || !player.HasLost))
            && (HasSavedEntrySource(snapshot, source, id) || HasSavedEntryDeparture(snapshot, source, id, controller, resolving));
        foreach (var pending in waiting)
            if (EachOpponentDiscardEntryRecipe.Source(pending.Ability) is { } source
                && (pending.TargetDecisionId is not null || pending.Targets.Count != 0 || pending.EventSubjects.Count != 0
                    || !ValidSource(source, pending.Source.Value, pending.Controller, pending.Ability))) return false;

        var hasContinuation = false;
        try
        {
            foreach (var stack in snapshot.Stack)
            {
                if (ParseCardAbility(stack.AbilityJson) is not { } ability || EachOpponentDiscardEntryRecipe.Source(ability) is not { } id)
                    continue;
                if (stack.Kind != StackItemKind.TriggeredAbility
                    || ResolutionSerializer.DeserializeResolution(stack.ResolutionJson, JsonSerializerOptions.Default) is not
                        { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0 } resolution
                    || resolution.Source.Value != stack.SourceCard || resolution.Controller != stack.Controller || resolution.Id.Value != stack.Ability
                    || !ValidSource(id, stack.SourceCard, stack.Controller, ability, resolution.SuspendedDecisionId is not null))
                    return false;
                if (resolution.SuspendedDecisionId is not { } pending) continue;
                if (hasContinuation || snapshot.Stack.LastOrDefault() != stack || stack.Countered
                    || snapshot.PendingDecisions.Count != 1 || questions is not [var question]
                    || question.Id != pending || question.Id <= 0 || question.Id >= snapshot.NextDecisionId
                    || question.Kind != nameof(DecisionKind.ChooseCard) || question.Prompt != EachOpponentDiscardPrompt
                    || question.AbilityId != EachOpponentDiscardKey(resolution.Id) || question.MinSelections != 1 || question.MaxSelections != 1
                    || question.RequiresOrdering || question.MoveToZone is not null || question.TapOnArrival
                    || !ValidEachOpponentDiscardChoices(snapshot, stack.Controller, question, choices)) return false;
                hasContinuation = true;
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or KeyNotFoundException) { return false; }
        if (!hasContinuation && (questions.Length != 0 || choices.Count != 0)) return false;
        error = null;
        return true;
    }

    private bool ValidEachOpponentDiscardChoices(MatchSnapshot.SnapshotState snapshot, PlayerId controller,
        MatchSnapshot.SnapshotDecision question, IReadOnlyDictionary<PlayerId, CardInstanceId> choices)
    {
        if (EntryTargetProjection(snapshot) is not { } state) return false;
        var hands = new List<(PlayerId Seat, List<long> Order)>();
        var opponents = OpponentsOf(state, controller);
        foreach (var seat in DiscardSeatOrder(snapshot.TurnOrder.Select(id => new PlayerId(id)), snapshot.ActivePlayer)
                     .Where(opponents.Contains))
        {
            var handId = ZoneId.Of(ZoneKind.Hand, seat);
            if (snapshot.Zones.Where(zone => zone.Kind == handId.Kind && zone.Owner == handId.Owner && zone.Slot == handId.Slot)
                    .ToArray() is not [var hand] || hand.Order is null) return false;
            // Restore uses the saved order and card records independently. Both must describe the same hand.
            var cards = snapshot.Cards.Where(card => card.Zone == handId).ToArray();
            if (hand.Order.Count != cards.Length || cards.Any(card => card.IsToken)
                || !hand.Order.ToHashSet().SetEquals(cards.Select(card => card.Id))) return false;
            if (hand.Order.Count != 0) hands.Add((seat, hand.Order));
        }
        if (choices.Count >= hands.Count || question.Player != hands[choices.Count].Seat
            || !hands.Take(choices.Count).All(hand => choices.TryGetValue(hand.Seat, out var id)
                && hand.Order.Contains(id.Value))) return false;
        return question.OptionsJson is not null && JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson) is { } options
            && options.SequenceEqual(hands[choices.Count].Order.Select(id => new CardInstanceId(id))
                .Select(id => DiscardOption(id, state.Cards.GetDefinition(id).Name)));
    }
}
