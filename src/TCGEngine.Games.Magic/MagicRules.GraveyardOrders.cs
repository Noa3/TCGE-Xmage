// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string GraveyardOrderAbility = "magic.sba-graveyard-order";
    private const string MassDestructionOrderAbility = "magic.mass-destruction-graveyard-order";
    private const string TargetDiscardGraveyardOrderAbility = "magic.target-discard-graveyard-order";
    private const string EntrySelfMillGraveyardOrderAbility = "magic.entry-self-mill-graveyard-order";
    private const string EntryPlayerMillGraveyardOrderAbility = "magic.entry-player-mill-graveyard-order";
    private const string GraveyardOrderSlot = GraveyardOrderAbility + ":";
    private const string GraveyardOrderQuestion = GraveyardOrderAbility + ".question";
    private const string GraveyardOrderResolution = GraveyardOrderAbility + ".resolution";
    private readonly Dictionary<PlayerId, CardInstanceId[]> _graveyardOrders = new();
    private DecisionId? _graveyardOrderQuestion;
    private long _graveyardOrderResolution;

    private static bool IsGraveyardOrderQuestion(string? abilityId) =>
        abilityId is GraveyardOrderAbility or MassDestructionOrderAbility or TargetDiscardGraveyardOrderAbility
            or EntrySelfMillGraveyardOrderAbility or EntryPlayerMillGraveyardOrderAbility || IsBalanceOrder(abilityId);

    private static PlayerId FirstGraveyardOwner(IEnumerable<PlayerId> seating, PlayerId active,
        Dictionary<PlayerId, CardInstanceId[]> groups) => seating.SkipWhile(p => p != active)
        .Concat(seating.TakeWhile(p => p != active)).First(groups.ContainsKey);

    private static string GraveyardOrderPrompt(int count) =>
        FormattableString.Invariant($"Order these {count} cards in your graveyard, top first.");

    private static DecisionOption GraveyardOrderOption(CardInstanceId id, string name) =>
        new(FormattableString.Invariant($"graveyard-order:{id.Value}"), name, id);

    private void RecordGraveyardOrders(MatchState state, CreatureRound round) =>
        RecordGraveyardArrivals(state, round.Facts.Select(f => (f.Card.Id, f.Owner)));

    private void RecordGraveyardArrivals(MatchState state, IEnumerable<(CardInstanceId Id, PlayerId Owner)> startingCards)
    {
        // Count actual arrivals once per starting object; skip tokens, survivors and older cards.
        foreach (var group in startingCards
                     .Where(f => state.Cards.TryGet(f.Id) is { IsToken: false } card
                         && card.Zone == ZoneId.Of(ZoneKind.Graveyard, f.Owner))
                     .GroupBy(f => f.Owner))
        {
            var moved = group.Select(f => f.Id).ToHashSet();
            if (moved.Count < 2) continue;
            _graveyardOrders.Add(group.Key, state.Zone(ZoneId.Of(ZoneKind.Graveyard, group.Key)).Order.Where(moved.Contains).ToArray());
        }
    }

    private void RemoveDepartedGraveyardOrders(MatchState state)
    {
        if (_graveyardOrders.Count == 0) return;
        var finished = ResolveOutcome(state).Concluded;
        foreach (var owner in _graveyardOrders.Keys.Where(p => finished || state.Player(p).HasLost).ToArray())
            _graveyardOrders.Remove(owner);
        if (_graveyardOrderQuestion is { } id
            && (state.FindPendingDecision(id) is not { } question || !_graveyardOrders.ContainsKey(question.Player)))
        {
            state.RemovePendingDecision(id);
            _graveyardOrderQuestion = null;
        }
    }

    private bool ContinueGraveyardOrders(MatchState state, IEffectRuntime runtime)
    {
        RemoveDepartedGraveyardOrders(state);
        var sweep = _graveyardOrderResolution > 0 && state.Stack.LastOrDefault() is { } top
            && top.Resolution.Id.Value == _graveyardOrderResolution ? top : null;
        if (sweep is null && _graveyardOrderResolution > 0)
        {
            // A departing spell owner removes the physical spell. Its completed instruction
            // still leaves surviving owners a choice, now without a parked stack entry.
            _graveyardOrderResolution = 0;
            if (_graveyardOrderQuestion is { } retired)
            {
                state.RemovePendingDecision(retired);
                _graveyardOrderQuestion = null;
            }
        }
        if (_graveyardOrders.Count == 0)
        {
            if (sweep is not null)
            {
                _graveyardOrderResolution = 0;
                if (_balances.TryGetValue(sweep.Ability.Value, out var balance))
                {
                    ContinueAfterBalanceOrder(state, sweep, balance, runtime);
                    return state.PendingDecisions.Count != 0;
                }
                state.PopStack();
                CompleteResolution(state, sweep, runtime);
            }
            return false;
        }
        if (state.PendingDecisions.Count > 0) return true;
        var owner = FirstGraveyardOwner(state.TurnOrder, state.ActivePlayer, _graveyardOrders);
        var group = _graveyardOrders[owner];
        var question = runtime.NewDecisionId();
        _graveyardOrderQuestion = question;
        sweep?.Resolution.SuspendForDecision(question);
        runtime.CreateDecision(new DecisionRequest(question, owner, DecisionKind.OrderCards, GraveyardOrderPrompt(group.Length),
            group.Select(id => GraveyardOrderOption(id, state.Cards.GetDefinition(id).Name)).ToArray(),
            group.Length, group.Length, sweep is null ? GraveyardOrderAbility : _balances.TryGetValue(sweep.Ability.Value, out var run)
                ? BalanceQuestionKey(run) : TerminalGraveyardOrderAbility(sweep.Kind, sweep.Resolution.Ability))
            { RequiresOrdering = true });
        return true;
    }

    private DecisionValidation ValidateGraveyardOrder(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        if (_graveyardOrderQuestion != request.Id || request.Kind != DecisionKind.OrderCards || !request.RequiresOrdering
            || !_graveyardOrders.TryGetValue(request.Player, out var group)
            || state.Player(request.Player).HasLost || request.Player != FirstGraveyardOwner(state.TurnOrder, state.ActivePlayer, _graveyardOrders)
            || request.MinSelections != group.Length || request.MaxSelections != group.Length || request.Prompt != GraveyardOrderPrompt(group.Length)
            || request.MoveToZone is not null || request.TapOnArrival)
            return DecisionValidation.Fail("This graveyard-order choice is not current.");
        var zone = ZoneId.Of(ZoneKind.Graveyard, request.Player);
        var set = group.ToHashSet();
        if (!state.Zone(zone).Order.Where(set.Contains).SequenceEqual(group)
            || group.Any(id => state.Cards.TryGet(id) is not { IsToken: false } card || card.Zone != zone || card.Owner != request.Player)
            || !request.Options.SequenceEqual(group.Select(id => GraveyardOrderOption(id, state.Cards.GetDefinition(id).Name))))
            return DecisionValidation.Fail("The graveyard-order group has changed.");
        return DecisionValidator.Validate(request, answer);
    }

    private DecisionValidation ApplyGraveyardOrder(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var result = ValidateGraveyardOrder(state, request, answer);
        if (!result.Success) return result;
        var ordered = new Queue<CardInstanceId>(answer.SelectedOptionIds.Select(id => request.Options.Single(o => o.Id == id).Card!.Value));
        var group = _graveyardOrders[request.Player].ToHashSet();
        var graveyard = state.Zone(ZoneId.Of(ZoneKind.Graveyard, request.Player));
        // Replace just the chosen slots; do not move or replay a death, nor reorder an older card.
        graveyard.Reorder(graveyard.Order.Select(id => group.Contains(id) ? ordered.Dequeue() : id).ToArray());
        _graveyardOrders.Remove(request.Player);
        if (_balances.TryGetValue(_graveyardOrderResolution, out var balance)) balance.Picks.Remove(request.Player);
        _graveyardOrderQuestion = null;
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }

    private void CaptureGraveyardOrderCounters(IDictionary<string, long> counters)
    {
        if (_graveyardOrderQuestion is { } id) counters[GraveyardOrderQuestion] = id.Value;
        if (_graveyardOrderResolution > 0) counters[GraveyardOrderResolution] = _graveyardOrderResolution;
        foreach (var (owner, group) in _graveyardOrders.OrderBy(row => row.Key.Value))
            for (var slot = 0; slot < group.Length; slot++)
                counters[GraveyardSlotKey(owner, slot)] = group[slot].Value;
    }

    private static string GraveyardSlotKey(PlayerId owner, int slot) =>
        FormattableString.Invariant($"{GraveyardOrderSlot}{owner.Value}:{slot}");

    private static bool TryReadGraveyardOrders(IReadOnlyDictionary<string, long> counters,
        out Dictionary<PlayerId, CardInstanceId[]> groups, out DecisionId? question)
    {
        groups = new();
        question = null;
        if (counters.TryGetValue(GraveyardOrderQuestion, out var id))
        {
            if (id <= 0) return false;
            question = new DecisionId(id);
        }
        var slots = new Dictionary<PlayerId, SortedDictionary<int, CardInstanceId>>();
        var seen = new HashSet<long>();
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(GraveyardOrderSlot, StringComparison.Ordinal)) continue;
            if (key[GraveyardOrderSlot.Length..].Split(':') is not [var seat, var position]
                || !int.TryParse(seat, NumberStyles.None, CultureInfo.InvariantCulture, out var owner)
                || !int.TryParse(position, NumberStyles.None, CultureInfo.InvariantCulture, out var slot)
                || key != GraveyardSlotKey(new PlayerId(owner), slot) || value <= 0 || !seen.Add(value)) return false;
            var player = new PlayerId(owner);
            if (!slots.TryGetValue(player, out var group)) slots.Add(player, group = new());
            group.Add(slot, new CardInstanceId(value));
        }
        foreach (var (owner, group) in slots)
        {
            if (group.Count < 2 || !group.Keys.SequenceEqual(Enumerable.Range(0, group.Count))) return false;
            groups.Add(owner, group.Values.ToArray());
        }
        return question is null || groups.Count != 0;
    }

    private bool TryValidateGraveyardOrderSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid graveyard order.";
        if (!TryReadGraveyardOrders(state.ModuleCounters, out var groups, out var id)) return false;
        if (!TryValidateTerminalGraveyardOrderSnapshot(state, id, groups, out var abilityId)) return false;
        var questions = state.PendingDecisions.Where(q => IsGraveyardOrderQuestion(q.AbilityId) || q.Id == id?.Value).ToArray();
        if (id is null && (questions.Length != 0 || groups.Count != 0 && state.PendingDecisions.Count == 0)
            || id is not null && questions.Length != 1) return false;
        foreach (var (owner, group) in groups)
        {
            if (state.Players.Count(p => p.Id == owner.Value && !p.HasLost) != 1 || !state.TurnOrder.Contains(owner.Value)) return false;
            var graveyard = ZoneId.Of(ZoneKind.Graveyard, owner);
            var ids = group.Select(card => card.Value).ToHashSet();
            var zones = state.Zones.Where(z => z.Kind == graveyard.Kind && z.Owner == graveyard.Owner && z.Slot == graveyard.Slot).ToArray();
            if (zones.Length != 1 || !zones[0].Order.Where(ids.Contains).SequenceEqual(group.Select(card => card.Value))
                || group.Any(card => state.Cards.Count(c => c.Id == card.Value && c.Zone == graveyard && c.Owner == owner && !c.IsToken) != 1))
                return false;
        }
        if (id is not null)
        {
            var q = questions[0];
            var owner = FirstGraveyardOwner(state.TurnOrder.Select(p => new PlayerId(p)), state.ActivePlayer, groups);
            var group = groups[owner];
            if (q.Id != id.Value.Value || q.AbilityId != abilityId || q.Player != owner || q.Kind != nameof(DecisionKind.OrderCards)
                || !q.RequiresOrdering || q.Prompt != GraveyardOrderPrompt(group.Length) || q.MoveToZone is not null || q.TapOnArrival
                || q.MinSelections != group.Length || q.MaxSelections != group.Length) return false;
            var expected = new List<DecisionOption>();
            foreach (var card in group)
            {
                var rows = state.Cards.Where(c => c.Id == card.Value).ToArray();
                if (rows.Length != 1 || _pool.Find(rows[0].DefinitionId) is not { } definition) return false;
                expected.Add(GraveyardOrderOption(card, definition.Name));
            }
            try
            {
                if (JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options || !options.SequenceEqual(expected)) return false;
            }
            catch (JsonException) { return false; }
        }
        error = null;
        return true;
    }

    private void RestoreGraveyardOrderCounters(IReadOnlyDictionary<string, long> counters)
    {
        _graveyardOrders.Clear();
        _graveyardOrderResolution = counters.GetValueOrDefault(GraveyardOrderResolution);
        if (!TryReadGraveyardOrders(counters, out var groups, out _graveyardOrderQuestion))
            throw new InvalidOperationException("Invalid saved graveyard-order counters.");
        foreach (var (owner, group) in groups) _graveyardOrders.Add(owner, group);
    }
}
