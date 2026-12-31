// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string TurnLandPlayPrefix = "magic.land-play.grant:";
    private const string ResolvedLandPlayPrefix = "magic.land-play.resolved:";
    private const string SummerBloomPaymentPrefix = "magic.summer-bloom.payment:";
    private const string ExploreSpellPaymentPrefix = "magic.explore-spell.payment:";
    private const string ExploreSpellPhasePrefix = "magic.explore-spell.phase:";
    private readonly Dictionary<long, TurnLandPlayGrant> _turnLandPlayGrants = new();
    private sealed record TurnLandPlayGrant(PlayerId Player, string Printing, int Turn, long StackItem, int Amount);
    private sealed record CompletedLandPlayGrantEvent(long Resolution, long StackItem, int Player, string Printing, int GrantTurn) : GameEvent;
    private sealed record StartedExploreResolutionEvent(long StackItem) : GameEvent;

    private static CompletedLandPlayGrantEvent CompletedLandPlayGrant(long resolution, TurnLandPlayGrant grant) =>
        new(resolution, grant.StackItem, grant.Player.Value, grant.Printing, grant.Turn);

    private void RecordCompletedLandPlayGrant(StackEntry entry, IEffectRuntime runtime)
    {
        if (_turnLandPlayGrants.TryGetValue(entry.Resolution.Id.Value, out var grant) && grant.StackItem == entry.Id.Value)
            runtime.Emit(CompletedLandPlayGrant(entry.Resolution.Id.Value, grant));
    }

    private void GrantTurnLandPlays(EffectContext context, TurnLandPlayInstruction instruction, StackItemId stackItem)
    {
        if (context.State.Player(context.Controller).HasLost) return;
        var printing = context.Resolution.Ability.Id[..^":spell".Length];
        // CR 305.2: this increases the limit; it does not consume or reset any land plays.
        _turnLandPlayGrants.Add(context.Resolution.Id.Value,
            new(context.Controller, printing, context.State.TurnNumber, stackItem.Value, instruction.Amount));
        if (ExploreSpellRecipe.IsProgram(context.Resolution.Ability))
            context.Runtime.Emit(new StartedExploreResolutionEvent(stackItem.Value));
        context.Log(instruction.Amount == SummerBloomRecipe.ExtraPlays
            ? $"{context.Controller} may play up to three additional lands this turn."
            : $"{context.Controller} may play an additional land this turn.");
    }

    private long TurnLandPlayBonus(MatchState state, PlayerId player) =>
        (_turnLandPlayGrants.Count == 0 ? 0 : _turnLandPlayGrants.Values.Where(grant => grant.Player == player && grant.Turn == state.TurnNumber)
            .Sum(grant => (long)grant.Amount)) + SchemeLandPlayBonus(state, player);

    private static string TurnLandPlayBinding(long resolution, int player, string printing) =>
        FormattableString.Invariant($"{resolution}:{player}:{printing}");

    private void CaptureTurnLandPlayGrants(IDictionary<string, long> counters)
    {
        foreach (var (resolution, grant) in _turnLandPlayGrants.OrderBy(pair => pair.Key))
        {
            var binding = TurnLandPlayBinding(resolution, grant.Player.Value, grant.Printing);
            counters[TurnLandPlayPrefix + binding] = grant.Turn;
            counters[ResolvedLandPlayPrefix + binding] = grant.StackItem;
        }
    }

    private bool TryReadTurnLandPlayGrants(IReadOnlyDictionary<string, long> counters,
        Dictionary<long, TurnLandPlayGrant> grants)
    {
        var stackItems = new HashSet<long>();
        foreach (var (key, turn) in counters)
        {
            if (!key.StartsWith(TurnLandPlayPrefix, StringComparison.Ordinal)) continue;
            var binding = key[TurnLandPlayPrefix.Length..];
            if (binding.Split(':') is not [var id, var seat, var printing]
                || !long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var resolution)
                || resolution <= 0 || resolution >= counters.GetValueOrDefault(AbilityCounter)
                || !int.TryParse(seat, NumberStyles.None, CultureInfo.InvariantCulture, out var player)
                || turn is <= 0 or > int.MaxValue || binding != TurnLandPlayBinding(resolution, player, printing)
                || !counters.TryGetValue(ResolvedLandPlayPrefix + binding, out var stackItem)
                || stackItem <= 0 || stackItem >= counters.GetValueOrDefault(StackCounter) || !stackItems.Add(stackItem)
                || _pool.Find(printing) is not { } definition) return false;
            var amount = ExploreSpellRecipe.Accept(_pool, definition) ? 1
                : SummerBloomRecipe.Accept(_pool, definition) ? SummerBloomRecipe.ExtraPlays : 0;
            if (amount == 0 || !grants.TryAdd(resolution, new(new PlayerId(player), printing, (int)turn, stackItem, amount))) return false;
        }
        return grants.Count == counters.Keys.Count(key => key.StartsWith(ResolvedLandPlayPrefix, StringComparison.Ordinal));
    }

    private bool TryValidateTurnLandPlayGrants(MatchSnapshot.SnapshotState state, out string? error)
    {
        var grants = new Dictionary<long, TurnLandPlayGrant>();
        if (TryReadTurnLandPlayGrants(state.ModuleCounters, grants)
            && grants.All(pair => pair.Value.Turn == state.TurnNumber
                && state.Players.Any(player => player.Id == pair.Value.Player.Value && !player.HasLost)
                && IsSavedTurnLandPlayGrantBound(state, pair.Key, pair.Value)))
        {
            error = null;
            return true;
        }
        error = "The Magic snapshot contains an invalid resolved land-play permission.";
        return false;
    }

    private bool IsSavedTurnLandPlayGrantBound(MatchSnapshot.SnapshotState state, long resolution, TurnLandPlayGrant grant)
    {
        var entries = state.Stack.Where(entry => entry.Ability == resolution || entry.Id == grant.StackItem).ToArray();
        return entries.Length == 0 ? HasCompletedLandPlayGrant(state, resolution, grant)
            : entries is [var entry] && grant.Amount == 1 && entry.Ability == resolution && entry.Id == grant.StackItem
                && entry.Controller == grant.Player && ParseCardAbility(entry.AbilityJson)?.Id == grant.Printing + ":spell";
    }

    private static bool HasCompletedLandPlayGrant(MatchSnapshot.SnapshotState state, long resolution, TurnLandPlayGrant grant) =>
        HasSavedResolutionEvent(state, CompletedLandPlayGrant(resolution, grant));

    private static bool HasSavedResolutionEvent(MatchSnapshot.SnapshotState state, GameEvent evt)
    {
        // Match the complete typed event payload; its runtime sequence number is not part of the binding.
        var fingerprint = ReplayJson.Fingerprint([evt])[0];
        var payload = fingerprint.AsSpan(fingerprint.IndexOf(':'));
        foreach (var line in state.EventLines)
            if (line?.IndexOf(':') is > 0 and var separator && line.AsSpan(separator).SequenceEqual(payload)) return true;
        return false;
    }

    private void RestoreTurnLandPlayGrants(IReadOnlyDictionary<string, long> counters)
    {
        _turnLandPlayGrants.Clear();
        if (!TryReadTurnLandPlayGrants(counters, _turnLandPlayGrants))
            throw new InvalidOperationException("Malformed Magic land-play permissions.");
    }

    private static string SummerBloomPaymentKey(long entry) => FormattableString.Invariant($"{SummerBloomPaymentPrefix}{entry}");
    private static string ExploreSpellPaymentKey(long entry) => FormattableString.Invariant($"{ExploreSpellPaymentPrefix}{entry}");
    private static string ExploreSpellPhaseKey(long resolution) => FormattableString.Invariant($"{ExploreSpellPhasePrefix}{resolution}");

    private void CaptureTurnLandPlayPayments(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack)
            if (entry.Resolution.Ability.Effects is [TurnLandPlayInstruction { Amount: SummerBloomRecipe.ExtraPlays }])
                CaptureFixedSpellPayment(entry, counters, SummerBloomPaymentKey(entry.Id.Value));
            else if (ExploreSpellRecipe.IsProgram(entry.Resolution.Ability))
            {
                CaptureFixedSpellPayment(entry, counters, ExploreSpellPaymentKey(entry.Id.Value));
                // Queued (including unpaid) has an explicit zero. Once the prefix ran, the
                // only persistent phase on the stack is the independently bound draw pause.
                var resolution = entry.Resolution.Id.Value;
                counters[ExploreSpellPhaseKey(resolution)] = _turnLandPlayGrants.ContainsKey(resolution)
                    ? entry.Resolution.SuspendedDecision?.Value ?? -1 : 0;
            }
    }

    private bool ValidExploreSpellSnapshot(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry saved,
        MatchSnapshot.SnapshotCard? physical, CardDefinition? definition, ICardAbility? ability)
    {
        if (definition is null || physical is not { IsFaceDown: false, IsToken: false } || physical.Controller != saved.Controller
            || saved.Kind != StackItemKind.Spell || ability is null || !ExploreSpellRecipe.Accept(_pool, definition)
            || !ReferenceEquals(ability, _pool.SpellEntryOf(definition.Id)) || !HasUniqueSavedPhysicalSpell(state, saved, physical)
            || saved.Id >= state.ModuleCounters.GetValueOrDefault(StackCounter)
            || saved.Ability >= state.ModuleCounters.GetValueOrDefault(AbilityCounter)
            || state.Stack.Count(entry => entry.SourceCard == saved.SourceCard) != 1
            || !state.Players.Any(player => player.Id == physical.Owner.Value && !player.HasLost)
            || !state.Players.Any(player => player.Id == saved.Controller.Value && !player.HasLost)) return false;
        try
        {
            var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
            var payment = ExploreSpellPaymentKey(saved.Id);
            if (plain is not { EventController: null, TriggerObject: null }
                || !state.ModuleCounters.TryGetValue(ExploreSpellPhaseKey(saved.Ability), out var phase)
                || !HasValidFixedUntargetedSpellResolution(state, saved, definition, payment, plain.SuspendedDecisionId)) return false;
            var binding = TurnLandPlayBinding(saved.Ability, saved.Controller.Value, definition.Id);
            var grant = TurnLandPlayPrefix + binding;
            var receipt = ResolvedLandPlayPrefix + binding;
            var questionPrefix = FormattableString.Invariant($"{CommanderDrawReplacementPrefix}{saved.Ability}:");
            var started = HasSavedResolutionEvent(state, new StartedExploreResolutionEvent(saved.Id));
            if (plain.SuspendedDecisionId is not { } draw)
                return phase == 0 && !started && !state.ModuleCounters.ContainsKey(grant) && !state.ModuleCounters.ContainsKey(receipt)
                    && !state.PendingDecisions.Any(question => question.AbilityId?.StartsWith(questionPrefix, StringComparison.Ordinal) == true);
            return phase == draw && started && !saved.Countered && ReferenceEquals(saved, state.Stack.LastOrDefault())
                && state.ModuleCounters.GetValueOrDefault(payment, -1) == 0
                && state.ModuleCounters.GetValueOrDefault(grant) == state.TurnNumber
                && state.ModuleCounters.GetValueOrDefault(receipt) == saved.Id
                && ValidBoundCommanderDrawSnapshot(state, saved, ability, plain, saved.Controller, draw, 0, true, [physical]);
        }
        catch (JsonException) { return false; }
    }
}
