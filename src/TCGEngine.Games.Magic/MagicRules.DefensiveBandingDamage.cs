// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static bool DefenderChoosesAttackerDamage(MatchState state, MagicCombatContext combat, CardInstance attacker) =>
        combat.UsesStrikeDamage && attacker.BlockedBy.Count > 0 && CombatDamagePower(state, combat, attacker) > 0
        && attacker.BlockedBy.Any(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } blocker
            // CR 802.2a: the defending player that attacker attacks (the only one outside an attack on several players).
            && blocker.Controller == combat.DefenderOf(attacker.Id) && blocker.BlockedBy.Contains(attacker.Id)
            && HasBlockingKeyword(state, blocker, MagicKeywords.Banding));

    private static (PlayerId Player, BlockerDamageChoice? Blocker) NextDamageAssignmentTurn(MatchState state, MagicCombatContext combat)
    {
        // CR 802.5: with several attacked players their assignments come in APNAP order.
        if (combat.IsSplitAttack) return NextSplitDamageAssignmentTurn(state, combat);
        var attackingPlayer = combat.AttackingPlayer;
        if (!combat.UsesStrikeDamage) return (attackingPlayer, null);
        var defenderHasAttackerChoice = false;
        foreach (var id in combat.Attackers)
        {
            if (combat.StrikeAssignments.Any(saved => saved.Attacker == id)) continue;
            if (!DefenderChoosesAttackerDamage(state, combat, state.Cards.Get(id))) return (attackingPlayer, null);
            defenderHasAttackerChoice = true;
        }

        // CR 101.4/703.4k + 702.22j/k: order the players making the choices, not the sides
        // dealing the damage. Ordinary zero-damage completions stay with the attacking seat.
        BlockerDamageChoice? defenderBlockerChoice = null;
        foreach (var choice in WaitingBlockerDamageChoices(state, combat))
        {
            if (choice.Player == attackingPlayer) return (attackingPlayer, choice);
            defenderBlockerChoice ??= choice;
        }
        if (defenderHasAttackerChoice) return (combat.DefendingPlayer, null);
        return defenderBlockerChoice is { } blocker ? (blocker.Player, blocker) : (attackingPlayer, null);
    }

    private static int DefensiveTrampleLethalDamage(MatchState state, MagicCombatContext combat,
        CardInstanceId attacker, CardInstanceId blocker)
    {
        // CR 702.19b: other damage already allocated in this pass counts even though none has
        // been dealt. An assigned deathtouch point is lethal regardless of prevention.
        var recipient = state.Cards.Get(blocker);
        var remaining = (long)ToughnessOf(state, recipient) - recipient.Damage;
        foreach (var other in combat.StrikeAssignments)
        {
            if (other.Attacker == attacker) continue;
            var index = other.Blockers.IndexOf(blocker);
            if (index < 0 || index >= other.DamageToBlockers.Count || other.DamageToBlockers[index] <= 0) continue;
            if (SourceHasDamageKeyword(state, other.Attacker, MagicKeywords.Deathtouch)) return 0;
            remaining -= other.DamageToBlockers[index];
        }
        if (remaining > 0 && SourceHasDamageKeyword(state, attacker, MagicKeywords.Deathtouch)) return 1;
        return (int)Math.Clamp(remaining, 0, int.MaxValue);
    }

    private static bool ValidateSavedDefensiveBandingDamage(MatchSnapshot.SnapshotState state, MagicCombatContext combat)
    {
        if (combat.Current != CombatStep.AssignDamage || !combat.UsesStrikeDamage || !combat.DamageStepEntered
            || combat.Attackers is not { Count: > 0 } attackers || combat.BlockingCreatures is not { } declared
            || combat.StrikeAssignments is not { Count: > 0 } assignments || !HasValidSavedStrikeAssignments(attackers, assignments)
            || !combat.DefendingPlayer.IsValid
            || combat.DefendingPlayer == combat.AttackingPlayer) return false;
        var found = false;
        foreach (var saved in assignments)
        {
            if (saved.DefensiveBandingChooser is not { } chooser) continue;
            found = true;
            if (chooser != combat.DefenderOf(saved.Attacker) || saved.Blockers is not { Count: > 0 } blockers
                || saved.DamageToBlockers.Sum(amount => (long)amount) + saved.DamageToPlayer == 0) return false;
            var source = state.Cards.FirstOrDefault(card => card.Id == saved.Attacker.Value);
            if (source is not { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } || source.Controller != combat.AttackingPlayer
                || source.BlockedBy is not { } actual || !actual.SequenceEqual(blockers.Select(id => id.Value))) return false;
            foreach (var id in blockers)
            {
                if (!declared.Contains(id) || !state.Cards.Any(card => card.Id == id.Value && card.Zone == ZoneId.Battlefield
                    && card.Controller == chooser && card.BlockedBy?.Contains(saved.Attacker.Value) == true)) return false;
            }
        }
        return found;
    }

    private static bool HasValidSavedStrikeAssignments(List<CardInstanceId> attackers, List<StrikeCombatAssignment> assignments)
    {
        var seen = new HashSet<CardInstanceId>();
        return assignments.All(assignment => assignment is not null && assignment.Attacker.IsValid
            && attackers.Contains(assignment.Attacker) && seen.Add(assignment.Attacker)
            && assignment.Blockers is { } blockers && blockers.All(id => id.IsValid)
            && blockers.Distinct().Count() == blockers.Count
            && assignment.DamageToBlockers is { } amounts && amounts.Count == blockers.Count
            && amounts.All(amount => amount >= 0) && assignment.DamageToPlayer >= 0
            && amounts.Sum(amount => (long)amount) + assignment.DamageToPlayer <= int.MaxValue);
    }
}
