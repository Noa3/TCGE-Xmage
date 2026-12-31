// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private enum BalancePhase { Queued, Lands, OrderLands, Hands, OrderHands, Creatures, OrderCreatures }
    private sealed class BalanceRun(long id, CardInstanceId source, PlayerId owner, PlayerId controller)
    {
        public long Id { get; } = id;
        public CardInstanceId Source { get; } = source;
        public PlayerId Owner { get; } = owner;
        public PlayerId Controller { get; } = controller;
        public BalancePhase Phase { get; set; }
        public int Minimum { get; set; }
        // During selections these are only explicit answers. During ordering they are outstanding arrivals by owner.
        public Dictionary<PlayerId, CardInstanceId[]> Picks { get; } = new();
    }

    private readonly Dictionary<long, BalanceRun> _balances = new();
    private const string BalanceChoicePrefix = "magic.balance.choose:";
    private const string BalanceOrderPrefix = "magic.balance.order:";
    private static bool IsBalanceChoice(string? key) => key?.StartsWith(BalanceChoicePrefix, StringComparison.Ordinal) == true;
    private static bool IsBalanceOrder(string? key) => key?.StartsWith(BalanceOrderPrefix, StringComparison.Ordinal) == true;
    private static bool Ordering(BalancePhase phase) => phase is BalancePhase.OrderLands or BalancePhase.OrderHands or BalancePhase.OrderCreatures;
    private static string BalanceQuestionKey(BalanceRun run) => FormattableString.Invariant(
        $"{(Ordering(run.Phase) ? BalanceOrderPrefix : BalanceChoicePrefix)}{run.Id}:{run.Phase}");

    private sealed record BalanceSeat(PlayerId Player, CardInstanceId[] Cards, int Count)
    {
        public bool MustChoose => Count > 0 && Count < Cards.Length;
    }

    private static BalanceSeat[] BalanceSeats(MatchState state, BalanceRun run) =>
        DiscardSeatOrder(state.TurnOrder, state.ActivePlayer).Where(p => !state.Player(p).HasLost).Select(p =>
        {
            var hand = run.Phase == BalancePhase.Hands;
            var cards = (hand ? state.Zone(ZoneId.Of(ZoneKind.Hand, p)).Order.Where(id => !state.Cards.Get(id).IsToken)
                : state.Battlefields.Where(card => card.Controller == p && HasCurrentType(state, card.Id,
                    run.Phase == BalancePhase.Lands ? MagicCardTypes.Land : MagicCardTypes.Creature)).Select(card => card.Id))
                .OrderBy(id => id.Value).ToArray();
            int keep = Math.Min(cards.Length, run.Minimum);
            return new BalanceSeat(p, cards, hand ? cards.Length - keep : keep);
        }).ToArray();

    private static string BalanceLabel(MatchState state, CardInstanceId id) =>
        FormattableString.Invariant($"{MagicCardNames.Name(state, state.Cards.Get(id))} ({id.Value})");

    private static DecisionRequest? BalanceQuestion(MatchState state, BalanceRun run, BalanceSeat[] seats, DecisionId id)
    {
        var seat = seats.FirstOrDefault(s => s.MustChoose && !run.Picks.ContainsKey(s.Player));
        if (seat is null) return null;
        var hand = run.Phase == BalancePhase.Hands;
        var prompt = run.Phase switch
        {
            BalancePhase.Lands => "Balance: choose lands to keep.",
            BalancePhase.Hands => "Balance: choose cards to discard.",
            _ => "Balance: choose creatures to keep.",
        };
        // CR 101.4a/b: later seats know earlier PUBLIC choices, never the identities of sealed hand choices.
        if (!hand)
            foreach (var prior in seats.TakeWhile(s => s.Player != seat.Player))
            {
                var kept = prior.MustChoose ? run.Picks[prior.Player] : prior.Cards.Take(prior.Count);
                prompt += $" {prior.Player} keeps: {string.Join(", ", kept.Select(card => BalanceLabel(state, card)))}.";
            }
        return new(id, seat.Player, DecisionKind.ChooseCard, prompt,
            seat.Cards.Select(card => DiscardOption(card, BalanceLabel(state, card))).ToArray(),
            seat.Count, seat.Count, BalanceQuestionKey(run));
    }

    private static bool SameBalanceQuestion(DecisionRequest q, DecisionRequest? expected) => expected is not null
        && q.Id == expected.Id && q.Player == expected.Player && q.Kind == expected.Kind && q.AbilityId == expected.AbilityId
        && q.Prompt == expected.Prompt && q.MinSelections == expected.MinSelections && q.MaxSelections == expected.MaxSelections
        && !q.RequiresOrdering && q.MoveToZone is null && !q.TapOnArrival && q.Options.SequenceEqual(expected.Options);

    private bool HasResolvingBalance(MatchState state) => state.Stack.LastOrDefault() is { } entry
        && _balances.TryGetValue(entry.Ability.Value, out var run) && run.Phase != BalancePhase.Queued;

    private void StartBalance(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        state.PushStack(entry); // The same already-paid object remains parked across all instructions.
        BeginBalancePhase(state, entry, _balances[entry.Resolution.Id.Value], BalancePhase.Lands, runtime);
    }

    private void BeginBalancePhase(MatchState state, StackEntry entry, BalanceRun run, BalancePhase phase, IEffectRuntime runtime)
    {
        run.Phase = phase;
        run.Picks.Clear();
        run.Minimum = BalanceSeats(state, run).Min(seat => seat.Cards.Length);
        ContinueBalance(state, entry, run, runtime);
    }

    private void ContinueBalance(MatchState state, StackEntry entry, BalanceRun run, IEffectRuntime runtime)
    {
        var seats = BalanceSeats(state, run);
        if (seats.Any(s => s.MustChoose && !run.Picks.ContainsKey(s.Player)))
        {
            var question = BalanceQuestion(state, run, seats, runtime.NewDecisionId())!;
            entry.Resolution.SuspendForDecision(question.Id);
            runtime.CreateDecision(question);
            return;
        }
        var hand = run.Phase == BalancePhase.Hands;
        var victims = seats.SelectMany(seat =>
        {
            var selected = seat.MustChoose ? run.Picks[seat.Player] : seat.Cards.Take(seat.Count);
            return hand ? selected : seat.Cards.Except(selected);
        }).ToArray();
        var before = victims.Select(id => (id, state.Cards.Get(id).Owner)).ToArray();
        if (hand) runtime.DiscardCardsTogether(victims);
        else SacrificeBalanceGroup(state, victims, runtime);
        run.Picks.Clear();
        RecordGraveyardArrivals(state, before);
        run.Phase = run.Phase switch { BalancePhase.Lands => BalancePhase.OrderLands,
            BalancePhase.Hands => BalancePhase.OrderHands, _ => BalancePhase.OrderCreatures };
        run.Minimum = 0;
        if (_graveyardOrders.Count == 0) ContinueAfterBalanceOrder(state, entry, run, runtime);
        else
        {
            foreach (var (owner, group) in _graveyardOrders) run.Picks.Add(owner, group);
            _graveyardOrderResolution = run.Id;
            ContinueGraveyardOrders(state, runtime);
        }
    }

    private void ContinueAfterBalanceOrder(MatchState state, StackEntry entry, BalanceRun run, IEffectRuntime runtime)
    {
        if (run.Phase is BalancePhase.OrderLands or BalancePhase.OrderHands)
            BeginBalancePhase(state, entry, run, run.Phase == BalancePhase.OrderLands ? BalancePhase.Hands : BalancePhase.Creatures, runtime);
        else
        {
            _balances.Remove(run.Id);
            state.PopStack();
            CompleteResolution(state, entry, runtime);
            // The last APNAP answer, not the opening priority pass, completed this resolution.
            if (entry.Resolution.SuspendedDecision is not null) GivePriority(state, state.ActivePlayer, runtime);
        }
    }

    private DecisionValidation ValidateBalanceChoice(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        if (state.Stack.LastOrDefault() is not { Countered: false } entry || entry.Resolution.SuspendedDecision != request.Id
            || !_balances.TryGetValue(entry.Resolution.Id.Value, out var run) || !IsBalanceChoice(request.AbilityId)
            || Ordering(run.Phase) || !SameBalanceQuestion(request, BalanceQuestion(state, run, BalanceSeats(state, run), request.Id)))
            return DecisionValidation.Fail("This Balance choice is no longer current.");
        return DecisionValidator.Validate(request, answer);
    }

    private DecisionValidation ApplyBalanceChoice(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = ValidateBalanceChoice(state, request, answer);
        if (!valid.Success) return valid;
        var entry = state.Stack[^1];
        var run = _balances[entry.Resolution.Id.Value];
        var selection = answer.SelectedOptionIds.ToHashSet(StringComparer.Ordinal);
        var cards = request.Options.Where(o => selection.Contains(o.Id)).Select(o => o.Card!.Value).ToArray();
        run.Picks.Add(request.Player, cards);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (run.Phase != BalancePhase.Hands)
            runtime.Log($"{request.Player} keeps {string.Join(", ", cards.Select(id => BalanceLabel(state, id)))} for Balance.");
        ContinueBalance(state, entry, run, runtime);
        return DecisionValidation.Ok;
    }

    private bool RetireTerminalBalance(MatchState state)
    {
        if (!HasResolvingBalance(state) || !ResolveOutcome(state).Concluded) return false;
        var entry = state.Stack[^1];
        var id = entry.Resolution.Id.Value;
        if (entry.Resolution.SuspendedDecision is { } question) state.RemovePendingDecision(question);
        if (_graveyardOrderResolution == id)
        {
            _graveyardOrders.Clear(); _graveyardOrderQuestion = null; _graveyardOrderResolution = 0;
        }
        _balances.Remove(id);
        state.PopStack();
        if (state.Cards.TryGet(entry.SourceCard) is { } spell) RemoveDepartedCardFromGame(state, spell);
        return true;
    }

    private void ReconcileBalanceDeparture(MatchState state, IEffectRuntime runtime)
    {
        foreach (var id in _balances.Keys.Where(id => !state.Stack.Any(s => s.Ability.Value == id)).ToArray()) _balances.Remove(id);
        if (state.Stack.LastOrDefault() is not { } entry || !_balances.TryGetValue(entry.Resolution.Id.Value, out var run)
            || run.Phase == BalancePhase.Queued) return;
        // The game ended at the choice. Retire this entry at the next check instead of running SBAs.
        if (ResolveOutcome(state).Concluded) return;
        foreach (var departed in run.Picks.Keys.Where(p => state.Player(p).HasLost).ToArray()) run.Picks.Remove(departed);
        if (Ordering(run.Phase)) return; // The shared order loop reoffers surviving owners, then resumes the next phase.
        var seats = BalanceSeats(state, run);
        // A departed owner can take a survivor's selected permanent away. Reopen the affected APNAP suffix.
        bool missing = false;
        foreach (var seat in seats)
        {
            if (!seat.MustChoose) { run.Picks.Remove(seat.Player); continue; }
            if (!run.Picks.TryGetValue(seat.Player, out var kept) || kept.Length != seat.Count || kept.Except(seat.Cards).Any()) missing = true;
            if (missing) run.Picks.Remove(seat.Player);
        }
        if (entry.Resolution.SuspendedDecision is { } old && state.FindPendingDecision(old) is { } current)
        {
            if (SameBalanceQuestion(current, BalanceQuestion(state, run, seats, old))) return;
            state.RemovePendingDecision(old);
        }
        ContinueBalance(state, entry, run, runtime);
    }

    // CR 603.10a: death watchers and current creature types look back immediately before this batch.
    // The ordinary zone callbacks still collect dedicated self-death programs and retire object state once.
    private Dictionary<CardInstanceId, TriggerEngine.Pending[]>? _balanceDeaths;
    private void SacrificeBalanceGroup(MatchState state, CardInstanceId[] cards, IEffectRuntime runtime)
    {
        if (cards.Length == 0) return;
        var previous = _balanceDeaths;
        try
        {
            _balanceDeaths = cards.ToDictionary(id => id, id => !HasCurrentType(state, id, MagicCardTypes.Creature) ? [] :
                _triggers.Collect(state, runtime, TriggerType.OnDestroyed, "A creature was sacrificed.", [id])
                .Concat(_triggers.Collect(state, runtime, TriggerType.OnDestroyed, "A creature died.", [id], BlackMarketRecipe.IsDeath)
                    .Select(pending => CaptureCounterSource(state, pending))).ToArray());
            foreach (var id in cards) RecordDepartingCounterSource(state, id);
            Sacrifices.Together(runtime, cards);
        }
        finally { _balanceDeaths = previous; }
    }
}
