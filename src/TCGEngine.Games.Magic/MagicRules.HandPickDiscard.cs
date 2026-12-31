// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string HandPickPhasePrefix = "magic.hand-pick:";

    private static string HandPickPhaseKey(long resolution, PlayerId target) =>
        string.Create(CultureInfo.InvariantCulture, $"{HandPickPhasePrefix}{resolution}:{target.Value}");

    /// <summary>Binds each queued or parked reveal-and-choose spell to its target and its open question.</summary>
    private static void CaptureHandPickPhases(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack)
            if (HandPickDiscardRequest.IsProgram(entry.Resolution.Ability) && entry.Resolution.PlayerTargets is [var target])
                counters[HandPickPhaseKey(entry.Resolution.Id.Value, target)] = entry.Resolution.SuspendedDecision?.Value ?? 0;
    }

    private void CompleteHandPickDiscardResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = HandPickDiscardRequest.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        // The life instruction follows the discard, still inside this one resolution.
        ((HandPickDiscardEffect)entry.Resolution.Ability.Effects[0]).ApplyLifeLoss(runtime, entry.Controller);
        ResumeHandPickDiscardProgram(state, entry, runtime);
    }

    private void ResumeHandPickDiscardProgram(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        var remaining = entry.Resolution.Ability.Effects.Skip(1).ToArray();
        if (remaining.Length == 0)
        {
            CompleteResolution(state, entry, runtime);
            return;
        }
        ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
    }

    private static bool IsOpenHandPick(MatchState state, StackEntry entry, out DecisionRequest request)
    {
        request = null!;
        if (entry is not { Kind: StackItemKind.Spell } || !HandPickDiscardRequest.IsProgram(entry.Resolution.Ability)
            || entry.Resolution.SuspendedDecision is not { } id || state.FindPendingDecision(id) is not { } found
            || !HandPickDiscardRequest.IsPick(found) || found.AbilityId != HandPickDiscardRequest.KeyFor(entry.Resolution)) return false;
        request = found;
        return true;
    }

    /// <summary>The game ended at the choice: no card is discarded and the spell does not finish.</summary>
    private void RetireTerminalHandPick(MatchState state)
    {
        if (state.Stack.LastOrDefault() is not { } entry || !IsOpenHandPick(state, entry, out var request)
            || !ResolveOutcome(state).Concluded) return;
        state.RemovePendingDecision(request.Id);
        state.RemoveFromStack(entry.Id);
        if (state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } spell) RemoveDepartedCardFromGame(state, spell);
    }

    /// <summary>A surviving caster finishes the spell when its targeted player left: their hand left with them (CR 800.4a).</summary>
    private void CompleteDepartedHandPicks(MatchState state, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault() is not { Countered: false } entry || !IsOpenHandPick(state, entry, out var request)
            || request.Player != entry.Controller || entry.Resolution.PlayerTargets is not [var target]
            || !state.TryGetPlayer(target, out var victim) || !victim.HasLost
            || !state.TryGetPlayer(entry.Controller, out var caster) || caster.HasLost) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        ((HandPickDiscardEffect)entry.Resolution.Ability.Effects[0]).ApplyLifeLoss(runtime, entry.Controller);
        ResumeHandPickDiscardProgram(state, entry, runtime);
    }

    /// <summary>A departed caster's own question goes with their spell; nothing is answered for them.</summary>
    private static void RetireDepartedHandPickChoice(MatchState state, StackEntry entry)
    {
        if (!state.TryGetPlayer(entry.Controller, out var controller) || !controller.HasLost
            || !IsOpenHandPick(state, entry, out var request)) return;
        state.RemovePendingDecision(request.Id);
    }

    private bool TryValidateHandPickSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid reveal-and-choose discard spell or question.";
        var keys = state.ModuleCounters.Keys.Where(key => key.StartsWith(HandPickPhasePrefix, StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        var questions = state.PendingDecisions.Where(q => q.AbilityId?.StartsWith(HandPickDiscardRequest.Prefix, StringComparison.Ordinal) == true).ToArray();
        var open = 0;
        try
        {
            foreach (var entry in state.Stack)
            {
                var ability = ParseCardAbility(entry.AbilityJson);
                if (!HandPickDiscardRequest.IsProgram(ability)) continue;
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (entry.Kind != StackItemKind.Spell || plain is not { PlayerTargets: [var target], Targets.Count: 0, StackTargets.Count: 0, ChosenModes.Count: 0 }
                    || plain.Id.Value != entry.Ability || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
                    || !keys.Remove(HandPickPhaseKey(entry.Ability, target))
                    || state.ModuleCounters[HandPickPhaseKey(entry.Ability, target)] != (plain.SuspendedDecisionId ?? 0)) return false;
                if (plain.SuspendedDecisionId is not { } decision) continue;
                if (++open > 1 || entry.Countered || !ReferenceEquals(entry, state.Stack.LastOrDefault()) || decision <= 0 || decision >= state.NextDecisionId
                    || state.PendingDecisions.Count != 1 || questions is not [var q] || q.Id != decision || q.Player != entry.Controller
                    || q.AbilityId != HandPickDiscardRequest.Prefix + entry.Ability || q.Kind != nameof(DecisionKind.ChooseCard)
                    || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival
                    || q.OptionsJson is null
                    || !state.Players.Any(p => p.Id == entry.Controller.Value && !p.HasLost) || !state.Players.Any(p => p.Id == target.Value && !p.HasLost)
                    || MatchResolver.Resolve(state.Players.Count, state.Players.Where(p => !p.HasLost).Select(p => new PlayerId(p.Id)).ToArray(),
                        Seating, Teams).Concluded
                    || state.Cards.Where(card => card.Id == entry.SourceCard).ToArray() is not [{ IsFaceDown: false, IsToken: false } source]
                    || source.Zone.Kind != ZoneKind.Stack) return false;
                var hand = ZoneId.Of(ZoneKind.Hand, target);
                if (state.Zones.Where(zone => zone.Kind == hand.Kind && zone.Owner == hand.Owner).ToArray() is not [{ Slot: 0 } pile]) return false;
                var cards = new List<(CardInstanceId, CardDefinition)>();
                foreach (var id in pile.Order)
                {
                    if (state.Cards.Where(card => card.Id == id).ToArray() is not [var card] || card.Zone != hand || card.Owner != target
                        || card.IsToken || PlacementCount(state, id) != 1 || _pool.Find(card.DefinitionId) is not { } definition) return false;
                    cards.Add((new CardInstanceId(id), definition));
                }
                var effect = (HandPickDiscardEffect)ability!.Effects[0];
                var expected = HandPickDiscardRequest.OptionsFor(cards, effect.Filter);
                if (expected.Length < 2 || q.Prompt != HandPickDiscardRequest.Prompt(target, effect.Filter)
                    || JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options || !options.SequenceEqual(expected)) return false;
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException) { return false; }
        if (keys.Count != 0 || questions.Length != open) return false;
        error = null;
        return true;
    }
}
