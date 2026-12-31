// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string BalanceRunPrefix = "magic.balance.run:";
    private const string BalancePickPrefix = "magic.balance.pick:";
    private const string BalancePayPrefix = "magic.balance.pay:";
    private static string BalancePaymentKey(long id) => FormattableString.Invariant($"{BalancePayPrefix}{id}");
    private static string BalanceRunKey(BalanceRun run) => FormattableString.Invariant(
        $"{BalanceRunPrefix}{run.Id}:{run.Source.Value}:{run.Owner.Value}:{run.Controller.Value}:{run.Minimum}");
    private static string BalancePickKey(long id, PlayerId owner, int slot) =>
        FormattableString.Invariant($"{BalancePickPrefix}{id}:{owner.Value}:{slot}");

    private void CaptureBalanceCounters(MatchState state, IDictionary<string, long> counters)
    {
        if (_balances.Count == 0) return;
        foreach (var entry in state.Stack)
        {
            if (!_balances.TryGetValue(entry.Ability.Value, out var run)) continue;
            CaptureFixedSpellPayment(entry, counters, BalancePaymentKey(run.Id));
            counters[BalanceRunKey(run)] = (long)run.Phase;
            foreach (var (seat, group) in run.Picks)
                for (var slot = 0; slot < group.Length; slot++) counters[BalancePickKey(run.Id, seat, slot)] = group[slot].Value;
        }
    }

    private static bool ReadBalanceCounters(IReadOnlyDictionary<string, long> counters, out Dictionary<long, BalanceRun> runs)
    {
        runs = new();
        static bool Number(string text, out long n) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        static bool Small(string text, out int n) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        foreach (var (key, value) in counters.Where(row => row.Key.StartsWith(BalanceRunPrefix, StringComparison.Ordinal)))
        {
            if (key[BalanceRunPrefix.Length..].Split(':') is not [var a, var b, var c, var d, var e]
                || !Number(a, out var id) || id <= 0 || !Number(b, out var source) || source <= 0
                || !Small(c, out var owner) || !Small(d, out var controller) || !Small(e, out var minimum)
                || value < 0 || value > (long)BalancePhase.OrderCreatures) return false;
            var run = new BalanceRun(id, new(source), new(owner), new(controller)) { Minimum = minimum, Phase = (BalancePhase)value };
            if (key != BalanceRunKey(run) || !runs.TryAdd(id, run)) return false;
        }
        var slots = new Dictionary<(long Run, PlayerId Seat), SortedDictionary<int, CardInstanceId>>();
        foreach (var (key, value) in counters.Where(row => row.Key.StartsWith(BalancePickPrefix, StringComparison.Ordinal)))
        {
            if (key[BalancePickPrefix.Length..].Split(':') is not [var a, var b, var c] || !Number(a, out var id)
                || !runs.ContainsKey(id) || !Small(b, out var seat) || !Small(c, out var slot) || value <= 0
                || key != BalancePickKey(id, new(seat), slot)) return false;
            if (!slots.TryGetValue((id, new(seat)), out var group)) slots.Add((id, new(seat)), group = new());
            group.Add(slot, new(value));
        }
        foreach (var ((id, seat), group) in slots)
        {
            if (!group.Keys.SequenceEqual(Enumerable.Range(0, group.Count)) || group.Values.Distinct().Count() != group.Count) return false;
            runs[id].Picks.Add(seat, group.Values.ToArray());
        }
        return true;
    }

    private void RestoreBalanceCounters(IReadOnlyDictionary<string, long> counters)
    {
        if (!ReadBalanceCounters(counters, out var saved)) throw new ArgumentException("Invalid Balance state.", nameof(counters));
        _balances.Clear();
        foreach (var (id, run) in saved) _balances.Add(id, run);
    }

    private bool TryValidateBalanceSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid Balance spell or continuation.";
        if (!ReadBalanceCounters(state.ModuleCounters, out var runs)) return false;
        var payKeys = state.ModuleCounters.Keys.Where(k => k.StartsWith(BalancePayPrefix, StringComparison.Ordinal)).ToHashSet();
        var related = state.PendingDecisions.Where(q => IsBalanceChoice(q.AbilityId) || IsBalanceOrder(q.AbilityId)).ToArray();
        var sources = new HashSet<long>();
        var suspended = false;
        try
        {
            foreach (var entry in state.Stack)
            {
                var program = ParseCardAbility(entry.AbilityJson);
                if (!BalanceRecipe.IsProgram(program) && !runs.ContainsKey(entry.Ability)) continue;
                if (!BalanceRecipe.IsProgram(program) || !runs.Remove(entry.Ability, out var run) || entry.Kind != StackItemKind.Spell
                    || entry.SourceCard != run.Source.Value || entry.Controller != run.Controller || !sources.Add(entry.SourceCard)
                    || entry.Id <= 0 || state.Stack.Count(s => s.Id == entry.Id || s.Ability == entry.Ability) != 1
                    || _pool.Find(BalanceRecipe.Printing) is not { } definition || !BalanceRecipe.Accept(_pool, definition)
                    || !ReferenceEquals(_pool.SpellEntryOf(definition.Id), program)
                    || !state.Players.Any(p => p.Id == run.Controller.Value) || !state.Players.Any(p => p.Id == run.Owner.Value)) return false;
                var payment = BalancePaymentKey(run.Id);
                if (!payKeys.Remove(payment) || !HasValidFixedSpellPayment(state, entry, definition, payment)) return false;
                var source = state.Cards.Where(c => c.Id == run.Source.Value).ToArray();
                bool departed = state.Players.Single(p => p.Id == run.Owner.Value).HasLost;
                if (departed ? run.Phase == BalancePhase.Queued || source.Length != 0 || BalancePlacementCount(state, run.Source.Value) != 0
                    : source is not [var card] || card.IsToken || card.IsFaceDown || card.DefinitionId != definition.Id
                        || card.Owner != run.Owner || card.Controller != run.Controller || card.Zone != ZoneId.Stack
                        || FindBalancePile(state, ZoneId.Stack) is not { } stack || !stack.Order.Contains(run.Source.Value)
                        || BalancePlacementCount(state, run.Source.Value) != 1) return false;
                var data = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (data is not { Targets.Count: 0, PlayerTargets.Count: 0, StackTargets.Count: 0, ChosenModes.Count: 0 }
                    || data.Id.Value != run.Id || data.Source != run.Source || data.Controller != run.Controller) return false;
                if (run.Phase == BalancePhase.Queued)
                {
                    if (run.Minimum != 0 || run.Picks.Count != 0 || data.SuspendedDecisionId is not null) return false;
                    continue;
                }
                if (suspended || state.Stack[^1] != entry || entry.Countered || state.ModuleCounters[payment] != 0
                    || !ValidBalancePiles(state)
                    || state.PendingDecisions.Count != 1 || related is not [var q] || q.Id != data.SuspendedDecisionId
                    || q.Id <= 0 || q.Id >= state.NextDecisionId || q.AbilityId != BalanceQuestionKey(run)
                    || MatchResolver.Resolve(state.Players.Count, state.Players.Where(p => !p.HasLost)
                        .Select(p => new PlayerId(p.Id)).ToArray(), Seating, Teams).Concluded) return false;
                if (Ordering(run.Phase))
                {
                    // The shared validator also checks offered owner/order, zone membership and exact options.
                    if (run.Minimum != 0 || state.ModuleCounters.GetValueOrDefault(GraveyardOrderResolution) != run.Id
                        || !TryReadGraveyardOrders(state.ModuleCounters, out var groups, out var order) || order?.Value != q.Id
                        || run.Picks.Count != groups.Count || run.Picks.Any(p => !groups.TryGetValue(p.Key, out var ids)
                            || !ids.SequenceEqual(p.Value))) return false;
                }
                else if (state.ModuleCounters.ContainsKey(GraveyardOrderResolution) || !ValidSavedBalanceChoice(state, run, q)) return false;
                suspended = true;
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException) { return false; }
        if (runs.Count != 0 || payKeys.Count != 0 || related.Length != (suspended ? 1 : 0)) return false;
        var onStack = state.Zones.Where(z => z.Kind == ZoneKind.Stack).SelectMany(z => z.Order).ToHashSet();
        if (state.Cards.Any(c => c.DefinitionId == BalanceRecipe.Printing && (c.Zone.Kind == ZoneKind.Stack || onStack.Contains(c.Id))
            && !sources.Contains(c.Id))) return false;
        error = null;
        return true;
    }

    private static IEnumerable<ZoneId> BalanceChoiceZones(MatchSnapshot.SnapshotState state) =>
        state.Players.Select(p => ZoneId.Of(ZoneKind.Hand, new PlayerId(p.Id))).Prepend(ZoneId.Battlefield);

    private static MatchSnapshot.SnapshotZone? FindBalancePile(MatchSnapshot.SnapshotState state, ZoneId id) =>
        state.Zones.Where(zone => new ZoneId(zone.Kind, zone.Owner, zone.Slot) == id).Take(2).ToArray()
            is [var saved] ? saved : null;

    private static int BalancePlacementCount(MatchSnapshot.SnapshotState state, long id) =>
        state.Zones.Sum(zone => zone.Order.Count(card => card == id));

    private static bool ValidBalancePiles(MatchSnapshot.SnapshotState state)
    {
        // A graveyard-order answer can immediately start the next instruction. Check its inputs and
        // destinations now, while restore can still refuse without mutating the destination engine.
        if (state.Zones.Any(z => z?.Order is null)) return false;
        var placements = state.Zones.SelectMany(z => z.Order).ToLookup(id => id);
        var registry = state.Cards.ToLookup(c => c.Zone);
        var graveyards = state.Players.Where(p => !p.HasLost).Select(p => ZoneId.Of(ZoneKind.Graveyard, new PlayerId(p.Id)));
        foreach (var zone in BalanceChoiceZones(state).Concat(graveyards))
        {
            if (FindBalancePile(state, zone) is not { } pile) return false;
            var cards = registry[zone];
            if (pile.Order.Count != cards.Count() || !pile.Order.ToHashSet().SetEquals(cards.Select(c => c.Id))
                || cards.Any(c => placements[c.Id].Count() != 1 || zone.Kind == ZoneKind.Hand && (c.IsToken || c.Owner != zone.Owner))) return false;
        }
        return true;
    }

    private bool ValidSavedBalanceChoice(MatchSnapshot.SnapshotState state, BalanceRun run, MatchSnapshot.SnapshotDecision q)
    {
        if (EntryTargetProjection(state) is not { } projected) return false;
        projected.SetTurnOrder(state.TurnOrder.Select(id => new PlayerId(id)));
        foreach (var zone in BalanceChoiceZones(state))
            foreach (var id in FindBalancePile(state, zone)!.Order) projected.Zone(zone).InsertAtBottom(new(id));
        var seats = BalanceSeats(projected, run);
        if (seats.Length == 0 || state.Players.All(p => !p.HasLost) && seats.Min(s => s.Cards.Length) != run.Minimum) return false;
        var choices = seats.Where(seat => seat.MustChoose).ToArray();
        if (run.Picks.Count >= choices.Length || !choices.Take(run.Picks.Count).All(seat =>
                run.Picks.TryGetValue(seat.Player, out var cards) && cards.Length == seat.Count
                && seat.Cards.Where(cards.Contains).SequenceEqual(cards))) return false;
        var expected = BalanceQuestion(projected, run, seats, new(q.Id));
        return expected is not null && expected.Player == q.Player && expected.Prompt == q.Prompt && q.Kind == nameof(DecisionKind.ChooseCard)
            && q.MinSelections == expected.MinSelections && q.MaxSelections == expected.MaxSelections && !q.RequiresOrdering
            && q.MoveToZone is null && !q.TapOnArrival && q.OptionsJson is not null
            && JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is { } options && options.SequenceEqual(expected.Options);
    }
}
