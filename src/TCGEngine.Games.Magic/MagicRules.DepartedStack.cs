// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private void RemoveDepartedQueuedStackObjects(MatchState state, IEffectRuntime runtime)
    {
        if (!state.Players.Any(player => player.HasLost))
            return;
        ReconcileBlackViseEntry(state);
        ReconcileBlackViseWarpEntry(state, runtime);
        ReconcileViseArtifactEntryChoice(state, runtime);
        ReconcileTawnosChoice(state);
        var departed = state.Players.Where(player => player.HasLost).Select(player => player.Id).ToHashSet();
        // Parked effect/modal resolution needs CR 800.4f/g continuation, not queued-object deletion.
        var resolving = _openPayments.Values.Select(payment => payment.ResolutionId).ToHashSet();
        if (ReconcileJourneyEntry(state) is { } journey) resolving.Add(journey);
        var boundedPayments = state.PendingDecisions.Where(request => IsBoundCounterPayment(request.AbilityId))
            .Select(request => TryGetOpenPayment(state, request.Id, NullRuntime.Instance, out var payment) ? payment.ResolutionId : 0)
            .Where(id => id > 0).ToHashSet();
        resolving.UnionWith(boundedPayments);
        if (state.Stack.LastOrDefault() is { Kind: StackItemKind.TriggeredAbility } entryLand
            && entryLand.Resolution.Ability.Effects is [EntryLandPaymentEffect] && entryLand.Resolution.SuspendedDecision is not null)
            resolving.Add(entryLand.Resolution.Id.Value);
        var top = state.Stack.LastOrDefault();
        if (top is not null && (BlackViseWarpEntry.TryGetPending(state, top, out _, out _)
            || AuraWarpEntry.TryGetPending(state, top, out _, out _)))
        {
            // CR 608.2m: the Warp already shuffled and revealed. Its surviving library owner
            // finishes the instruction even if the physical Warp leaves with its caster.
            resolving.Add(top.Resolution.Id.Value);
            if (state.Cards.TryGet(top.SourceCard) is { } warp && departed.Contains(warp.Owner))
                RemoveDepartedCardFromGame(state, warp);
        }
        if (top is not null && IsSuspendedSpellbombDraw(top)) resolving.Add(top.Resolution.Id.Value);
        if (top?.Resolution.SuspendedDecision is { } untapId && state.FindPendingDecision(untapId) is { } untap
            && CounterUntapEntryFor(state, untap) == top) resolving.Add(top.Resolution.Id.Value);
        if (top is not null && ExploreChoice.IsProgram(top.Resolution.Ability)
            && top.Resolution.SuspendedDecision is { } explore && state.FindPendingDecision(explore) is { } choice
            && ExploreChoice.IsContinuation(top, choice))
        {
            if (departed.Contains(choice.Player))
            {
                // Their revealed card leaves with their library; no choice or move remains possible.
                state.RemovePendingDecision(explore);
                state.RemoveFromStack(top.Id);
                _counterSources.Remove(CounterSourceStackKey(top.Resolution.Id));
            }
            else resolving.Add(top.Resolution.Id.Value);
        }
        foreach (var entry in state.Stack.ToArray())
        {
            if (boundedPayments.Contains(entry.Resolution.Id.Value)
                && state.Cards.TryGet(entry.SourceCard) is { } resolvingCard && departed.Contains(resolvingCard.Owner))
                RemoveDepartedCardFromGame(state, resolvingCard);
            if (entry.Kind != StackItemKind.Spell || resolving.Contains(entry.Resolution.Id.Value))
                continue;
            if ((IsCopiedChannel(entry) || IsSpellCopy(entry)) && departed.Contains(entry.Controller))
            {
                state.RemoveFromStack(entry.Id);
                continue;
            }
            var card = state.Cards.TryGet(entry.SourceCard);
            if (card is null || card.Zone.Kind != ZoneKind.Stack || !departed.Contains(card.Owner))
                continue;
            if (_balances.TryGetValue(entry.Ability.Value, out var balance) && balance.Phase != BalancePhase.Queued
                || state.PendingDecisions.Any(request => IsTargetPlayerDiscardContinuation(entry, request)
                || TargetPlayerMillRequest.IsContinuation(entry, request)
                || IsCommanderBattlefieldReplacementContinuation(entry, request)
                || IsCounterDestinationContinuation(entry, request)
                || IsCommanderDrawReplacementContinuation(entry, request)
                || IsCommanderDrawDiscardContinuation(entry, request) && !state.Player(request.Player).HasLost
                || HandLibraryTopRequest.IsCapturedContinuation(entry, request)))
            {
                // CR 608.2m: remove the departed owner's physical spell, retaining only the
                // already-running bounded continuation until its actual recipient finishes.
                RecordDepartedOwnGraveyardLibraryTopSource(state, entry, card);
                RemoveDepartedCardFromGame(state, card);
                continue;
            }
            RetireDepartedDiscardChoice(state, entry);
            RetireDepartedScryChoice(state, entry);
            RetireDepartedHandPickChoice(state, entry);
            RetireDepartedHandLibraryTopChoice(state, entry);
            RetireDepartedArtifactEntryChoice(state, entry);
            if (EntryLibrarySearchRequest.Instruction(entry.Resolution.Ability) is ThreeCardLibraryExileEffect
                && entry.Resolution.SuspendedDecision is { } exileSearch && state.FindPendingDecision(exileSearch) is { } searchRequest
                && searchRequest.Player == entry.Controller && EntryLibrarySearchRequest.IsSelecting(searchRequest))
                state.RemovePendingDecision(exileSearch);
            state.RemoveFromStack(entry.Id);
            _castingSacrificeValues.Remove(entry.Resolution.Id.Value);
            RemoveDepartedCardFromGame(state, card);
        }

        // Activated and triggered abilities are controlled stack objects, not their source cards.
        foreach (var entry in state.Stack.Where(entry => entry.Kind is StackItemKind.ActivatedAbility or StackItemKind.TriggeredAbility
            && departed.Contains(entry.Controller) && !resolving.Contains(entry.Resolution.Id.Value)).ToArray())
        {
            // A started mill may still need the graveyard owner's order, or no choice if that owner also left.
            if (LocusLandRecipe.IsTrenchpostMill(entry.Resolution.Ability)
                && state.PendingDecisions.Any(request => TargetPlayerMillRequest.IsContinuation(entry, request)))
                continue;
            if (state.PendingDecisions.Any(request => RelicGraveyardChoice.IsContinuation(entry, request)))
                continue;
            // A foreign commander owner's decision is part of an already-resolving return (CR 608.2m).
            if ((PublicLandAndGraveyardActivationRecipe.IsRevel(entry.Resolution.Ability) || IsCommanderSpellbombReplacementProgram(entry))
                && state.PendingDecisions.Any(request => IsCommanderBattlefieldReplacementContinuation(entry, request)))
                continue;
            if (state.PendingDecisions.Any(request => IsTargetPlayerDiscardContinuation(entry, request)
                    && state.TryGetPlayer(request.Player, out var recipient) && !recipient.HasLost))
                continue;
            // CR 608.2m: departure does not interrupt an opponent-wide discard already in progress.
            if (EachOpponentDiscardEntryRecipe.Source(entry.Resolution.Ability) is not null
                && entry.Resolution.SuspendedDecision is { } discard && state.FindPendingDecision(discard) is { } discardQuestion
                && discardQuestion.AbilityId == EachOpponentDiscardKey(entry.Resolution.Id))
                continue;
            // CR 608.2m: an already-running targeted looting instruction still belongs to its
            // living recipient. Only the bounded real question retains this virtual stack entry.
            if ((IsTargetedActivatedDrawDiscardProgram(entry.Resolution.Ability) || IsHowlingMineDraw(entry))
                && state.PendingDecisions.Any(request => state.TryGetPlayer(request.Player, out var chooser) && !chooser.HasLost
                    && (IsCommanderDrawDiscardContinuation(entry, request) || IsCommanderDrawReplacementContinuation(entry, request))))
                continue;
            RetireDepartedDiscardChoice(state, entry);
            RetireDepartedScryChoice(state, entry);
            RetireDepartedHandLibraryTopChoice(state, entry);
            if (entry.Resolution.Ability.Effects is [UnityLibraryChoiceEffect] && entry.Resolution.SuspendedDecision is { } unity
                && state.FindPendingDecision(unity) is { } question && question.Player == entry.Controller && UnityLibraryChoice.IsQuestion(question))
                state.RemovePendingDecision(unity);
            if (entry.Resolution.SuspendedDecision is { } rummage && state.FindPendingDecision(rummage) is { } optionalDiscard
                && EntryRummageRequest.IsContinuation(entry, optionalDiscard))
                state.RemovePendingDecision(rummage);
            if (IsCommanderCountedEntryDrawProgram(entry) && entry.Resolution.SuspendedDecision is { } draw
                && state.FindPendingDecision(draw) is { } drawChoice && IsCommanderDrawReplacementContinuation(entry, drawChoice))
                state.RemovePendingDecision(draw);
            if (CommandBeaconRecipe.IsMove(entry.Resolution.Ability) && entry.Resolution.SuspendedDecision is { } beacon
                && state.FindPendingDecision(beacon) is { } beaconChoice && beaconChoice.Player == entry.Controller && IsBeaconQuestion(beaconChoice))
                state.RemovePendingDecision(beacon);
            if ((OmenEnchantmentRecipe.SearchEntrySource(entry.Resolution.Ability) is not null
                    || IndependentSearchSource(entry.Resolution.Ability) is not null
                    || BoundOptionalEntrySearchSource(entry.Resolution.Ability) is not null)
                && entry.Resolution.SuspendedDecision is { } search && state.FindPendingDecision(search) is { } searchChoice
                && searchChoice.Player == entry.Controller
                && (searchChoice.Kind == DecisionKind.ChooseOne && searchChoice.AbilityId == EntryLibrarySearchRequest.Key(entry.Resolution.Id, selecting: false)
                    || searchChoice.Kind == DecisionKind.ChooseCard && searchChoice.AbilityId == EntryLibrarySearchRequest.Key(entry.Resolution.Id, selecting: true)
                    || searchChoice.Kind == DecisionKind.OrderCards && DisciplesOfGixRecipe.Source(entry.Resolution.Ability) is not null
                        && EntryLibrarySearchRequest.SelectedForGraveyardOrder(searchChoice.AbilityId, entry.Resolution.Id) is not null))
                state.RemovePendingDecision(search);
            foreach (var request in state.PendingDecisions.Where(request => request.Player == entry.Controller
                && request.Kind == DecisionKind.ChooseCard
                && (request.AbilityId == OptionalLandFromHandEffect.KeyFor(entry.Resolution)
                    || entry.Kind == StackItemKind.TriggeredAbility
                        && request.Id == entry.Resolution.SuspendedDecision
                        && request.AbilityId == EntryLandReturnChoice.KeyFor(entry.Resolution))).ToArray())
                state.RemovePendingDecision(request.Id);
            state.RemoveFromStack(entry.Id);
        }
    }

    private static void RetireDepartedDiscardChoice(MatchState state, StackEntry entry)
    {
        if (!state.TryGetPlayer(entry.Controller, out var controller) || !controller.HasLost) return;
        // Retire the departing controller's own choice, or the bounded targeted choice whose
        // recipient has also left. Never synthesize an answer or cancel a surviving player's choice.
        var key = $"discard:{entry.Resolution.Id.Value}";
        foreach (var request in state.PendingDecisions.Where(request => (request.Player == entry.Controller
                || IsTargetedActivatedDrawDiscardProgram(entry.Resolution.Ability) && IsCommanderDrawDiscardContinuation(entry, request)
                    && state.TryGetPlayer(request.Player, out var recipient) && recipient.HasLost
                || IsTargetPlayerDiscardContinuation(entry, request)
                    && state.TryGetPlayer(request.Player, out var discardRecipient) && discardRecipient.HasLost)
            && request.AbilityId == key && request.Kind == DecisionKind.ChooseCard
            && request.MoveToZone == ZoneId.Of(ZoneKind.Graveyard, request.Player)).ToArray())
            state.RemovePendingDecision(request.Id);
    }

    private void RemoveDepartedCardFromGame(MatchState state, CardInstance card)
    {
        if (card.Zone == ZoneId.Battlefield) RetireLiegeEffects(state, card);
        if (card.Zone.Kind is ZoneKind.Battlefield or ZoneKind.Graveyard)
            DetachAnimateDeadFromDepartedHost(state, card.Id);
        RecordDepartedEntryManaSource(state, card);
        state.Zone(card.Zone).Remove(card.Id);
        state.Cards.Remove(card.Id);
        _commanderReturnMoves.Remove(card.Id);
        _commanderReturnArrivals.Remove(card.Id);
    }

    private static void RetireDepartedScryChoice(MatchState state, StackEntry entry)
    {
        if (!state.TryGetPlayer(entry.Controller, out var controller) || !controller.HasLost) return;
        foreach (var request in state.PendingDecisions.Where(request => request.Player == entry.Controller
            && (request.AbilityId == ScryOneRequest.KeyFor(entry.Resolution) || request.AbilityId == ScryTwoRequest.KeyFor(entry.Resolution)
                || request.AbilityId == EntryScryRequest.KeyFor(entry.Resolution)
                || request.AbilityId == SurveilOneRequest.KeyFor(entry.Resolution)
                || request.AbilityId == SelfMillTwoRequest.KeyFor(entry.Resolution)
                || request.AbilityId == CreatureTypeDrawRequest.KeyFor(entry.Resolution)
                || request.AbilityId == LibraryPickBottomRequest.KeyFor(entry.Resolution))
            && request.Kind == DecisionKind.ChooseOne).ToArray())
            state.RemovePendingDecision(request.Id);
    }
}
