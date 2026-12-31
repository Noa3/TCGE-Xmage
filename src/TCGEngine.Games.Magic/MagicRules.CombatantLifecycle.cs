// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private void ReconcileCombatAssignments(MatchState state, IEffectRuntime runtime)
    {
        if (state.PhaseContext is not MagicCombatContext combat)
            return;

        SweepBasiliskBlocks(state, combat);

        // CR 506.4: zone changes and removal from combat apply even if every player is alive.
        combat.Attackers.RemoveAll(id =>
        {
            if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } attacker)
            {
                if (HasCurrentType(state, id, MagicCardTypes.Creature)) return false;
                attacker.IsAttacking = false;
                attacker.HasBeenBlocked = false;
                attacker.BlockedBy.Clear();
            }
            combat.NoteAttackerRemoval(id);
            return true;
        });
        combat.PruneAttackBands();
        combat.BlockingCreatures?.RemoveAll(id => state.Cards.TryGet(id) is not { } card
            || card.Zone.Kind != ZoneKind.Battlefield || !combat.OnDefendingSide(card.Controller) || LeftItsDefendersBlock(combat, card)
            || !HasCurrentType(state, id, MagicCardTypes.Creature));
        foreach (var card in state.Battlefields)
        {
            if (card.BlockedBy.Count == 0) continue;
            if (!HasCurrentType(state, card.Id, MagicCardTypes.Creature)) card.BlockedBy.Clear();
            else card.BlockedBy.RemoveAll(id => state.Cards.TryGet(id) is not { } other
                || other.Zone.Kind != ZoneKind.Battlefield || !HasCurrentType(state, id, MagicCardTypes.Creature)
                // CR 400.7/506.4: a returned physical card is not its previous blocking object.
                || !other.BlockedBy.Contains(card.Id));
        }

        if (combat.UsesStrikeDamage)
        {
            combat.StrikeAssignments.RemoveAll(assignment => !combat.Attackers.Contains(assignment.Attacker)
                || assignment.DefensiveBandingChooser.HasValue && state.Cards.TryGet(assignment.Attacker) is { } attacker
                    && (!DefenderChoosesAttackerDamage(state, combat, attacker) || !attacker.BlockedBy.SequenceEqual(assignment.Blockers)));
            if (combat.Current == CombatStep.AssignDamage)
                TryFinishStrikeDamagePass(state, combat, runtime);
        }

        // Keep a real blocker declaration and unfinished resolutions. No synthetic command is
        // needed when the existing damage step has no outstanding creatures left to assign: with nothing to deal, the active
        // player gets priority in the combat damage step (CR 510.3), which is not skipped once attackers were declared.
        if (combat.Current == CombatStep.AssignDamage && combat.Attackers.Count == 0
            && state.PendingDecisions.Count == 0 && state.Stack.Count == 0)
            OpenCombatDamagePriority(state, combat, runtime, emit: true);
    }
}
