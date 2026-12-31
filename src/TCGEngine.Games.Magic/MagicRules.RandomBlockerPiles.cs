// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // This is a commit-time planner, not a normal declaration of blockers. The caller owns the
    // decision and passes the match RNG only after the defender has submitted the whole partition.
    // Group restrictions are reported separately: an overfull pile cannot pick a victim by iteration order.
    internal ActionResult AssignRandomBlockerPiles(MatchState state, PlayerId defender,
        IReadOnlyList<IReadOnlyList<CardInstanceId>> piles, IRandomSource random,
        out IReadOnlyList<(CardInstanceId Attacker, IReadOnlyList<CardInstanceId> Candidates, int Minimum, int? Maximum)> assigned)
    {
        assigned = [];
        var validation = ValidateRandomBlockerPartition(state, defender, piles);
        if (!validation.Accepted) return validation;
        var combat = (MagicCombatContext)state.PhaseContext!;

        // Shuffle a copy, not combat.Attackers. Empty and entirely ineligible piles are still
        // part of the permutation; a bad matchup must not give a second chance to roll.
        var attackers = combat.Attackers.ToArray();
        for (var i = attackers.Length - 1; i > 0; i--)
        {
            var j = random.NextInt(i + 1);
            (attackers[i], attackers[j]) = (attackers[j], attackers[i]);
        }

        var attacked = combat.Attackers.ToHashSet();
        var groups = new (CardInstanceId Attacker, IReadOnlyList<CardInstanceId> Candidates, int Minimum, int? Maximum)[attackers.Length];
        for (var i = 0; i < attackers.Length; i++)
        {
            var attacker = state.Cards.Get(attackers[i]);
            var candidates = piles[i].Where(blocker => IsEligibleBlockPair(state, defender, blocker, attacker.Id, attacked))
                .OrderBy(id => id.Value).ToArray();
            var minimum = Math.Max(HasBlockingKeyword(state, attacker, MagicKeywords.Menace) ? 2 : 1, MinimumBlockers(state, attacker));
            groups[i] = (attacker.Id, candidates, minimum, MaxBlockersFor(state, attacker));
        }
        assigned = groups;
        return ActionResult.AcceptedResult;
    }

    private static IEnumerable<CardInstance> BlockerPileCreatures(MatchState state, PlayerId defender) =>
        state.Battlefields.Where(card => card.Controller == defender && HasCurrentType(state, card.Id, MagicCardTypes.Creature));

    private static ActionResult ValidateRandomBlockerPartition(MatchState state, PlayerId defender,
        IReadOnlyList<IReadOnlyList<CardInstanceId>> piles)
    {
        if (state.PhaseContext is not MagicCombatContext { Current: CombatStep.DeclareBlockers } combat
            || defender != combat.DefendingPlayer || !state.TryGetPlayer(defender, out var seat) || seat.HasLost)
            return ActionResult.Rejected("Only the current defender may commit blocker piles during the declare blockers step.");
        if (piles is null || piles.Count != combat.Attackers.Count)
            return ActionResult.Rejected("Submit one pile per current attacker, including empty piles.");

        var creatures = BlockerPileCreatures(state, defender).ToDictionary(card => card.Id);
        var used = new HashSet<CardInstanceId>();
        foreach (var pile in piles)
        {
            if (pile is null || pile.Count > creatures.Count)
                return ActionResult.Rejected("Each pile must be a list of distinct creatures the defender controls.");
            var members = new HashSet<CardInstanceId>();
            foreach (var id in pile)
            {
                if (!creatures.TryGetValue(id, out var creature) || !members.Add(id))
                    return ActionResult.Rejected("Each pile must contain only distinct creatures the defender controls.");
                if (!used.Add(id) && BlockingRequirementCount(state, creature) == 0)
                    return ActionResult.Rejected("Only a creature that can block additional attackers may be in multiple piles.");
            }
        }
        return ActionResult.AcceptedResult;
    }

    // Consume the planner's output in the same combat transition, without another RNG draw.
    // An over-cap group with more than one possible result needs a separate continuation;
    // do not publish any of the otherwise forced blocks before that group is settled.
    internal bool TryApplyAssignedBlockerPiles(MatchState state, PlayerId defender,
        IReadOnlyList<(CardInstanceId Attacker, IReadOnlyList<CardInstanceId> Candidates, int Minimum, int? Maximum)> assigned,
        IEffectRuntime runtime, out IReadOnlyList<CardInstanceId> contestedAttackers)
    {
        if (state.PendingDecisions.Count != 0)
        {
            contestedAttackers = [];
            return false;
        }
        if (!TryPlanAssignedBlockerPiles(state, defender, assigned, out var blocks, out contestedAttackers))
            return false;
        ApplyCombatBlocks(state, defender, blocks, runtime);
        return true;
    }

    private bool TryPlanAssignedBlockerPiles(MatchState state, PlayerId defender,
        IReadOnlyList<(CardInstanceId Attacker, IReadOnlyList<CardInstanceId> Candidates, int Minimum, int? Maximum)> assigned,
        out IReadOnlyList<BlockAssignment> blocks, out IReadOnlyList<CardInstanceId> contestedAttackers)
    {
        blocks = [];
        contestedAttackers = [];
        if (state.PhaseContext is not MagicCombatContext { Current: CombatStep.DeclareBlockers } combat
            || defender != combat.DefendingPlayer || !state.TryGetPlayer(defender, out var seat) || seat.HasLost
            || assigned.Count != combat.Attackers.Count || state.Stack.Count != 0)
            return false;

        var remaining = combat.Attackers.ToHashSet();
        var contested = new List<CardInstanceId>();
        var planned = new List<BlockAssignment>();
        foreach (var (attacker, candidates, minimum, maximum) in assigned)
        {
            if (!remaining.Remove(attacker) || state.Cards.TryGet(attacker) is not { } card
                || minimum != (HasBlockingKeyword(state, card, MagicKeywords.Menace) ? 2 : 1)
                || maximum != MaxBlockersFor(state, card)) return false;

            // There is no legal nonempty group below the minimum or when the cap is smaller than it.
            if (candidates.Count < minimum || maximum < minimum) continue;
            if (candidates.Count > maximum)
            {
                contested.Add(attacker);
                continue;
            }

            foreach (var blocker in candidates) planned.Add(new BlockAssignment(blocker, attacker));
        }

        if (contested.Count != 0)
        {
            contestedAttackers = contested.ToArray();
            return false;
        }

        // Reuse ordinary restrictions and application, not the ordinary requirement maximizer:
        // the replacement allows the defender to leave any creature out of every pile.
        if (!ValidateBlockAssignments(state, new DeclareBlockersAction { Player = defender, Assignments = planned }).Accepted)
            return false;
        blocks = planned;
        return true;
    }
}
