// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CleanupDiscardAbility = "discard:cleanup";
    private enum CleanupStage { Discard = 1, Checking = 2, Priority = 3 }
    private sealed class CleanupState
    {
        public CleanupStage Stage { get; set; }
        public bool Exceptional { get; set; }
    }
    private CleanupState? _cleanup;

    private void BeginCleanup(MatchState state, IEffectRuntime runtime)
    {
        var repeated = state.Phase == nameof(MagicPhase.Cleanup);
        EmptyManaPools(state, runtime);
        SetPhase(state, nameof(MagicPhase.Cleanup), runtime);
        _cleanup = new CleanupState { Stage = CleanupStage.Discard };
        // A repeated cleanup is a new step even though its public phase token is unchanged.
        if (repeated) CollectStepTriggers(state, runtime, nameof(MagicPhase.Cleanup));
        // CR 514.1 / 805.4a: every active player - with shared team turns, each player of the active
        // team - discards down to their maximum hand size. Each answers their own question.
        foreach (var discarding in state.ActivePlayers)
        {
            var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, discarding));
            var maximum = MaximumHandSizeOf(state, discarding);
            var excess = maximum is { } limit ? Math.Max(0, hand.Count - limit) : 0;
            if (!state.Player(discarding).HasLost && excess > 0)
            {
                runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), discarding, DecisionKind.ChooseCard,
                    "Cleanup: discard exactly " + excess.ToString(CultureInfo.InvariantCulture) + " cards.",
                    hand.Order.Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                        state.Cards.GetDefinition(id).Name, id)).ToArray(), excess, excess, CleanupDiscardAbility)
                    { MoveToZone = ZoneId.Of(ZoneKind.Graveyard, discarding) });
            }
        }
        ResumeCleanupBeforeStateChecks(state, runtime);
    }

    private static int? MaximumHandSizeOf(MatchState state, PlayerId player) =>
        // Stairs to Infinity: "Players have no maximum hand size." (PlanechaseRules.NoMaximumHandSize).
        PlanechaseRules.NoMaximumHandSize(state) || HasNoMaximumHandSizeFromScheme(state, player) || state.CardsControlledBy(player).Any(card => card.Zone.Kind == ZoneKind.Battlefield && HasPrintedAbilities(card)
            && (MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(card.Id)).Any(effect => effect is NoMaximumHandSizeEffect)
                || NoMaximumHandSizeEffect.IsLine(state.Cards.GetDefinition(card.Id).OracleText)))
            // CR 902.5b: seven, as modified by the player's vanguard card (MagicRules.Vanguard.cs).
            ? null : MaximumHandSizeWithoutEffects(state, player);

    private void ResumeCleanupBeforeStateChecks(MatchState state, IEffectRuntime runtime)
    {
        if (_cleanup is not { Stage: CleanupStage.Discard } cleanup || state.Phase != nameof(MagicPhase.Cleanup)) return;
        // The outgoing player, turn and exact question already live in authoritative snapshot state.
        // Do not duplicate those identities in opaque counters or invent an answer after departure.
        foreach (var request in state.PendingDecisions.Where(request => request.AbilityId == CleanupDiscardAbility
                     && state.Player(request.Player).HasLost).ToArray())
            state.RemovePendingDecision(request.Id);
        if (state.PendingDecisions.Count != 0) return;
        cleanup.Stage = CleanupStage.Checking;
        // CR 514.2: finish both removals before any SBA can observe the resulting characteristics.
        ExpireTurnBoundEffects(state, runtime);
    }

    /// <summary>
    /// A waiting trigger this module cannot put on the stack is never put there in any step. It used to hold cleanup open: no
    /// player gets priority before the triggers are placed (CR 514.3a), so nobody could act and the match stood still. It is
    /// dropped with a log line instead, and the other triggers are placed and give priority as CR 514.3a says.
    /// </summary>
    private void ForgetUnplaceableCleanupTriggers(MatchState state, IEffectRuntime runtime)
    {
        // A trigger whose question is open is being put on the stack.
        if (state.PendingDecisions.Count != 0) return;
        foreach (var pending in _waitingTriggers.Where(pending => pending.TargetDecisionId is null && !IsSupportedAutomaticTrigger(state, pending)).ToArray())
        {
            _waitingTriggers.Remove(pending);
            runtime.Log($"{pending.Controller}'s trigger \"{pending.Ability.Text}\" cannot be put on the stack and is skipped.");
        }
    }

    private bool FinishCleanupAfterPlacement(MatchState state, IEffectRuntime runtime)
    {
        if (_cleanup is not { Stage: CleanupStage.Checking } cleanup || state.Phase != nameof(MagicPhase.Cleanup)
            || state.PendingDecisions.Count != 0) return false;
        // An unsupported waiting trigger is not permission to skip its required placement.
        if (_waitingTriggers.Count != 0) return false;
        if (cleanup.Exceptional || state.Stack.Count != 0)
        {
            cleanup.Exceptional = true;
            cleanup.Stage = CleanupStage.Priority;
            var player = state.Player(state.ActivePlayer).HasLost ? NextPlayerAfter(state, state.ActivePlayer) : state.ActivePlayer;
            state.PriorityChainStart = player;
            state.PriorityPassedTwice = false;
            GivePriority(state, player, runtime);
            runtime.Emit(new PhasePriorityStartsEvent(player));
        }
        else
        {
            _cleanup = null;
            EmptyManaPools(state, runtime, endOfTurn: true);
            BeginNextTurn(state, runtime);
        }
        return true;
    }

    private const string CleanupCounterPrefix = "magic.cleanup.";
    private static readonly string[] CleanupCounterFields = ["stage", "exceptional"];

    private void CaptureCleanupCounters(IDictionary<string, long> counters)
    {
        counters[CleanupCounterPrefix + "stage"] = _cleanup is null ? 0 : (long)_cleanup.Stage;
        if (_cleanup is not { } cleanup) return;
        counters[CleanupCounterPrefix + "exceptional"] = cleanup.Exceptional ? 1 : 0;
    }

    private static bool TryReadCleanupCounters(IReadOnlyDictionary<string, long> counters, out CleanupState? cleanup, out string? error)
    {
        cleanup = null;
        error = null;
        var fields = counters.Where(pair => pair.Key.StartsWith(CleanupCounterPrefix, StringComparison.Ordinal)).ToArray();
        // Snapshots predating this feature have no continuation; never retain a future one.
        if (fields.Length == 0) return true;
        counters.TryGetValue(CleanupCounterPrefix + "stage", out var stage);
        if (stage == 0 && fields.Length == 1 && fields[0].Key == CleanupCounterPrefix + "stage") return true;
        if (fields.Length != CleanupCounterFields.Length
            || CleanupCounterFields.Any(field => !counters.ContainsKey(CleanupCounterPrefix + field))
            || stage is < 1 or > 3)
        {
            error = "The snapshot contains an invalid cleanup continuation shape.";
            return false;
        }
        var exceptional = counters[CleanupCounterPrefix + "exceptional"];
        if (exceptional is < 0 or > 1 || (stage == (long)CleanupStage.Discard && exceptional != 0)
            || (stage == (long)CleanupStage.Priority && exceptional != 1))
        {
            error = "The snapshot contains invalid cleanup continuation values.";
            return false;
        }
        cleanup = new CleanupState { Stage = (CleanupStage)stage, Exceptional = exceptional == 1 };
        return true;
    }

    private void RestoreCleanupCounters(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadCleanupCounters(counters, out var cleanup, out var error))
            throw new ArgumentException(error, nameof(counters));
        _cleanup = cleanup;
    }
}
