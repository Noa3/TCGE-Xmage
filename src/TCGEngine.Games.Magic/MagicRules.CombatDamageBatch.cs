// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static LegalAction? OfferCombatDamageBatch(MatchState state, MagicCombatContext combat, PlayerId player)
    {
        if (!combat.UsesStrikeDamage || !combat.DamageStepEntered || combat.Attackers.Count < 2
            || LivingDefenders(state, combat).Count == 0) return null;
        var assigned = combat.StrikeAssignments.Select(assignment => assignment.Attacker).ToHashSet();
        var candidates = new List<(CardInstance Source, int Power, bool Trample)>();
        foreach (var id in combat.Attackers)
        {
            if (assigned.Contains(id) || state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } source
                || !combat.OnAttackingSide(source.Controller) || source.BlockedBy.Count == 0) continue;
            var power = CombatDamagePower(state, combat, source);
            if (power == 0) continue;
            var chooser = DefenderChoosesAttackerDamage(state, combat, source) ? combat.DefenderOf(source.Id) : combat.AttackingPlayer;
            if (chooser == player) candidates.Add((source, power, SourceHasDamageKeyword(state, id, MagicKeywords.Trample)));
        }
        if (candidates.Count < 2 || !candidates.Any(candidate => candidate.Trample)) return null;
        var shared = candidates.SelectMany(candidate => candidate.Source.BlockedBy).GroupBy(id => id)
            .Where(group => group.Skip(1).Any()).Select(group => group.Key).ToHashSet();
        var tramplers = candidates.Where(candidate => candidate.Trample && candidate.Source.BlockedBy.Any(shared.Contains)).ToArray();
        if (tramplers.Length == 0) return null;
        var relevant = tramplers.SelectMany(candidate => candidate.Source.BlockedBy).ToHashSet();
        var allocations = candidates.Where(candidate => candidate.Source.BlockedBy.Any(relevant.Contains))
            .Select(candidate =>
            {
                var blockers = candidate.Source.BlockedBy.ToArray();
                var amounts = new int[blockers.Length];
                amounts[0] = candidate.Power;
                return new CombatDamageAllocation(candidate.Source.Id, blockers, amounts, 0, PlayerId.None);
            }).ToArray();
        // Offer one legal starting point instead of enumerating the cross product of splits.
        // Trample destinations are projected even when the corresponding single allocation cannot spill.
        var batch = new AssignCombatDamageBatchAction { Player = player, AssignmentTime = state.LogicalTime, Allocations = allocations };
        if (!ValidateCombatDamageBatch(state, batch).Accepted) return null;
        return new LegalAction(batch, "Assign combat damage together")
        { BatchSpill = tramplers.Select(candidate => combat.DefenderOf(candidate.Source.Id)).Distinct().Count() == 1
            ? new(combat.DefenderOf(tramplers[0].Source.Id), tramplers.Select(candidate => candidate.Source.Id).ToArray()) : null };
    }

    private static ActionResult ValidateCombatDamageBatch(MatchState state, AssignCombatDamageBatchAction action)
    {
        if (state.PhaseContext is not MagicCombatContext { Current: CombatStep.AssignDamage, UsesStrikeDamage: true,
                DamageStepEntered: true } combat || state.Stack.Count != 0 || state.PendingDecisions.Count != 0)
            return ActionResult.Rejected("Combat damage batches require an open combat damage assignment step.");
        if (action.AssignmentTime != state.LogicalTime)
            return ActionResult.Rejected("This combat damage batch belongs to an earlier game state.");
        if (action.Allocations is not { Count: >= 2 } allocations || allocations.Count > combat.Attackers.Count)
            return ActionResult.Rejected("A combat damage batch needs at least two different attackers in this combat.");
        var turn = NextDamageAssignmentTurn(state, combat);
        if (turn.Player != action.Player || turn.Blocker is not null)
            return ActionResult.Rejected("This player does not have the next attacking damage assignment.");

        var available = combat.Attackers.ToHashSet();
        available.ExceptWith(combat.StrikeAssignments.Select(assignment => assignment.Attacker));
        foreach (var allocation in allocations)
        {
            if (allocation is null || !available.Remove(allocation.Attacker)
                || state.Cards.TryGet(allocation.Attacker) is not { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } source
                || !combat.OnAttackingSide(source.Controller))
                return ActionResult.Rejected("Each batch source must be a different unassigned attacker.");
            var chooser = DefenderChoosesAttackerDamage(state, combat, source) ? combat.DefenderOf(source.Id) : combat.AttackingPlayer;
            if (action.Player != chooser)
                return ActionResult.Rejected("All allocations in a combat damage batch must belong to the same chooser.");
            if (allocation.Blockers is null || !source.BlockedBy.SequenceEqual(allocation.Blockers)
                || allocation.DamageToPlayer > 0 && allocation.Defender != combat.DefenderOf(allocation.Attacker))
                return ActionResult.Rejected("Combat damage must use the current ordered blockers and declared defender.");
            var amounts = ValidateAttackerDamageAmounts(state, combat, source, allocation.DamageToBlockers,
                allocation.DamageToPlayer, allocation.Defender);
            if (!amounts.Accepted) return amounts;
        }

        // CR 510.1e and 702.19b: verify the combined assignment before committing any of it.
        var prospective = allocations.Select(allocation => CopyBatchAllocation(combat, action.Player, allocation)).ToArray();
        return BatchHasLethalAssignments(state, combat.StrikeAssignments.Concat(prospective), prospective)
            ? ActionResult.AcceptedResult : ActionResult.Rejected("Assign lethal damage to every blocker before assigning excess to a player.");
    }

    private void RecordCombatDamageBatch(MatchState state, AssignCombatDamageBatchAction action, IEffectRuntime runtime)
    {
        var combat = (MagicCombatContext)state.PhaseContext!;
        var allocations = action.Allocations.ToDictionary(allocation => allocation.Attacker);
        // A batch is a simultaneous choice. Use the declared attacker order for the event ledger,
        // regardless of the order in which the player edited or serialized the allocations.
        foreach (var attacker in combat.Attackers)
            if (allocations.TryGetValue(attacker, out var allocation))
                combat.StrikeAssignments.Add(CopyBatchAllocation(combat, action.Player, allocation));
        TryFinishStrikeDamagePass(state, combat, runtime);
    }

    private static StrikeCombatAssignment CopyBatchAllocation(MagicCombatContext combat, PlayerId chooser, CombatDamageAllocation allocation) => new()
    {
        Attacker = allocation.Attacker,
        Blockers = allocation.Blockers.ToList(),
        DamageToBlockers = allocation.DamageToBlockers.ToList(),
        DamageToPlayer = allocation.DamageToPlayer,
        DefensiveBandingChooser = chooser != combat.AttackingPlayer ? chooser : null,
        IsBatchAllocation = true,
    };

    private static bool BatchHasLethalAssignments(MatchState state, IEnumerable<StrikeCombatAssignment> assignments,
        IReadOnlyList<StrikeCombatAssignment> batch)
    {
        if (!batch.Any(allocation => allocation.DamageToPlayer > 0 && allocation.Blockers.Count > 0)) return true;
        var incoming = new Dictionary<CardInstanceId, (long Amount, bool Deathtouch)>();
        foreach (var assignment in assignments)
        {
            if (state.Cards.TryGet(assignment.Attacker) is not { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } source)
                continue;
            var deathtouch = SourceHasDamageKeyword(state, assignment.Attacker, MagicKeywords.Deathtouch);
            for (var index = 0; index < Math.Min(assignment.Blockers.Count, assignment.DamageToBlockers.Count); index++)
            {
                var amount = assignment.DamageToBlockers[index];
                var id = assignment.Blockers[index];
                if (amount <= 0 || !source.BlockedBy.Contains(id)) continue;
                var assigned = incoming.GetValueOrDefault(id);
                incoming[id] = (assigned.Amount + amount, assigned.Deathtouch || deathtouch);
            }
        }
        foreach (var allocation in batch)
        {
            if (allocation.DamageToPlayer == 0) continue;
            // CR 510.1c: all of it to the player, as though unblocked (UnblockedDamageAssignment) - no lethal damage is owed.
            if (allocation.DamageToBlockers.All(amount => amount == 0) && state.Cards.TryGet(allocation.Attacker) is { } unblocked
                && UnblockedDamageAssignment.Has(state, unblocked)) continue;
            foreach (var blocker in allocation.Blockers)
            {
                if (state.Cards.TryGet(blocker) is not { Zone.Kind: ZoneKind.Battlefield } recipient) return false;
                var assigned = incoming.GetValueOrDefault(blocker);
                if (!assigned.Deathtouch && recipient.Damage + assigned.Amount < ToughnessOf(state, recipient)) return false;
            }
        }
        return true;
    }

    private static void ReconcileBatchedDamage(MatchState state, MagicCombatContext combat)
    {
        if (!combat.StrikeAssignments.Any(assignment => assignment.IsBatchAllocation)) return;
        var batch = combat.StrikeAssignments.Where(assignment => assignment.IsBatchAllocation).ToArray();
        // A departing combatant can remove a recipient or the source relied on for lethal damage.
        // Reopen the affected allocation rather than dealing excess from an invalid plan.
        if (batch.Any(assignment => state.Cards.TryGet(assignment.Attacker) is not { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } source
                || !source.BlockedBy.SequenceEqual(assignment.Blockers)
                || DefenderChoosesAttackerDamage(state, combat, source) != assignment.DefensiveBandingChooser.HasValue
                || !ValidateAttackerDamageAmounts(state, combat, source, assignment.DamageToBlockers, assignment.DamageToPlayer,
                    assignment.DamageToPlayer > 0 ? combat.DefenderOf(source.Id) : PlayerId.None).Accepted)
            || !BatchHasLethalAssignments(state, combat.StrikeAssignments, batch))
            combat.StrikeAssignments.RemoveAll(assignment => assignment.IsBatchAllocation);
    }

    private static bool ValidateSavedBatchedDamage(MatchSnapshot.SnapshotState state, MagicCombatContext combat)
    {
        if (combat.Current != CombatStep.AssignDamage || !combat.UsesStrikeDamage || !combat.DamageStepEntered
            || combat.Attackers is not { Count: > 0 } attackers || combat.BlockingCreatures is not { } declared
            || combat.StrikeAssignments is not { Count: > 0 } assignments || !HasValidSavedStrikeAssignments(attackers, assignments))
            return false;
        var found = false;
        foreach (var assignment in assignments.Where(assignment => assignment.IsBatchAllocation))
        {
            found = true;
            var source = state.Cards.FirstOrDefault(card => card.Id == assignment.Attacker.Value);
            if (source is not { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true, BlockedBy: { } blockers }
                || !combat.OnAttackingSide(source.Controller) || !blockers.SequenceEqual(assignment.Blockers.Select(id => id.Value)))
                return false;
            foreach (var id in assignment.Blockers)
                if (!declared.Contains(id) || !state.Cards.Any(card => card.Id == id.Value && card.Zone == ZoneId.Battlefield
                    && combat.OnDefendingSide(card.Controller) && card.BlockedBy?.Contains(assignment.Attacker.Value) == true))
                    return false;
        }
        return found;
    }
}
