// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EntryReturnDecisionCounter = "magic.entry-return.question";
    private const string OptionalEntryTargetCounter = "magic.targeted-entry.optional-target";

    private bool TryValidateFixedTargetFreeEntries(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting,
        out string? error)
    {
        error = "The Magic snapshot contains an invalid fixed target-free entry trigger.";
        static string? Source(TriggeredAbility ability) => EntryTeamBoostRecipe.Source(ability)
            ?? EntryLifeChangeRecipe.Source(ability) ?? EntryGroupUntapRecipe.Source(ability) ?? FixedEntryManaRecipe.Source(ability)
            ?? (EntrySeekRecipe.IsTrigger(ability) ? EntrySeekRecipe.Printing : null)
            ?? EachPlayerUpkeep.Source(ability);
        static string ErrorFor(TriggeredAbility ability) => CopperTabletRecipe.IsUpkeep(ability)
            ? "The Magic snapshot contains an invalid Copper Tablet upkeep trigger."
            : KarmaRecipe.IsUpkeep(ability) ? "The Magic snapshot contains an invalid Karma upkeep trigger."
            : EntrySeekRecipe.IsTrigger(ability) ? "The Magic snapshot contains an invalid entry Seek trigger."
            : EntryTeamBoostRecipe.Source(ability) is not null ? "The Magic snapshot contains an invalid entry team boost."
            : EntryGroupUntapRecipe.Source(ability) is not null ? "The Magic snapshot contains an invalid entry group untap trigger."
                : FixedEntryManaRecipe.Source(ability) is not null ? "The Magic snapshot contains an invalid fixed entry-mana trigger."
                : "The Magic snapshot contains an invalid entry life-change trigger.";
        bool ValidSource(string id, TriggeredAbility ability, long source, PlayerId controller) => source > 0
            && _pool.Find(id) is { } definition
            && (EntryTeamBoostRecipe.Supports(definition, ability) && EntryTeamBoostRecipe.Accept(_pool, definition)
                || EntryLifeChangeRecipe.Supports(definition, ability) && EntryLifeChangeRecipe.Accept(_pool, definition)
                || EntryGroupUntapRecipe.Supports(definition, ability) && EntryGroupUntapRecipe.Accept(_pool, definition)
                || EntrySeekRecipe.Supports(definition, ability) && EntrySeekRecipe.Accept(_pool, definition)
                || CopperTabletRecipe.Supports(definition, ability) && CopperTabletRecipe.Accept(_pool, definition)
                || KarmaRecipe.Supports(definition, ability) && KarmaRecipe.Accept(_pool, definition)
                || FixedEntryManaRecipe.Supports(definition, ability) && ImportedTextCoverage.AcceptFixedEntryMana(_pool, definition))
            && state.Players.Any(player => player.Id == controller.Value && !player.HasLost)
            && state.TurnOrder.Contains(controller.Value)
            && (HasSavedEntrySource(state, source, id)
                || (FixedEntryManaRecipe.Source(ability) is not null || EntrySeekRecipe.IsTrigger(ability) || EachPlayerUpkeep.Source(ability) is not null
                    ? HasSavedEntryDeparture(state, source, id, controller)
                    : state.Players.Any(player => player.HasLost) && state.Cards.All(card => card.Id != source)))
            && (!EntrySeekRecipe.IsTrigger(ability) || SavedTriggerSourcePlacementMatches(state, source)
                && SavedSeekLibraryPlacementMatches(state, controller))
            && (EachPlayerUpkeep.Source(ability) is null || source < state.NextCardId && SavedTriggerSourcePlacementMatches(state, source));

        bool ValidEvent(TriggeredAbility ability, EventController? witness) => EachPlayerUpkeep.Source(ability) is null
            || EachPlayerUpkeep.HasUpkeepPlayer(witness) && state.Phase == nameof(MagicPhase.Upkeep)
                && IsSavedActivePlayer(state, witness!.Player.Value) && state.Players.Any(player => player.Id == witness.Player.Value);

        foreach (var pending in waiting)
            if (Source(pending.Ability) is { } id
                && (pending.TargetDecisionId is not null || pending.Targets.Count != 0 || pending.EventSubjects.Count != 0
                    || !ValidEvent(pending.Ability, pending.EventController)
                    || !ValidSource(id, pending.Ability, pending.Source.Value, pending.Controller)))
            {
                error = ErrorFor(pending.Ability);
                return false;
            }

        try
        {
            foreach (var entry in state.Stack)
            {
                if (ParseCardAbility(entry.AbilityJson) is not TriggeredAbility ability
                    || Source(ability) is not { } id) continue;
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is not { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0,
                        SuspendedDecisionId: null }
                    || plain.Id.Value != entry.Ability || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
                    || entry.Kind != StackItemKind.TriggeredAbility || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)
                    || !ValidEvent(ability, plain.EventController)
                    || !ValidSource(id, ability, entry.SourceCard, entry.Controller))
                {
                    error = ErrorFor(ability);
                    return false;
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { return false; }
        error = null;
        return true;
    }

    private static MatchSnapshot.SnapshotZone? UniqueSavedSeekZone(MatchSnapshot.SnapshotState state, ZoneId id) =>
        state.Zones.Where(zone => new ZoneId(zone.Kind, zone.Owner, zone.Slot) == id).Take(2).ToArray()
            is [var saved] ? saved : null;

    private static bool SavedTriggerSourcePlacementMatches(MatchSnapshot.SnapshotState state, long source)
    {
        // The registry and zone order hydrate independently. A source can have moved; if its
        // owner's departure was recorded, it must instead be absent from every ordered zone.
        if (state.Zones is null || state.Zones.Any(zone => zone?.Order is null)) return false;
        if (state.Cards.FirstOrDefault(card => card.Id == source) is not { } card)
            return state.Zones.All(zone => !zone.Order.Contains(source));
        return UniqueSavedSeekZone(state, card.Zone) is { } current
            && current.Order.Count(id => id == source) == 1
            && !state.Zones.Any(zone => !ReferenceEquals(zone, current) && zone.Order.Contains(source));
    }

    private static bool SavedSeekLibraryPlacementMatches(MatchSnapshot.SnapshotState state, PlayerId controller)
    {
        var library = ZoneId.Of(ZoneKind.Library, controller);
        if (UniqueSavedSeekZone(state, library) is not { } saved) return false;

        // A missing ordered ID silently narrows the candidates; an extra ID can seek from the
        // wrong zone or fail on lookup. Reconcile the whole pile without changing its order.
        var occupants = new HashSet<long>();
        foreach (var card in state.Cards.Where(card => card.Zone == library))
            if (!occupants.Add(card.Id)) return false;
        return saved.Order.Count == occupants.Count && occupants.SetEquals(saved.Order)
            && !state.Cards.Any(card => card.Zone != library && occupants.Contains(card.Id))
            && !state.Zones.Any(zone => !ReferenceEquals(zone, saved) && zone.Order.Any(occupants.Contains));
    }

    public IReadOnlyDictionary<string, long> CounterValues(MatchState state)
    {
        var counters = new Dictionary<string, long>(CounterValues());
        CaptureCounterSources(state, counters);
        CaptureBlessingPumps(state, counters);
        CaptureDiskActivations(state, counters);
        CaptureDepartedEntryManaSources(state, counters);
        CaptureBalanceCounters(state, counters);
        CaptureEachOpponentDiscardCounters(counters);
        CaptureEntryLandPaymentQuestion(state, counters);
        CaptureSpellbombPaymentQuestion(state, counters);
        CaptureColoredUpkeepPayment(state, counters);
        CaptureCharmPayment(state, counters);
        CaptureOptionalTriggerDrawDecision(state, counters);
        CaptureCountedEntryDrawProgress(state, counters);
        CaptureEntryLootPhases(state, counters);
        CaptureEntryRummagePhases(state, counters);
        CaptureRelicChoice(state, counters);
        CaptureCommanderAbilityDrawSources(state, counters);
        CaptureActivatedLootDecision(state, counters);
        CaptureCastingSacrificeValues(state, counters);
        CaptureFixedDamageSweepPayments(state, counters);
        CaptureControlledLandCountDamagePayments(state, counters);
        CaptureBraingeyserSnapshots(state, counters);
        CaptureTargetedXSpellSnapshots(state, counters);
        CaptureSpellBlastSnapshots(state, counters);
        CaptureScepterDiscards(state, counters);
        CaptureTargetedMassDestructionPhases(state, counters);
        CaptureHandPickPhases(state, counters);
        CaptureLavaDamagePayments(state, counters);
        CaptureTacticalAdvantagePayments(state, counters);
        CaptureTokenSpellPayments(state, counters);
        CaptureAttackingCreatureBoostPayments(state, counters);
        CaptureExtraTurnPayments(state, counters);
        CaptureTurnLandPlayPayments(state, counters);
        CaptureInstillUses(state, counters);
        CaptureUpToTwoGraveyardReturnPayments(state, counters);
        CaptureArtifactReanimationState(state, counters);
        CaptureOwnGraveyardLibraryTopState(state, counters);
        CaptureCounterDestinationState(state, counters);
        CaptureLibraryPickGraveyardPayments(state, counters);
        CaptureTwiddleState(state, counters);
        CaptureBlackViseCastSnapshot(state, counters);
        CaptureWarpSnapshot(state, counters);
        CaptureBlackViseLinkedSeats(state, counters);
        CaptureBlackViseUpkeep(state, counters);
        CaptureBerserkBindings(state, counters);
        CaptureJourneySnapshot(state, counters);
        CaptureTawnosSnapshot(state, counters);
        counters[DelayedUpkeepDraw.Counter] = state.Players.Sum(player => (long)player.Delayed.Count(DelayedUpkeepDraw.IsTagged));
        // Bind an open delayed-trigger order independently of its editable saved prompt and ability ID.
        counters[DelayedUpkeepDraw.OrderCounter] = _waitingTriggers.Any(pending => pending.Ability.Id.EndsWith(NextUpkeepCantripRecipe.TriggerSuffix, StringComparison.Ordinal))
            && state.PendingDecisions.FirstOrDefault(question => question.AbilityId == EntryTriggerOrderAbility) is { } order ? order.Id.Value : 0;
        CaptureBasiliskCombat(state, counters);
        var questions = state.PendingDecisions.Where(question => IsEntryReturnTargetQuestion(question) || IsOptionalEntryReturnQuestion(question)).ToArray();
        // Capture causal suspension separately from the editable saved question fields.
        // No mutable rules-side continuation is introduced, and unrelated games keep their counters.
        counters[EntryReturnDecisionCounter] = questions.Length == 0 ? 0 : questions.Length == 1 ? questions[0].Id.Value : -1;
        var top = state.Stack.LastOrDefault();
        if (top?.Resolution.Ability.Effects is [LibraryPickBottomEffect { PutRestInGraveyard: true }]
            && top.Resolution.SuspendedDecision is { } graveyardPick)
            counters[LibraryPickGraveyardDecisionCounter] = graveyardPick.Value;
        if (top is not null && LocusLandRecipe.IsTrenchpostMill(top.Resolution.Ability)
            && top.Resolution.SuspendedDecision is { } millQuestion)
            counters[TrenchpostMilledCounter] = state.FindPendingDecision(millQuestion)?.MinSelections ?? -1;
        if (top?.Resolution.Ability.Effects is [EntryLandReturnEffect]
            && top.Resolution.SuspendedDecision is { } landQuestion)
            counters[EntryLandReturnDecisionCounter] = landQuestion.Value;
        if (top?.Resolution.Ability.Effects is [SurveilOneEffect { IsTerminal: true }]
            && top.Resolution.SuspendedDecision is { } surveilQuestion)
            counters[EntrySurveilDecisionCounter] = surveilQuestion.Value;
        if (ExploreChoice.IsProgram(top?.Resolution.Ability) && top!.Resolution.SuspendedDecision is { } exploreQuestion)
            counters[ExploreDecisionCounter] = exploreQuestion.Value;
        counters[EntryScryDecisionCounter] = top is not null && EntryScryRequest.Instruction(top.Resolution.Ability) is not null
            && top.Resolution.SuspendedDecision is { } scryQuestion
            && state.FindPendingDecision(scryQuestion) is { } scry && EntryScryRequest.IsScry(scry) ? scryQuestion.Value : 0;
        counters[EntryLibrarySearchDecisionCounter] = EntryLibrarySearchRequest.Instruction(top?.Resolution.Ability) is not null
            && top!.Resolution.SuspendedDecision is { } searchQuestion
            // The program may wait for another of its questions ("you may sacrifice a land. If you do, search ...").
            && state.FindPendingDecision(searchQuestion) is { } entrySearch && EntryLibrarySearchRequest.IsQuestion(entrySearch)
            ? searchQuestion.Value : 0;
        if (top is not null && IsManipulateFateDrawProgram(top) && top.Resolution.SuspendedDecision is { } fateDraw
            && state.FindPendingDecision(fateDraw) is { } fateDrawRequest && IsCommanderDrawReplacement(fateDrawRequest))
            counters[ManipulateFateDrawQuestionCounter] = fateDraw.Value;
        // Keep last-known target control separate from the caster and the editable question/key.
        // This is structural consistency, not authentication against coherently rewritten saves.
        if (top?.Resolution.Ability.Effects is [EntryLibrarySearchEffect { ExileTargetController: true }]
            && top.Resolution.SuspendedDecision is { } recipientQuestion
            && state.PendingDecisions.FirstOrDefault(question => question.Id == recipientQuestion) is { } search)
            counters[EntryLibrarySearchRecipientCounter] = (long)search.Player.Value + 1;
        // Bind the selected physical object independently of the editable serialized resolution.
        // Recognize registered legacy questions too, so recapturing a valid older save upgrades it.
        counters[OptionalEntryTargetCounter] = top is { Kind: StackItemKind.TriggeredAbility, Countered: false }
            && top.Resolution.Ability is TriggeredAbility { Effects: [OptionalTargetedEntryEffect] }
            && (top.Resolution.SuspendedDecision is not null || questions.Any(question => OptionalEntryReturnFor(state, question) == top))
            ? top.Resolution.Targets.Count == 1 ? top.Resolution.Targets[0].Value : -1 : 0;
        return counters;
    }

    public bool TryValidateSnapshotDecisions(MatchSnapshot.SnapshotState state, out string? error)
    {
        // Other preflights project the incoming board and read these land types and creature stats.
        if (!TryValidateTeamTurnSnapshot(state, out error)) return false;
        if (!TryValidateLiegeEffects(state, out error)) return false;
        if (!TryValidateCombatOpeningSnapshot(state, out error)) return false;
        if (!TryValidateAttackBandSnapshot(state, out error)) return false;
        // CR 802: a saved attack on several players (MagicRules.AttackMultiplePlayers.cs).
        if (!TryValidateSplitAttackSnapshot(state, out error)) return false;
        if (!TryValidateBlockerPileSnapshot(state, out error)) return false;
        if (!ValidateExtraTurnSnapshot(state, out error)) return false;
        if (!ValidateRoyalSnapshot(state, out error)) return false;
        if (!TryValidateBalanceSnapshot(state, out error)) return false;
        if (!TryValidateGraveyardOrderSnapshot(state, out error)) return false;
        if (!TryValidateModalExileModes(state, out error)) return false;
        if (!TryValidateCounterDestinationSnapshot(state, out error)) return false;
        if (!TryValidateCopiedChannelStack(state, out error)) return false;
        if (!TryValidateCopyTargetSnapshot(state, out error)) return false;
        if (!TryValidateChannelGrants(state, out error)) return false;
        if (!TryValidatePlanechaseSnapshot(state, out error)) return false;
        if (!TryValidateSpellRestrictions(state, out error)) return false;
        if (!TryValidateBraingeyserSnapshots(state, out error)) return false;
        if (!TryValidateTargetedXSpellSnapshots(state, howl: false, out error)
            || !TryValidateTargetedXSpellSnapshots(state, howl: true, out error)) return false;
        if (!TryValidateSpellBlastSnapshots(state, out error)) return false;
        if (!TryValidateScepterDiscards(state, out error)) return false;
        if (!TryValidateUpToTwoGraveyardReturnSnapshot(state, out error)) return false;
        if (!TryValidateArtifactEntrySnapshot(state, out error)) return false;
        if (!TryValidateElementalBlastSnapshot(state, out error)) return false;
        if (!TryValidateOwnGraveyardLibraryTopSnapshot(state, out error)) return false;
        if (!TryValidateBlackViseCastSnapshot(state, out error)) return false;
        if (!TryValidateWarpSnapshot(state, out error)) return false;
        if (!TryValidateBlackViseLinkedSeats(state, out error)) return false;
        if (!TryValidateRequiredTargetLocks(state, out error)) return false;
        if (!TryValidateTwiddleState(state, out error)) return false;
        if (!TryValidateInstillSnapshot(state, out error)) return false;
        if (!TryValidateBlessingPumps(state, out error)) return false;
        if (!TryValidateDiskActivations(state, out error)) return false;
        if (!MagicCardPool.TryValidateLandPlayLedger(state, out error)) return false;
        if (!TryValidateTurnLandPlayGrants(state, out error)) return false;
        if (!TryValidateRaidSnapshot(state, out error)) return false;
        if (!TryValidateDeclaredAttackProtection(state, out error)) return false;
        if (!TryValidateCastingDiscardSnapshot(state, out error)) return false;
        if (!TryValidateCastingSacrificeSnapshot(state, out error)) return false;
        if (!TryValidateCastingSacrificeValueSnapshot(state, out error)) return false;
        if (!TryValidateDelayedDrawSnapshot(state, out error)) return false;
        if (!TryValidateCounterSourceSnapshot(state, out error)) return false;
        if (!TryValidateEntryLandPaymentSnapshot(state, out error)) return false;
        if (!TryValidateSpellbombPaymentSnapshot(state, out error)) return false;
        if (!TryValidateColoredUpkeepPayment(state, out error)) return false;
        if (!TryValidateCountedEntryDrawSnapshot(state, out error)) return false;
        if (!TryValidateRelicSnapshot(state, out error)) return false;
        if (!TryValidateNextUntapRestrictions(state, out error)) return false;
        if (!TryValidateCommanderAbilityDrawSnapshot(state, out var drawSources, out error)) return false;
        if (!TryValidateAetherSpellbombSnapshot(state, out error)) return false;
        if (!TryValidateActivatedLootSnapshot(state, drawSources, out error)) return false;
        if (!TryValidateEntryLandReturnSnapshot(state, out error)) return false;
        if (!TryValidateEntryScrySnapshot(state, out error)) return false;
        if (!TryValidateTerrainPlacementSnapshot(state, out error)) return false;
        if (!TryValidateBeaconSnapshot(state, out error)) return false;
        if (!TryValidateEntrySurveilSnapshot(state, out error)) return false;
        if (!TryValidateLibraryPickGraveyardSnapshot(state, out error)) return false;
        if (!TryValidateHandPickSnapshot(state, out error)) return false;
        if (!TryValidateControlEffectSnapshot(state, out error)) return false;
        if (!TryValidateExploreSnapshot(state, out error)) return false;
        if (!TryValidateBrackishBlunderSnapshot(state, out error)) return false;
        if (!TryValidateSuspendedCounterPaymentSnapshot(state, out error)) return false;
        if (!TryValidateEntryTokenSources(state, out error)) return false;
        if (!TryValidateEntryLibrarySearchSnapshot(state, out error)) return false;
        if (!TryValidateUnitySnapshot(state, out error)) return false;
        if (!TryValidateTrenchpostSnapshot(state, out error)) return false;
        error = null;
        var hasMarker = state.ModuleCounters.TryGetValue(EntryReturnDecisionCounter, out var boundQuestion);
        var hasTargetBinding = state.ModuleCounters.TryGetValue(OptionalEntryTargetCounter, out var boundTarget);
        if (boundQuestion < 0 || boundTarget < 0) return InvalidEntryReturnSnapshot(out error);
        if (!TryReadEntryTriggerCounters(state.ModuleCounters, out _, out var savedWaiting, out _))
            return InvalidEntryReturnSnapshot(out error);
        if (!ValidateLandControllerDamageSnapshot(state, savedWaiting, out error)) return false;
        if (!TryValidateBasiliskCombat(state, savedWaiting, out error)) return false;
        if (!TryValidateAnimateDeadSnapshot(state, savedWaiting, out error)) return false;
        if (!TryValidateAnimateDeadWarpSnapshot(state, out error)) return false;
        if (!TryValidateIdealSearchSnapshot(state, out error)) return false;
        if (!TryValidateBlackViseUpkeep(state, savedWaiting, out error)) return false;
        if (!TryValidateBerserkSnapshot(state, savedWaiting, out error)) return false;
        // CR 510.4, 511: the combat damage and end of combat steps' windows and their delayed abilities (MagicRules.CombatStepPriority.cs).
        if (!TryValidateCombatStepPrioritySnapshot(state, out error)) return false;
        if (!TryValidateEndOfCombatDelayedSnapshot(state, savedWaiting, out error)) return false;
        // Second review, N3: a spell payment's origin and the held command zone questions, both ways.
        if (!TryValidateSpellPaymentOriginSnapshot(state, out error)) return false;
        if (!TryValidateHeldQuestionSnapshot(state, out error)) return false;
        if (!TryValidateJourneySnapshot(state, savedWaiting, out error)) return false;
        if (!TryValidateTawnosSnapshot(state, savedWaiting, out error)) return false;
        if (!TryValidateFixedTargetFreeEntries(state, savedWaiting, out error)) return false;
        if (!TryValidateCharmTriggers(state, savedWaiting))
        {
            error = "The Magic snapshot contains an invalid Alpha lucky charm trigger or payment.";
            return false;
        }
        if (!TryValidateOptionalTriggerDrawSnapshot(state, savedWaiting))
        {
            error = "The Magic snapshot contains an invalid optional draw trigger or choice.";
            return false;
        }
        if (!TryValidateEachOpponentDiscardSnapshot(state, savedWaiting, out error)) return false;
        if (savedWaiting.Any(pending => EntrySurveilOneCreatureRecipe.Source(pending.Ability) is { } surveil
            && (pending.Source.Value <= 0 || pending.TargetDecisionId is not null || pending.Targets.Count != 0 || pending.EventSubjects.Count != 0
                || !state.Players.Any(player => player.Id == pending.Controller.Value && !player.HasLost)
                || !state.TurnOrder.Contains(pending.Controller.Value)
                || !(HasSavedEntrySource(state, pending.Source.Value, surveil)
                    || state.Players.Any(player => player.HasLost) && state.Cards.All(card => card.Id != pending.Source.Value))
                || _pool.Find(surveil) is not { } definition || !EntrySurveilOneCreatureRecipe.Accept(_pool, definition))))
            return InvalidEntrySurveil(out error);
        if (savedWaiting.Any(pending => EntryPlayerMillRecipe.Source(pending.Ability) is { } playerMill
            && !ValidSavedEntryMillSource(state, playerMill, pending.Ability, pending.Source.Value, pending.Controller, playerTargeted: true)))
            return InvalidEntryReturnSnapshot(out error);
        if (savedWaiting.Any(pending => EntrySelfMillRecipe.Source(pending.Ability) is { } mill
            && (pending.TargetDecisionId is not null || pending.Targets.Count != 0 || pending.EventSubjects.Count != 0
                || !ValidSavedEntrySelfMillSource(state, mill, pending.Ability, pending.Source.Value, pending.Controller))))
            return InvalidEntryReturnSnapshot(out error);
        if (savedWaiting.Any(pending => IdyllicGrangeRecipe.IsTrigger(pending.Ability)
            && (!HasGrangeSource(state, pending.Source.Value) || !IsSupportedAutomaticTrigger(pending, IdyllicGrangeRecipe.Printing))))
            return InvalidEntryReturnSnapshot(out error);
        if (savedWaiting.Any(pending => UntappedGraveyardTopLandRecipe.SourceDefinitionId(pending.Ability) is { } printing
            && (!HasSavedEntrySource(state, pending.Source.Value, printing) || !IsSupportedAutomaticTrigger(pending, printing))))
            return InvalidEntryReturnSnapshot(out error);
        var suspended = savedWaiting.Where(pending => pending.TargetDecisionId.HasValue).Select(pending => pending.TargetDecisionId!.Value).ToList();
        try
        {
            if (state.Stack.LastOrDefault() is { } top
                && ParseCardAbility(top.AbilityJson) is TriggeredAbility { Effects: [OptionalTargetedEntryEffect] }
                && ResolutionSerializer.DeserializeResolution(top.ResolutionJson, JsonSerializerOptions.Default)?.SuspendedDecisionId is { } decision)
                suspended.Add(decision);
        }
        catch (JsonException) { return InvalidEntryReturnSnapshot(out error); }
        if (suspended.Count > 1 || suspended.Any(decision => decision <= 0)
            || suspended.Count == 1 && (!hasMarker || boundQuestion != suspended[0]))
            return InvalidEntryReturnSnapshot(out error);
        var questions = state.PendingDecisions.Where(question => boundQuestion > 0 && question.Id == boundQuestion
            || TargetedEntryPrograms.Protocols.Any(protocol => question.AbilityId?.StartsWith(protocol.TargetPrefix, StringComparison.Ordinal) == true
                || protocol.IsOptionalKey(question.AbilityId)
                || question.Prompt == protocol.TargetPrompt || protocol.OptionalPrompt is { } optional && question.Prompt == optional)).ToArray();
        if (questions.Length == 0 && boundQuestion == 0) return boundTarget == 0 || InvalidEntryReturnSnapshot(out error);
        if (questions.Length != 1 || state.PendingDecisions.Count != 1)
            return InvalidEntryReturnSnapshot(out error);
        var question = questions[0];
        // Older development saves predate both phase fields. Their complete registered question
        // still has to pass every source, target-domain and resolving-object check below.
        if (!hasMarker && suspended.Count == 0) boundQuestion = question.Id;
        if (question.Id <= 0 || question.Id != boundQuestion || question.AbilityId is null || question.OptionsJson is null
            || !TargetedEntryPrograms.Protocols.Any(protocol => question.AbilityId.StartsWith(protocol.TargetPrefix, StringComparison.Ordinal)
                || protocol.IsOptionalKey(question.AbilityId))
            || !state.Players.Any(player => player.Id == question.Player.Value && !player.HasLost)
            || (question.MinSelections, question.MaxSelections) != SavedEntryTargetSelections(question.AbilityId, savedWaiting, SavedOptionCount(question.OptionsJson))
            || question.RequiresOrdering
            || question.MoveToZone is not null || question.TapOnArrival)
            return InvalidEntryReturnSnapshot(out error);
        try
        {
            var options = JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson);
            if (options is null) return InvalidEntryReturnSnapshot(out error);
            var targetProtocol = TargetedEntryPrograms.Protocols.FirstOrDefault(protocol => question.AbilityId!.StartsWith(protocol.TargetPrefix, StringComparison.Ordinal));
            if (targetProtocol is not null)
            {
                if (boundTarget != 0 || question.Kind != DecisionKind.ChooseTarget.ToString() || question.Prompt != targetProtocol.TargetPrompt
                    || !TryReadEntryTriggerCounters(state.ModuleCounters, out _, out var waiting, out _))
                    return InvalidEntryReturnSnapshot(out error);
                foreach (var pending in waiting)
                {
                    var source = state.Cards.FirstOrDefault(card => card.Id == pending.Source.Value);
                    if (!IsSupportedAutomaticTrigger(pending, source?.DefinitionId, snapshot: state)
                        || !state.Players.Any(player => player.Id == pending.Controller.Value && !player.HasLost)
                        || !state.TurnOrder.Contains(pending.Controller.Value))
                        return InvalidEntryReturnSnapshot(out error);
                }
                var controller = state.TurnOrder.Select(id => new PlayerId(id)).SkipWhile(player => player != state.ActivePlayer)
                    .Concat(state.TurnOrder.Select(id => new PlayerId(id)).TakeWhile(player => player != state.ActivePlayer))
                    .FirstOrDefault(player => waiting.Any(pending => pending.Controller == player), PlayerId.None);
                var batch = waiting.Where(pending => pending.Controller == question.Player).ToArray();
                if (controller != question.Player || batch.Length == 0
                    || batch.Length > 1 && !batch.All(pending => pending.PlacementOrder.HasValue))
                    return InvalidEntryReturnSnapshot(out error);
                var first = batch.OrderBy(pending => pending.PlacementOrder ?? 0).First();
                if (TargetedEntryPrograms.For(first.Ability) != targetProtocol
                    || first.TargetDecisionId is { } decision && decision != question.Id
                    || question.AbilityId != targetProtocol.TargetPrefix + first.Id)
                    return InvalidEntryReturnSnapshot(out error);
                DecisionOption[] expected;
                if (targetProtocol == TargetedEntryPrograms.Return)
                    expected = state.Cards.Where(card => card.Zone == ZoneId.Of(ZoneKind.Graveyard, question.Player))
                        .Select(card => (Card: card, Definition: _pool.Find(card.DefinitionId)))
                        .Where(pair => pair.Definition is { } definition && EntryGraveyardReturnRecipe.MatchesTargetDefinition(first.Ability, definition))
                        .Select(pair => new DecisionOption("target:" + pair.Card.Id, pair.Definition!.Name, new CardInstanceId(pair.Card.Id))).ToArray();
                else
                {
                    var projected = EntryTargetProjection(state);
                    if (projected is null) return InvalidEntryReturnSnapshot(out error);
                    if (TargetedEntryPrograms.UsesSourceColors(first.Ability))
                    {
                        if (!TryReadCounterSources(state.ModuleCounters, out var sources, out error)) return false;
                        expected = EntryTargetOptions(projected, first, sources);
                    }
                    else expected = EntryTargetOptions(projected, first);
                }
                if (expected.Length == 0 || !options.SequenceEqual(expected))
                    return InvalidEntryReturnSnapshot(out error);
            }
            else
            {
                var top = state.Stack.LastOrDefault();
                if (question.Kind != DecisionKind.ChooseOne.ToString()
                    || top is not { Kind: StackItemKind.TriggeredAbility, Countered: false } || top.Controller != question.Player
                    || ParseCardAbility(top.AbilityJson) is not TriggeredAbility { Effects: [OptionalTargetedEntryEffect effect] } ability
                    || !TargetedEntryPrograms.IsTargeted(ability) || question.Prompt != effect.Protocol.OptionalPrompt)
                    return InvalidEntryReturnSnapshot(out error);
                var sources = state.Cards.Where(card => card.Id == top.SourceCard).ToArray();
                // Color-bound optional programs preserve their source binding if a former owner leaves.
                var colorBound = TargetedEntryPrograms.HasColorBoundOptionalCreatureChoice(ability);
                var sourceDefinition = sources.Length == 1 ? sources[0].DefinitionId
                    : sources.Length == 0 && colorBound && state.Players.Any(player => player.HasLost)
                        ? TargetedEntryPrograms.ColorBoundSource(ability) : null;
                // An independent ability may outlive battlefield presence or control, but its
                // registered program must still belong to the actual saved physical source.
                if (sourceDefinition is null || _pool.Find(sourceDefinition) is not { } definition
                    || !SupportsAutomaticTrigger(definition, ability))
                    return InvalidEntryReturnSnapshot(out error);
                var plain = ResolutionSerializer.DeserializeResolution(top.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is null || plain.Id.Value <= 0 || plain.Id.Value != top.Ability || plain.Source.Value != top.SourceCard
                    || plain.Controller != question.Player || plain.Targets is not { Count: 1 }
                    || plain.SuspendedDecisionId is { } decision && decision != question.Id
                    || plain.StackTargets is not { Count: 0 } || plain.PlayerTargets is not { Count: 0 }
                    || question.AbilityId != effect.Protocol.OptionalPrefix + plain.Id.Value)
                    return InvalidEntryReturnSnapshot(out error);
                if (effect is OptionalGraveyardLibraryTopEffect libraryTop)
                {
                    var target = plain.Targets[0];
                    var projected = EntryTargetProjection(state);
                    if (!hasTargetBinding || plain.SuspendedDecisionId != question.Id || projected is null
                        || projected.Cards.TryGet(target) is not { } card || card.Owner != question.Player
                        || !ValidateTargets(projected, ability.Targets, plain.Targets, [], plain.Controller).Accepted
                        || !state.ModuleCounters.TryGetValue(AuraTargetLockKey(plain.Id, 0), out var incarnation)
                        || incarnation != state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(target))
                        || !options.SequenceEqual(libraryTop.Options(Commander is not null
                            && state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(target)) == 1)))
                        return InvalidEntryReturnSnapshot(out error);
                }
                else if (!options.SequenceEqual(effect.Protocol.OptionalOptions())) return InvalidEntryReturnSnapshot(out error);
                if (colorBound)
                {
                    var target = plain.Targets[0];
                    var projected = EntryTargetProjection(state);
                    if (!hasTargetBinding || plain.SuspendedDecisionId != question.Id || projected is null
                        || !ValidateTargets(projected, ability.Targets, plain.Targets, [], plain.Controller).Accepted
                        || !state.ModuleCounters.TryGetValue(AuraTargetLockKey(plain.Id, 0), out var incarnation)
                        || incarnation != state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(target))
                        || !TryReadCounterSources(state.ModuleCounters, out var colors, out _)
                        || !colors.TryGetValue(CounterSourceStackKey(plain.Id), out var sourceBinding)
                        || HasColorProtectedSpellTarget(projected, plain.Source, plain.Targets,
                            sourceBinding.LastKnown is { } mask ? DecodeSourceColorMask(mask) : null))
                        return InvalidEntryReturnSnapshot(out error);
                }
                if (hasTargetBinding)
                {
                    if (boundTarget <= 0 || plain.Targets[0].Value != boundTarget) return InvalidEntryReturnSnapshot(out error);
                }
                else
                {
                    // Older development saves did not capture the independent identity. Preserve
                    // valid continuations, but never use that absence to admit an illegal target.
                    var projected = EntryTargetProjection(state);
                    if (projected is null || !ValidateTargets(projected, ability.Targets, plain.Targets, plain.StackTargets,
                            plain.Controller, plain.PlayerTargets).Accepted
                        || HasColorProtectedSpellTarget(projected, plain.Source, plain.Targets))
                        return InvalidEntryReturnSnapshot(out error);
                }
            }
        }
        catch (JsonException)
        {
            return InvalidEntryReturnSnapshot(out error);
        }
        return true;
    }

    private static bool InvalidEntryReturnSnapshot(out string? error)
    {
        // Saved private card names and serialized options must never appear in diagnostics.
        error = "The Magic snapshot contains an invalid entry-return decision binding.";
        return false;
    }
}
