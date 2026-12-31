// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string OwnGraveyardLibraryTopPaymentPrefix = "magic.own-graveyard-library-top-payment:";
    private const string OwnGraveyardLibraryTopChoicePrefix = "magic.own-graveyard-library-top-choice:";
    private static string OwnGraveyardLibraryTopPaymentKey(long entry) =>
        FormattableString.Invariant($"{OwnGraveyardLibraryTopPaymentPrefix}{entry}");
    private static string OwnGraveyardLibraryTopChoiceKey(long entry) =>
        FormattableString.Invariant($"{OwnGraveyardLibraryTopChoicePrefix}{entry}");

    private const string DepartedOwnGraveyardLibraryTopPrefix = "magic.departed-own-graveyard-library-top:";
    private readonly Dictionary<string, long> _departedOwnGraveyardLibraryTopSources = new(StringComparer.Ordinal);

    // The registered spell ability ID includes the exact definition ID. Bind the departure to this
    // physical card and resolving choice, not merely to a lost seat named in the question.
    private static string OwnGraveyardLibraryTopDepartureKey(StackEntry entry) =>
        FormattableString.Invariant($"{DepartedOwnGraveyardLibraryTopPrefix}{entry.Id.Value}:{entry.Ability.Value}:{entry.SourceCard.Value}:{entry.Controller.Value}:{entry.Resolution.SuspendedDecision?.Value}:{entry.Resolution.Ability.Id}");

    private void RecordDepartedOwnGraveyardLibraryTopSource(MatchState state, StackEntry entry, CardInstance card)
    {
        var resolution = entry.Resolution;
        if (OwnGraveyardLibraryTopRecipe.IsProgram(resolution.Ability) && card.Zone == ZoneId.Stack
            && card.Controller == entry.Controller && card.Owner != entry.Controller
            && card.DefinitionId + ":spell" == resolution.Ability.Id
            && resolution.SuspendedDecision is { } suspended && state.FindPendingDecision(suspended) is { } request
            && request.Player == entry.Controller
            && TryReadCommanderBattlefieldReplacementContinuation(entry, request, out var owner, out _) && owner == card.Owner)
            _departedOwnGraveyardLibraryTopSources[OwnGraveyardLibraryTopDepartureKey(entry)] = (long)owner.Value + 1;
    }

    private void RetireDepartedOwnGraveyardLibraryTopSource(StackEntry entry)
    {
        if (OwnGraveyardLibraryTopRecipe.IsProgram(entry.Resolution.Ability))
            _departedOwnGraveyardLibraryTopSources.Remove(OwnGraveyardLibraryTopDepartureKey(entry));
    }

    private void RestoreDepartedOwnGraveyardLibraryTopSources(IReadOnlyDictionary<string, long> counters)
    {
        _departedOwnGraveyardLibraryTopSources.Clear();
        foreach (var (key, owner) in counters)
            if (key.StartsWith(DepartedOwnGraveyardLibraryTopPrefix, StringComparison.Ordinal))
                _departedOwnGraveyardLibraryTopSources.Add(key, owner);
    }

    private void CaptureOwnGraveyardLibraryTopState(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var (key, owner) in _departedOwnGraveyardLibraryTopSources) counters[key] = owner;
        foreach (var entry in state.Stack.Where(entry => OwnGraveyardLibraryTopRecipe.IsProgram(entry.Resolution.Ability)))
        {
            CaptureFixedSpellPayment(entry, counters, OwnGraveyardLibraryTopPaymentKey(entry.Id.Value));
            // Record the queued phase explicitly rather than treating absent choice data as an unsuspended spell.
            counters[OwnGraveyardLibraryTopChoiceKey(entry.Id.Value)] = entry.Resolution.SuspendedDecision?.Value ?? 0;
        }
    }

    private bool TryValidateOwnGraveyardLibraryTopSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid graveyard-to-library spell announcement or continuation.";
        var choices = state.PendingDecisions.Where(q => q.AbilityId?.StartsWith(
            CommanderOwnGraveyardLibraryReplacementPrefix, StringComparison.Ordinal) == true).ToArray();
        var departures = state.ModuleCounters.Keys.Where(key => key.StartsWith(DepartedOwnGraveyardLibraryTopPrefix,
            StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var spellMarkers = state.ModuleCounters.Keys.Where(key =>
            key.StartsWith(OwnGraveyardLibraryTopPaymentPrefix, StringComparison.Ordinal)
            || key.StartsWith(OwnGraveyardLibraryTopChoicePrefix, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var logicalSources = new HashSet<long>();
        var foundChoice = false;
        try
        {
            foreach (var saved in state.Stack)
            {
                var sources = state.Cards.Where(card => card.Id == saved.SourceCard).ToArray();
                var ability = ParseCardAbility(saved.AbilityJson);
                var paymentKey = OwnGraveyardLibraryTopPaymentKey(saved.Id);
                var choiceKey = OwnGraveyardLibraryTopChoiceKey(saved.Id);
                // Identify the family before requiring a unique row. Neither a conflicting registry
                // row nor an edited ability can hide the bound spell from this validator.
                if (!sources.Any(card => OwnGraveyardLibraryTopRecipe.Knows(_pool.Find(card.DefinitionId)?.Name))
                    && (ability is null || !OwnGraveyardLibraryTopRecipe.IsProgram(ability))
                    && !state.ModuleCounters.ContainsKey(paymentKey) && !state.ModuleCounters.ContainsKey(choiceKey)) continue;
                if (sources.Length > 1 || ability is null || saved.Kind != StackItemKind.Spell
                    || !logicalSources.Add(saved.SourceCard) || !spellMarkers.Remove(paymentKey)
                    || !spellMarkers.Remove(choiceKey)) return false;
                var source = sources.SingleOrDefault();
                var definitionId = source?.DefinitionId ?? (ability.Id.EndsWith(":spell", StringComparison.Ordinal) ? ability.Id[..^6] : null);
                if (definitionId is null || _pool.Find(definitionId) is not { } definition
                    || !OwnGraveyardLibraryTopRecipe.Accept(_pool, definition)
                    || !ReferenceEquals(_pool.SpellEntryOf(definition.Id), ability)
                    || source is not null && (source.IsFaceDown || source.Controller != saved.Controller
                        || !SavedOwnGraveyardLibraryTopSpellPlacementMatches(state, source))) return false;

                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is not { Id.Value: > 0, Source.Value: > 0, Targets: [var target], ChosenModes.Count: 0 }
                    || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || !OwnGraveyardLibraryTopRecipe.HasTargetShape(plain.Targets, plain.StackTargets, plain.PlayerTargets)
                    || !SavedGraveyardTargetOrderMatches(state, target)
                    || !HasValidFixedSpellPayment(state, saved, definition, paymentKey)
                    || !state.ModuleCounters.TryGetValue(AuraTargetLockKey(plain.Id, 0), out var incarnation)
                    || state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 1))
                    || !state.ModuleCounters.TryGetValue(choiceKey, out var choice)
                    || choice != (plain.SuspendedDecisionId ?? 0)) return false;
                if (plain.SuspendedDecisionId is null)
                {
                    if (source is null) return false;
                    continue;
                }

                if (Commander is null || foundChoice || saved.Countered || !ReferenceEquals(saved, state.Stack.LastOrDefault())
                    || choice <= 0 || choice >= state.NextDecisionId || choices is not [var q] || state.PendingDecisions.Count != 1
                    || q.Id != choice || q.Player != saved.Controller || q.Prompt != CommanderLibraryReplacementPrompt
                    || q.Kind != nameof(DecisionKind.YesNo) || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering
                    || q.MoveToZone is not null || q.TapOnArrival || state.PendingPayments.Count != 0
                    || !state.Players.Any(player => player.Id == q.Player.Value && !player.HasLost)
                    || state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(target)) != 1
                    || incarnation != state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(target))
                    || !state.Cards.Any(card => card.Id == target.Value && !card.IsToken && card.Owner == q.Player
                        && card.Zone == ZoneId.Of(ZoneKind.Graveyard, q.Player))
                    || !TryReadCommanderReturnCounters(state.ModuleCounters, out _, out var moves, out _, out _)) return false;
                var survivors = state.Players.Where(player => !player.HasLost).Select(player => new PlayerId(player.Id)).ToArray();
                if (MatchResolver.Resolve(state.Players.Count, survivors, Seating, Teams).Concluded) return false;

                var resolution = new AbilityResolution(plain.Id, ability, plain.Source, plain.Controller, plain.Targets);
                resolution.SuspendForDecision(new DecisionId(choice));
                var entry = new StackEntry(new StackItemId(saved.Id), plain.Source, plain.Id, saved.Description, saved.Controller, resolution);
                PlayerId sourceOwner;
                if (source is not null)
                {
                    sourceOwner = source.Owner;
                    if (!state.Players.Any(player => player.Id == sourceOwner.Value && !player.HasLost)) return false;
                }
                else
                {
                    var key = OwnGraveyardLibraryTopDepartureKey(entry);
                    if (!departures.Remove(key) || !state.ModuleCounters.TryGetValue(key, out var owner)
                        || state.Zones.Any(zone => zone.Order.Contains(saved.SourceCard))
                        || state.Players.Where(player => player.HasLost && player.Id != saved.Controller.Value
                            && (long)player.Id + 1 == owner).ToArray() is not [var departed]) return false;
                    sourceOwner = new PlayerId(departed.Id);
                }
                if (q.AbilityId != CommanderBattlefieldReplacementKey(entry, target, moves.GetValueOrDefault(target), sourceOwner)
                    || q.OptionsJson is null || JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options
                    || !options.SequenceEqual(CommanderBattlefieldOptions(entry, target))) return false;
                foundChoice = true;
            }
        }
        catch (JsonException) { return false; }
        if ((!foundChoice && choices.Length != 0) || departures.Count != 0 || spellMarkers.Count != 0) return false;
        // Check the reverse direction too: a source card cannot keep its stack placement
        // after losing its executable entry, even if the corresponding markers are also absent.
        var stackCardIds = state.Zones.Where(zone => zone.Kind == ZoneKind.Stack).SelectMany(zone => zone.Order).ToHashSet();
        if (state.Cards.Any(card => (card.Zone.Kind == ZoneKind.Stack || stackCardIds.Contains(card.Id))
            && !logicalSources.Contains(card.Id) && OwnGraveyardLibraryTopRecipe.Knows(_pool.Find(card.DefinitionId)?.Name))) return false;
        error = null;
        return true;
    }

    private static bool SavedOwnGraveyardLibraryTopSpellPlacementMatches(MatchSnapshot.SnapshotState state,
        MatchSnapshot.SnapshotCard source)
    {
        // Restore hydrates the registry and the ordered zones independently. A suspended spell
        // must still have its one physical card in the canonical stack, and in no other pile.
        return source.Zone == ZoneId.Stack
            && state.Zones.Where(zone => zone is { Kind: ZoneKind.Stack, Owner: null, Slot: 0 }).ToArray() is [var stack]
            && stack.Order.Count(id => id == source.Id) == 1
            && !state.Zones.Any(zone => !ReferenceEquals(zone, stack) && zone.Order.Contains(source.Id));
    }
}
