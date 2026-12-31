// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    public void OnPlayerLost(MatchState state, PlayerId player, IEffectRuntime runtime)
    {
        DepartPlanechase(state, player, runtime);
        _extraTurns.RemoveAll(seat => seat == player);
        foreach (var id in _turnLandPlayGrants.Where(pair => pair.Value.Player == player).Select(pair => pair.Key).ToArray())
            _turnLandPlayGrants.Remove(id);
        RemoveChannelGrant(state, player, runtime);
        state.Player(player).Delayed.RemoveAll(IsJourneyDelay);
        DepartRoyalHolder(state, player, runtime);
        RemoveDepartedEntryTriggers(state);
        RemoveDepartedUnpaidCasts(state);
        RemoveDepartedOffFieldCards(state);
        RetireTerminalDiskOrder(state);
        RemoveDepartedGraveyardOrders(state);
        CompleteDepartedCounterPayments(state, runtime);
        CompleteDepartedColoredUpkeepPayment(state, runtime);
        CompleteDepartedCharmPayment(state, runtime);
        RetireTerminalCommanderActivatedDrawDiscard(state);
        ReconcileAnimateDeadWarpDeparture(state, runtime);
        ReconcileIdealSearchDeparture(state, runtime);
        ReconcileTwiddleDeparture(state, runtime);
        if (RetireDepartedOptionalTriggerDraw(state)) _terminalResolutionDeparture = state;
        if (RetireTerminalTimedDiscard(state)) _terminalResolutionDeparture = state;
        RemoveDepartedQueuedStackObjects(state, runtime);
        // CR 800.4a: a departed player's choice of new targets for its copies is retired (MagicRules.CopyTargets.cs).
        RetireDepartedCopyTargets(state);
        if (ReconcileCounterDestinationDeparture(state, runtime)) _terminalResolutionDeparture = state;
        RetireTerminalLibraryPickGraveyard(state);
        RetireTerminalHandPick(state);
        CompleteDepartedHandPicks(state, runtime);
        CompleteDepartedSpellbombPayment(state, runtime);
        CompleteDepartedOptionalPayment(state, runtime);
        CompleteDepartedTargetPlayerDiscards(state, runtime);
        ReconcileDepartedOpponentDiscards(state, runtime);
        CompleteDepartedTargetPlayerMills(state, runtime);
        CompleteDepartedRelicChoice(state, runtime);
        RemoveDepartedBattlefieldCards(state, runtime);
        ReconcileCounterUntapDeparture(state, runtime);
        ReconcileAuraWarpEntry(state, runtime);
        ReconcileBalanceDeparture(state, runtime);
        CompleteDepartedEntryLandPayment(state, runtime);
        var departedKey = NextUntapRestriction.PlayerKey(player);
        foreach (var card in state.Battlefields)
            if (card.TurnBound.Count != 0) NextUntapRestriction.Consume(card, departedKey);
        if (CompleteDepartedCommanderBattlefieldReplacements(state, runtime)) _terminalResolutionDeparture = state;
        if (ReconcileDepartedCommanderDrawReplacements(state, runtime)) _terminalResolutionDeparture = state;
        CompleteDepartedCommanderDrawDiscards(state, runtime);
        CompleteDepartedHandLibraryTopChoices(state, runtime);
        RetireDepartedCommanderTurnDraws(state);
        SweepCommanderAbilityDrawSources(state);
        EntryLibrarySearchRequest.RefreshStatSelectionAfterDeparture(state, HasDepartedBoundOptionalEntrySearchSource);
        // CR 810.8a-b: a team that wins and loses together leaves the game together.
        LoseWithTeam(state, player, runtime);
    }

    private void RemoveDepartedUnpaidCasts(MatchState state)
    {
        foreach (var (question, spell) in _unpaidSpells.ToArray())
        {
            var card = state.Cards.TryGet(spell.Card);
            if (card is null || card.Zone.Kind != ZoneKind.Stack
                || !state.TryGetPlayer(card.Owner, out var owner) || !owner.HasLost)
                continue;

            // CR 800.4a: an owned object leaves the game, not the stack via payment,
            // countering, death, exile or a reversed cast back to its origin zone.
            state.RemoveFromStack(spell.Entry);
            RemoveDepartedCardFromGame(state, card);
            state.TakePayment(question);
            state.RemovePendingDecision(question);
            _unpaidSpells.Remove(question);
            UnmarkSpellPaymentOrigin(state, spell.Card);
        }
    }
}
