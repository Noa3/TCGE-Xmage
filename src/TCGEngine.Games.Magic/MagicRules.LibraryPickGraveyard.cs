// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string LibraryPickGraveyardDecisionCounter = "magic.library-pick-graveyard.question";
    private const string LibraryPickGraveyardPaymentPrefix = "magic.library-pick-graveyard.payment:";

    private static string LibraryPickGraveyardPaymentKey(long entryId) =>
        FormattableString.Invariant($"{LibraryPickGraveyardPaymentPrefix}{entryId}");

    private static bool IsLibraryPickGraveyardProgram(ICardAbility? ability) =>
        ability is { Effects: [LibraryPickBottomEffect { PutRestInGraveyard: true }] };

    private void CaptureLibraryPickGraveyardPayments(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack.Where(entry => IsLibraryPickGraveyardProgram(entry.Resolution.Ability)))
            CaptureFixedSpellPayment(entry, counters, LibraryPickGraveyardPaymentKey(entry.Id.Value));
    }

    private void RetireTerminalLibraryPickGraveyard(MatchState state)
    {
        if (state.Stack.LastOrDefault() is not { } entry || entry.Resolution.SuspendedDecision is not { } decision
            || state.FindPendingDecision(decision) is not { } request || !LibraryPickBottomRequest.IsGraveyardContinuation(entry, request)
            || !ResolveOutcome(state).Concluded) return;

        // The game has ended, not the spell's resolution. Do not move, reveal, or resolve any card.
        state.RemovePendingDecision(decision);
        state.RemoveFromStack(entry.Id);
        if (state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } spell)
            RemoveDepartedCardFromGame(state, spell);
    }

    private bool TryValidateLibraryPickGraveyardSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        if (ValidSavedLibraryPickGraveyard(state)) { error = null; return true; }
        error = "The Magic snapshot contains an invalid library-pick-to-graveyard spell or continuation.";
        return false;
    }

    private bool ValidSavedLibraryPickGraveyard(MatchSnapshot.SnapshotState state)
    {
        var marked = state.ModuleCounters.TryGetValue(LibraryPickGraveyardDecisionCounter, out var marker);
        var questions = state.PendingDecisions.Where(q => q.AbilityId?.StartsWith(LibraryPickBottomRequest.GraveyardPrefix, StringComparison.Ordinal) == true).ToArray();
        if (marked && (marker <= 0 || questions.Length != 1 || state.PendingDecisions.Count != 1)
            || !marked && questions.Length != 0) return false;
        var paymentKeys = state.ModuleCounters.Keys.Where(key => key.StartsWith(LibraryPickGraveyardPaymentPrefix,
            StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var sources = new HashSet<long>();
        var found = false;
        try
        {
            foreach (var entry in state.Stack)
            {
                var source = state.Cards.FirstOrDefault(card => card.Id == entry.SourceCard);
                var spell = source is null ? null : _pool.SpellEntryOf(source.DefinitionId);
                var ability = ParseCardAbility(entry.AbilityJson);
                var paymentKey = LibraryPickGraveyardPaymentKey(entry.Id);
                if (!IsLibraryPickGraveyardProgram(spell) && !IsLibraryPickGraveyardProgram(ability)
                    && !paymentKeys.Contains(paymentKey)) continue;
                if (entry.Kind != StackItemKind.Spell || source is not { IsFaceDown: false, IsToken: false }
                    || source.Controller != entry.Controller || _pool.Find(source.DefinitionId) is not { } definition
                    || spell is not { Effects: [LibraryPickBottomEffect { PutRestInGraveyard: true } effect] }
                    || !ReferenceEquals(spell, ability) || !HasUniqueSavedPhysicalSpell(state, entry, source)
                    || !state.Players.Any(player => player.Id == source.Owner.Value && !player.HasLost)
                    || !state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                    || !sources.Add(entry.SourceCard) || !paymentKeys.Remove(paymentKey)
                    || !HasValidFixedSpellPayment(state, entry, definition, paymentKey)) return false;
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is not { Id.Value: > 0, Source.Value: > 0, ChosenModes.Count: 0 }
                    || plain.Id.Value != entry.Ability || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
                    || !VariableEntryCreatureRecipe.HasNoTargets(plain.Targets, plain.StackTargets, plain.PlayerTargets)) return false;
                if (plain.SuspendedDecisionId is not { } suspended) continue;
                if (!marked || found || suspended != marker || questions is not [var q]
                    || !ReferenceEquals(entry, state.Stack.LastOrDefault()) || entry.Countered
                    || suspended >= state.NextDecisionId || state.ModuleCounters[paymentKey] != 0
                    || q.Id != suspended || q.Player != entry.Controller || q.Kind != nameof(DecisionKind.ChooseOne)
                    || q.AbilityId != LibraryPickBottomRequest.GraveyardPrefix + plain.Id.Value
                    || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival)
                    return false;
                var survivors = state.Players.Where(player => !player.HasLost).Select(player => new PlayerId(player.Id)).ToArray();
                if (MatchResolver.Resolve(state.Players.Count, survivors, Seating, Teams).Concluded) return false;

                var library = ZoneId.Of(ZoneKind.Library, q.Player);
                if (state.Zones.Where(zone => zone.Kind == library.Kind && zone.Owner == library.Owner).ToArray() is not [{ Slot: 0 } pile]
                    || !HasSavedDestination(state, ZoneKind.Hand, q.Player) || !HasSavedDestination(state, ZoneKind.Graveyard, q.Player)) return false;
                var lookedAt = pile.Order.Take(effect.LookCount).Select(id => new CardInstanceId(id)).ToArray();
                if (lookedAt.Length < 2 || lookedAt.Distinct().Count() != lookedAt.Length) return false;
                var names = new List<string>(lookedAt.Length);
                foreach (var id in lookedAt)
                {
                    if (state.Cards.Where(card => card.Id == id.Value).ToArray() is not [var card]
                        || card.Zone != library || card.Owner != q.Player || card.IsToken || PlacementCount(state, id.Value) != 1
                        || _pool.Find(card.DefinitionId) is not { } lookedDefinition) return false;
                    names.Add(lookedDefinition.Name);
                }
                if (q.Prompt != LibraryPickBottomRequest.Prompt(effect.LookCount, names) || q.OptionsJson is null
                    || JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options
                    || !options.SequenceEqual(LibraryPickBottomRequest.OptionsFor(lookedAt, putRestInGraveyard: true))) return false;
                found = true;
            }
        }
        catch (JsonException) { return false; }
        if (found != marked || paymentKeys.Count != 0
            || !TryReadSpellPaymentCounters(state.ModuleCounters, out var payments, out _)) return false;
        var physicalStack = state.Zones.Where(zone => zone.Kind == ZoneKind.Stack).SelectMany(zone => zone.Order).ToHashSet();
        var paying = payments.Values.Select(payment => payment.Card.Value).ToHashSet();
        return !state.Cards.Any(card => !sources.Contains(card.Id)
            && (card.Zone.Kind == ZoneKind.Stack || physicalStack.Contains(card.Id) || paying.Contains(card.Id))
            && IsLibraryPickGraveyardProgram(_pool.SpellEntryOf(card.DefinitionId)));
    }

    private static int PlacementCount(MatchSnapshot.SnapshotState state, long id) =>
        state.Zones.Sum(zone => zone.Order.Count(card => card == id));

    private static bool HasSavedDestination(MatchSnapshot.SnapshotState state, ZoneKind kind, PlayerId player) =>
        state.Zones.Where(zone => zone.Kind == kind && zone.Owner == player).ToArray() is [{ Slot: 0 }];
}
