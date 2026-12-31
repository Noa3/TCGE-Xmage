// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string ReverieDrawRemainingCounter = "magic.reverie.draw-remaining";
    private const string CreatureEntryDrawRemainingCounter = "magic.creature-entry.draw-remaining";
    private const string EntryLootDiscardCounter = "magic.entry-loot.discard-question";
    private sealed record ParkedEntryLifeDrawEvent(long StackItem, long Resolution, int Controller, string Printing, int Remaining) : GameEvent;

    private static string? CountedEntryDrawSource(ICardAbility? ability) => CountedAuraRecipe.ReverieTriggerSource(ability)
        ?? CreatureEntryCountDrawRecipe.TriggerSource(ability) ?? DeathCounterDrawRecipe.DrawSource(ability)
        ?? LifebloodHydraRecipe.DeathSource(ability) ?? HydroidKrasisRecipe.CastSource(ability) ?? RaidEntryRecipe.DrawSource(ability)
        ?? ArtifactEntryGraveyardDrawRecipe.Source(ability) ?? SupplyArtifactRecipe.DrawEntrySource(ability)
        ?? ManaConversionArtifactRecipe.EntrySource(ability) ?? CreatureControlArtifactRecipe.EntrySource(ability)
        ?? DistinctManaArtifactRecipe.EntrySource(ability) ?? FoodDrawArtifactRecipe.Source(ability) ?? OmenEnchantmentRecipe.DrawEntrySource(ability)
        ?? EntryLootRecipe.Source(ability) ?? EntryRummageRecipe.Source(ability) ?? EntryLifeDrawRecipe.Source(ability)
        ?? FixedSelfDeathDrawRecipe.Source(ability);

    private static string CountedEntryDrawCounter(ICardAbility ability) => CountedAuraRecipe.ReverieTriggerSource(ability) is not null
        ? ReverieDrawRemainingCounter : CreatureEntryDrawRemainingCounter;

    private static bool IsCommanderCountedEntryDrawProgram(StackEntry entry) => entry is { Kind: StackItemKind.TriggeredAbility, Countered: false }
        && entry.SourceCard.IsValid && entry.Resolution.Source == entry.SourceCard && entry.Resolution.Controller == entry.Controller
        && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0
        && entry.Resolution.PlayerTargets.Count == 0 && entry.Resolution.ChosenModes.Count == 0
        && CountedEntryDrawSource(entry.Resolution.Ability) is not null;

    private static void CaptureCountedEntryDrawProgress(MatchState state, IDictionary<string, long> counters)
    {
        if (state.Stack.LastOrDefault() is not { } entry || !IsCommanderCountedEntryDrawProgram(entry)
            || entry.Resolution.SuspendedDecision is not { } id) return;
        // Preserve the already-determined suffix. A concession can change the battlefield
        // while a replacement decision is open, so the current Aura count is not its proof.
        var pending = state.FindPendingDecision(id);
        if (pending is not null && EntryRummageRequest.IsContinuation(entry, pending))
        {
            counters[EntryRummageQuestionCounter] = id.Value;
            return;
        }
        if (EntryLootRecipe.Source(entry.Resolution.Ability) is not null && pending is { Kind: DecisionKind.ChooseCard })
        {
            counters[EntryLootDiscardCounter] = id.Value;
            return;
        }
        if (OmenEnchantmentRecipe.DrawEntrySource(entry.Resolution.Ability) is not null && pending is not null && EntryScryRequest.IsScry(pending)) return;
        counters[CountedEntryDrawCounter(entry.Resolution.Ability)] = pending is { } request
            && TryReadCommanderDrawReplacement(entry, request, out _, out _, out _, out var remaining, out _) ? remaining : -1;
    }

    private bool TryValidateCountedEntryDrawSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        if (!TryReadEntryLootPhases(state.ModuleCounters, out var lootPhases)) return InvalidEntryLootPhase(out error);
        if (!TryReadEntryRummagePhases(state.ModuleCounters, out var rummagePhases)) return InvalidEntryRummagePhase(out error);
        var reverieMarker = state.ModuleCounters.GetValueOrDefault(ReverieDrawRemainingCounter);
        var creatureMarker = state.ModuleCounters.GetValueOrDefault(CreatureEntryDrawRemainingCounter);
        var discardMarker = state.ModuleCounters.GetValueOrDefault(EntryLootDiscardCounter);
        var rummageMarker = state.ModuleCounters.GetValueOrDefault(EntryRummageQuestionCounter);
        if (reverieMarker != 0 && creatureMarker != 0 || discardMarker != 0 && (reverieMarker != 0 || creatureMarker != 0)
            || rummageMarker != 0 && (reverieMarker != 0 || creatureMarker != 0 || discardMarker != 0))
            return InvalidReverieDrawSnapshot(out error);
        var rummageQuestions = state.PendingDecisions.Where(q => EntryRummageRequest.IsChoice(q.AbilityId, q.Prompt)).ToArray();
        var rummageParked = false;
        var lootDiscardParked = false;
        var parked = false;
        try
        {
            foreach (var saved in state.Stack)
            {
                var ability = ParseCardAbility(saved.AbilityJson);
                if (CountedEntryDrawSource(ability) is not { } printing) continue;
                var loot = EntryLootRecipe.Source(ability) is not null;
                var rummage = EntryRummageRecipe.Source(ability) is not null;
                var fixedDeathDraw = FixedSelfDeathDrawRecipe.Source(ability) is not null;
                var lifeDrawCount = EntryLifeDrawRecipe.DrawCount(ability);
                var marker = state.ModuleCounters.GetValueOrDefault(CountedEntryDrawCounter(ability!));
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                var physical = state.Cards.Where(card => card.Id == saved.SourceCard).Take(2).ToArray();
                if (_pool.Find(printing) is not { } definition || !(CountedAuraRecipe.SupportsReverieTrigger(definition, ability)
                        || CreatureEntryCountDrawRecipe.Supports(definition, ability)
                        || ability is TriggeredAbility death && (DeathCounterDrawRecipe.SupportsDraw(definition, death)
                            || LifebloodHydraRecipe.Supports(definition, death) || HydroidKrasisRecipe.Supports(definition, death)
                            || RaidEntryRecipe.Supports(definition, death) || ArtifactEntryGraveyardDrawRecipe.Supports(definition, death)
                            || SupplyArtifactRecipe.SupportsEntry(definition, death) || ManaConversionArtifactRecipe.SupportsEntry(definition, death)
                            || CreatureControlArtifactRecipe.SupportsEntry(definition, death) || DistinctManaArtifactRecipe.SupportsEntry(definition, death)
                            || FoodDrawArtifactRecipe.Supports(definition, death) || OmenEnchantmentRecipe.SupportsDrawEntry(definition, death)
                            || loot && EntryLootRecipe.Supports(definition, death) && EntryLootRecipe.Accept(_pool, definition)
                            || rummage && EntryRummageRecipe.Supports(definition, death) && EntryRummageRecipe.Accept(_pool, definition)
                            || lifeDrawCount > 0 && EntryLifeDrawRecipe.Supports(definition, death)
                            || fixedDeathDraw && FixedSelfDeathDrawRecipe.Supports(definition, death)))
                    || !(physical is [var source] && source.DefinitionId == printing
                        || physical.Length == 0 && (lifeDrawCount > 0 || fixedDeathDraw
                            ? HasSavedEntryDeparture(state, saved.SourceCard, printing, saved.Controller)
                                && !state.Zones.Any(zone => zone.Order.Contains(saved.SourceCard))
                            : state.Players.Any(player => player.HasLost)))
                    || saved.Kind != StackItemKind.TriggeredAbility || saved.SourceCard <= 0
                    || plain is not { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0 }
                    || plain.Id.Value <= 0 || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard
                    || plain.Controller != saved.Controller)
                    return InvalidReverieDrawSnapshot(out error);
                var key = FormattableString.Invariant($"{CommanderDrawReplacementPrefix}{saved.Ability}:");
                var questions = state.PendingDecisions.Where(q => q.AbilityId?.StartsWith(key, StringComparison.Ordinal) == true).Take(2).ToArray();
                if (lifeDrawCount > 0)
                {
                    bool WasParked(int remaining) => HasSavedResolutionEvent(state,
                        new ParkedEntryLifeDrawEvent(saved.Id, saved.Ability, saved.Controller.Value, printing, remaining));
                    // A save without a choice may be queued, but not after life gain already ran.
                    if (plain.SuspendedDecisionId is null ? Enumerable.Range(1, lifeDrawCount).Any(WasParked)
                        : marker < 1 || marker > lifeDrawCount || !WasParked((int)marker))
                        return InvalidReverieDrawSnapshot(out error);
                }
                if (loot)
                {
                    var discardKey = FormattableString.Invariant($"discard:{saved.Ability}");
                    var discards = state.PendingDecisions.Where(q => q.AbilityId == discardKey).Take(2).ToArray();
                    if (!lootPhases.Remove(saved.Ability, out var phase)) return InvalidEntryLootPhase(out error);
                    switch (phase)
                    {
                        case EntryLootPhase.Queued when plain.SuspendedDecisionId is null && questions.Length == 0 && discards.Length == 0:
                            continue;
                        case EntryLootPhase.DrawReplacement when plain.SuspendedDecisionId is { } drawId
                            && questions is [var drawQuestion] && drawQuestion.Id == drawId && discards.Length == 0:
                            // The counted-draw checks below validate the bound replacement and library object.
                            break;
                        case EntryLootPhase.Discard when discards is [var discard] && questions.Length == 0
                            && discardMarker > 0 && plain.SuspendedDecisionId == discardMarker && discard.Id == discardMarker:
                            if (parked || saved.Countered || !ReferenceEquals(saved, state.Stack.LastOrDefault())
                                || !ValidEntryLootDiscardSnapshot(state, discard, plain.Controller))
                                return InvalidReverieDrawSnapshot(out error);
                            parked = lootDiscardParked = true;
                            continue;
                        default:
                            return InvalidEntryLootPhase(out error);
                    }
                }
                if (rummage)
                {
                    if (!rummagePhases.Remove(saved.Ability, out var phase)) return InvalidEntryRummagePhase(out error);
                    switch (phase)
                    {
                        case EntryRummagePhase.Queued when plain.SuspendedDecisionId is null && questions.Length == 0:
                            continue;
                        case EntryRummagePhase.Discard when questions.Length == 0 && plain.SuspendedDecisionId is { } choiceId
                            && choiceId == rummageMarker && rummageQuestions is [var choice]:
                            if (parked || saved.Countered || !ReferenceEquals(saved, state.Stack.LastOrDefault())
                                || !ValidEntryRummageSnapshot(state, choice, plain.Id, plain.Controller, rummageMarker))
                                return InvalidReverieDrawSnapshot(out error);
                            parked = rummageParked = true;
                            continue;
                        case EntryRummagePhase.DrawReplacement when plain.SuspendedDecisionId is { } drawId
                            && questions is [var drawQuestion] && drawQuestion.Id == drawId:
                            // The counted-draw checks below bind the choice to the current library object.
                            break;
                        default:
                            return InvalidEntryRummagePhase(out error);
                    }
                }
                if (plain.SuspendedDecisionId is not { } id)
                {
                    if (questions.Length != 0) return InvalidReverieDrawSnapshot(out error);
                    continue;
                }
                // While the prefix is parked, the scry snapshot validator checks the full question and library.
                var omen = OmenEnchantmentRecipe.DrawEntrySource(ability) is not null;
                if (omen && marker == 0 && questions.Length == 0 && ReferenceEquals(saved, state.Stack.LastOrDefault())
                    && state.ModuleCounters.GetValueOrDefault(EntryScryDecisionCounter) == id
                    && state.PendingDecisions.Any(q => q.Id == id && q.AbilityId == $"magic.entry-scry:{plain.Id.Value}"))
                    continue;
                if (parked || Commander is null || !ReferenceEquals(saved, state.Stack.LastOrDefault()) || saved.Countered
                    || marker <= 0 || id <= 0 || id >= state.NextDecisionId || questions is not [var q] || q.Id != id
                    || state.PendingDecisions.Count != 1 || state.PendingPayments.Count != 0
                    || q.Player != saved.Controller || q.Kind != nameof(DecisionKind.YesNo) || q.Prompt != CommanderHandReplacementPrompt
                    || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival
                    || q.OptionsJson is null || !state.Players.Any(p => p.Id == q.Player.Value && !p.HasLost))
                    return InvalidReverieDrawSnapshot(out error);
                var resolution = new AbilityResolution(plain.Id, ability!, plain.Source, plain.Controller, plain.Targets,
                    plain.ChosenModes, plain.StackTargets, plain.PlayerTargets);
                var decision = new DecisionId(id);
                resolution.SuspendForDecision(decision);
                var entry = new StackEntry(new StackItemId(saved.Id), plain.Source, plain.Id, saved.Description,
                    saved.Controller, resolution, saved.Kind);
                var options = JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson);
                if (options is null) return InvalidReverieDrawSnapshot(out error);
                var request = new DecisionRequest(decision, q.Player, DecisionKind.YesNo, q.Prompt, options,
                    q.MinSelections, q.MaxSelections, q.AbilityId);
                var library = ZoneId.Of(ZoneKind.Library, q.Player);
                var zones = state.Zones.Where(z => new ZoneId(z.Kind, z.Owner, z.Slot) == library).Take(2).ToArray();
                if (!TryReadCommanderDrawReplacement(entry, request, out var card, out var move, out _, out var remaining, out _)
                    || remaining != marker || !options.SequenceEqual(CommanderDrawReplacementOptions(card))
                    || (RaidEntryRecipe.DrawSource(ability) is not null || ArtifactEntryGraveyardDrawRecipe.Source(ability) is not null
                        || SupplyArtifactRecipe.DrawEntrySource(ability) is not null || ManaConversionArtifactRecipe.EntrySource(ability) is not null
                        || CreatureControlArtifactRecipe.EntrySource(ability) is not null || DistinctManaArtifactRecipe.EntrySource(ability) is not null
                        || FoodDrawArtifactRecipe.Source(ability) is not null || omen || loot || rummage || fixedDeathDraw) && remaining != 1
                    || (LifebloodHydraRecipe.DeathSource(ability) is not null || HydroidKrasisRecipe.CastSource(ability) is not null)
                        && !ValidObservedDrawCount(state, plain.Id, remaining, HydroidKrasisRecipe.CastSource(ability) is not null)
                    || state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(card)) != 1
                    || state.ModuleCounters.GetValueOrDefault(CommanderReturnStateKey(card, "move")) != move
                    || zones is not [var zone] || zone.Order?.FirstOrDefault() != card.Value
                    || !state.Cards.Any(c => c.Id == card.Value && c.Owner == q.Player && c.Zone == library))
                    return InvalidReverieDrawSnapshot(out error);
                parked = true;
            }
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return InvalidReverieDrawSnapshot(out error);
        }
        if (lootPhases.Count != 0 || !lootDiscardParked && discardMarker != 0) return InvalidEntryLootPhase(out error);
        if (rummagePhases.Count != 0) return InvalidEntryRummagePhase(out error);
        return (rummageParked || rummageMarker == 0 && rummageQuestions.Length == 0)
            && (parked || reverieMarker == 0 && creatureMarker == 0)
            || InvalidReverieDrawSnapshot(out error);
    }

    private static bool ValidEntryLootDiscardSnapshot(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotDecision saved,
        PlayerId controller)
    {
        if (saved.Id >= state.NextDecisionId || state.PendingDecisions.Count != 1 || state.PendingPayments.Count != 0
            || saved.Player != controller || saved.Kind != nameof(DecisionKind.ChooseCard) || saved.Prompt != "discard a card"
            || saved.MinSelections != 1 || saved.MaxSelections != 1 || saved.RequiresOrdering || saved.TapOnArrival
            || saved.MoveToZone != ZoneId.Of(ZoneKind.Graveyard, controller) || saved.OptionsJson is null
            || !state.Players.Any(player => player.Id == controller.Value && !player.HasLost)) return false;
        var options = JsonSerializer.Deserialize<DecisionOption[]>(saved.OptionsJson);
        return options is not null && options.All(option => option is not null)
            && HasTargetedDiscardSnapshotOptions(state, new DecisionRequest(new DecisionId(saved.Id), controller,
                DecisionKind.ChooseCard, saved.Prompt, options, 1, 1, saved.AbilityId), 1);
    }

    private static bool InvalidReverieDrawSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an invalid counted entry draw continuation (including Sage's Reverie).";
        return false;
    }
}
