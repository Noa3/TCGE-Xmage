// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // A resolved effect on this battlefield object, not a granted keyword or a permanent ability.
    internal const string BlockEachAttackerThisTurn = "magic.block-each-attacker-this-turn";

    private static int BlockingRequirementCount(MatchState state, CardInstance blocker) => blocker.TurnBound.Count(effect =>
        effect is { Kind: BlockEachAttackerThisTurn, Keyword: null } && effect.ExpiresOnTurn == state.TurnNumber);

    private sealed record RequiredBlockPlan(Dictionary<CardInstanceId, int> Requirements, IReadOnlyList<BlockAssignment> Assignments)
    {
        /// <summary>Attackers every able creature must block (LureRequirement).</summary>
        internal HashSet<CardInstanceId> Lures { get; init; } = [];

        /// <summary>Specific blocker-attacker pairs that must be blocked if able (Fighter Class).</summary>
        internal HashSet<(CardInstanceId Blocker, CardInstanceId Attacker)> MustBlocks { get; init; } = [];

        /// <summary>Attackers that must be blocked by at least one able creature if able (CR 509.1c).</summary>
        internal HashSet<CardInstanceId> MustBeBlocked { get; init; } = [];

        internal long Score(IEnumerable<BlockAssignment> assignments)
        {
            var list = assignments.ToArray();
            return list.Sum(pair => (long)Requirements.GetValueOrDefault(pair.Blocker)
                    + (Lures.Contains(pair.Attacker) && !Requirements.ContainsKey(pair.Blocker) ? 1 : 0)
                    + (MustBlocks.Contains((pair.Blocker, pair.Attacker)) ? 1 : 0))
                + MustBeBlocked.Count(attacker => list.Any(pair => pair.Attacker == attacker));
        }
    }

    private sealed record MenaceRequirement(CardInstanceId Attacker, int Weight, CardInstanceId[] Partners);

    private BlockPlanOptions DescribeRequiredBlockChoices(MatchState state, MagicCombatContext combat,
        PlayerId defender, RequiredBlockPlan required)
    {
        var attacked = combat.Attackers.ToHashSet();
        var available = state.Battlefields.Where(blocker => OnBlockingSide(state, combat, blocker.Controller, defender) && CanBlock(blocker, state))
            .Select(blocker => blocker.Id).OrderBy(id => id.Value).ToArray();
        var attackers = new List<BlockPlanAttacker>();
        // CR 802.4b: a defending player's plan ignores creatures attacking other players.
        foreach (var id in AttackersFacing(combat, defender))
        {
            var attacker = state.Cards.Get(id);
            var minimum = Math.Max(HasBlockingKeyword(state, attacker, MagicKeywords.Menace) ? 2 : 1, MinimumBlockers(state, attacker));
            var maximum = MaxBlockersFor(state, attacker);
            if (maximum < minimum) continue;
            var eligible = available.Where(blocker => IsEligibleBlockPair(state, defender, blocker, id, attacked))
                .Select(blocker => new BlockPlanBlocker(blocker, required.Requirements.GetValueOrDefault(blocker))).ToArray();
            if (eligible.Length >= minimum) attackers.Add(new(id, minimum, maximum, eligible));
        }
        return new(required.Score(required.Assignments), attackers.ToArray());
    }

    private bool IsEligibleBlockPair(MatchState state, PlayerId defender, CardInstanceId blocker,
        CardInstanceId attacker, HashSet<CardInstanceId> attacked) => ValidateBlockAssignments(state,
        new DeclareBlockersAction { Player = defender, Assignments = [new(blocker, attacker)] }, attacked).Accepted;

    private RequiredBlockPlan? PlanRequiredBlocks(MatchState state, MagicCombatContext combat, PlayerId defender)
    {
        if (defender != (combat.DefendingTeam is null && !combat.IsSplitAttack ? combat.DefendingPlayer : BlockDeclarationPlayer(state, combat))
            || state.Player(defender).HasLost || combat.Attackers.Count == 0) return null;

        // CR 509.1b/c: optimize only over legal direct pairs, before banding expands them.
        // Only the block-each-attacker permission/requirement is modeled here. Ordinary blockers
        // still have capacity one; they are needed only to complete a lone required block of menace.
        // CR 802.4b: requirements are judged without the creatures attacking other players.
        var facing = AttackersFacing(combat, defender);
        var requirements = new Dictionary<CardInstanceId, int>();
        foreach (var blocker in state.Battlefields)
            if (OnBlockingSide(state, combat, blocker.Controller, defender) && BlockingRequirementCount(state, blocker) is > 0 and var count && CanBlock(blocker, state))
                requirements.Add(blocker.Id, count);
        var lures = facing.Where(id => LureRequirement.Applies(state, state.Cards.Get(id))).ToHashSet();
        var mustBeBlocked = facing.Where(id => LureRequirement.MustBeBlocked(state, state.Cards.Get(id))).ToHashSet();

        var attacked = combat.Attackers.ToHashSet();
        var available = state.Battlefields.Where(blocker => OnBlockingSide(state, combat, blocker.Controller, defender) && CanBlock(blocker, state))
            .Select(blocker => blocker.Id).OrderBy(id => id.Value).ToArray();
        // Fighter Class: a marked creature must block its marked attacker this combat if able - the
        // pair counts only where that block is legal at all, and a legal must pair is planned first.
        var mustBlocks = new HashSet<(CardInstanceId Blocker, CardInstanceId Attacker)>();
        foreach (var blocker in available)
            foreach (var effect in state.Cards.Get(blocker).TurnBound)
            {
                if (effect.Kind != MustBlockAttackerEffect.Kind || effect.ExpiresOnTurn != state.TurnNumber
                    || effect.Keyword is not { } key
                    || !int.TryParse(key, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var attackerId)) continue;
                var attacker = new CardInstanceId(attackerId);
                if (facing.Contains(attacker) && (MaxBlockersFor(state, state.Cards.Get(attacker)) ?? int.MaxValue) > 0
                    && IsEligibleBlockPair(state, defender, blocker, attacker, attacked))
                    mustBlocks.Add((blocker, attacker));
            }
        if (AllCreaturesMustBlockThisTurnEffect.Applies(state))
        {
            foreach (var blocker in available)
                if (facing.Any(attacker => LegalPair(blocker, attacker)))
                    requirements[blocker] = Math.Max(requirements.GetValueOrDefault(blocker), 1);
        }
        if (requirements.Count == 0 && lures.Count == 0 && mustBlocks.Count == 0 && mustBeBlocked.Count == 0) return null;

        var groups = new Dictionary<CardInstanceId, List<BlockAssignment>>();
        var mustUsed = new HashSet<CardInstanceId>();
        foreach (var (blocker, attacker) in mustBlocks.OrderBy(pair => pair.Attacker.Value).ThenBy(pair => pair.Blocker.Value))
        {
            if (!mustUsed.Add(blocker)) continue;
            var cap = MaxBlockersFor(state, state.Cards.Get(attacker)) ?? int.MaxValue;
            var list = groups.TryGetValue(attacker, out var existing) ? existing : groups[attacker] = [];
            if (list.Count >= cap) { mustUsed.Remove(blocker); continue; }
            list.Add(new BlockAssignment(blocker, attacker));
        }
        var needsPartner = new List<MenaceRequirement>();
        foreach (var id in facing)
        {
            var attacker = state.Cards.Get(id);
            var menace = HasBlockingKeyword(state, attacker, MagicKeywords.Menace);
            var cap = MaxBlockersFor(state, attacker) ?? int.MaxValue;
            if (menace && cap < 2 || cap == 0) continue;
            var existingCount = groups.TryGetValue(id, out var existingList) ? existingList.Count : 0;
            var required = available.Where(blocker => requirements.ContainsKey(blocker) && !mustUsed.Contains(blocker) && LegalPair(blocker, id))
                .OrderByDescending(blocker => requirements[blocker]).Take(Math.Max(0, cap - existingCount)).ToArray();
            if (required.Length == 0)
            {
                // A lone must-block against a menace attacker still needs its partner (CR 702.111b).
                if (menace && existingCount == 1)
                {
                    var partners = available.Where(blocker => !requirements.ContainsKey(blocker) && !mustUsed.Contains(blocker) && LegalPair(blocker, id)).ToArray();
                    if (partners.Length > 0) needsPartner.Add(new(id, 1, partners));
                }
                continue;
            }
            if (menace && required.Length + existingCount == 1)
            {
                var partners = available.Where(blocker => !requirements.ContainsKey(blocker) && !mustUsed.Contains(blocker) && LegalPair(blocker, id)).ToArray();
                if (partners.Length == 0) continue;
                needsPartner.Add(new(id, requirements[required[0]], partners));
            }
            var additions = required.Select(blocker => new BlockAssignment(blocker, id)).ToList();
            if (existingList is not null) existingList.AddRange(additions);
            else groups.Add(id, additions);
        }

        // Match limited partners to contested menace attackers. Augmenting paths free a flexible
        // partner for a different attacker without losing already satisfied requirements. Considering
        // the highest-weight attackers first maximizes weight as well as leaving equal ties legal.
        var matches = new Dictionary<CardInstanceId, MenaceRequirement>();
        foreach (var need in needsPartner.OrderByDescending(need => need.Weight))
            AssignPartner(need, []);
        foreach (var (partner, need) in matches)
            groups[need.Attacker].Add(new BlockAssignment(partner, need.Attacker));
        foreach (var need in needsPartner)
            if (groups[need.Attacker].Count < 2) groups.Remove(need.Attacker);
        var usedByRequired = groups.Values.SelectMany(list => list).Select(pair => pair.Blocker).ToHashSet();
        foreach (var id in facing.Where(mustBeBlocked.Contains))
        {
            if (groups.TryGetValue(id, out var existingMust) && existingMust.Count > 0) continue;
            var attacker = state.Cards.Get(id);
            var minimum = Math.Max(HasBlockingKeyword(state, attacker, MagicKeywords.Menace) ? 2 : 1, MinimumBlockers(state, attacker));
            var cap = MaxBlockersFor(state, attacker) ?? int.MaxValue;
            if (minimum > cap) continue;
            var candidates = available.Where(blocker => !usedByRequired.Contains(blocker) && LegalPair(blocker, id)).Take(minimum).ToArray();
            if (candidates.Length < minimum) continue;
            if (!groups.TryGetValue(id, out var mustList)) groups[id] = mustList = [];
            foreach (var blocker in candidates)
            {
                mustList.Add(new BlockAssignment(blocker, id));
                usedByRequired.Add(blocker);
            }
        }
        var plan = facing.Where(groups.ContainsKey).SelectMany(id => groups[id]).ToList();
        // CR 509.1c: every other creature able to block a lure attacker blocks one (each blocker blocks one attacker).
        if (lures.Count > 0)
        {
            var used = plan.Select(pair => pair.Blocker).ToHashSet();
            var counts = plan.GroupBy(pair => pair.Attacker).ToDictionary(group => group.Key, group => group.Count());
            var lureGroups = new Dictionary<CardInstanceId, List<BlockAssignment>>();
            foreach (var blocker in available.Where(blocker => !used.Contains(blocker)))
                foreach (var lure in facing.Where(lures.Contains))
                {
                    if ((MaxBlockersFor(state, state.Cards.Get(lure)) ?? int.MaxValue) <= counts.GetValueOrDefault(lure) || !LegalPair(blocker, lure)) continue;
                    counts[lure] = counts.GetValueOrDefault(lure) + 1;
                    (lureGroups.TryGetValue(lure, out var list) ? list : lureGroups[lure] = []).Add(new BlockAssignment(blocker, lure));
                    break;
                }
            foreach (var (lure, list) in lureGroups)
            {
                var minimum = Math.Max(HasBlockingKeyword(state, state.Cards.Get(lure), MagicKeywords.Menace) ? 2 : 1, MinimumBlockers(state, state.Cards.Get(lure)));
                if (list.Count + plan.Count(pair => pair.Attacker == lure) >= minimum) plan.AddRange(list);
            }
        }
        return new(requirements, plan) { Lures = lures, MustBlocks = mustBlocks, MustBeBlocked = mustBeBlocked };

        bool LegalPair(CardInstanceId blocker, CardInstanceId attacker) =>
            IsEligibleBlockPair(state, defender, blocker, attacker, attacked);

        bool AssignPartner(MenaceRequirement need, HashSet<CardInstanceId> visited)
        {
            foreach (var partner in need.Partners)
            {
                if (!visited.Add(partner)) continue;
                if (matches.TryGetValue(partner, out var competing) && !AssignPartner(competing, visited)) continue;
                matches[partner] = need;
                return true;
            }
            return false;
        }
    }
}
