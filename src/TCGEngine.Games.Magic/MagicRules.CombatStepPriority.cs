// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// CR 510.3, 510.4 and 511: the priority windows of the combat damage steps and of the end of combat step, which every combat
/// phase reaches.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every combat damage step gives priority.</b> CR 510.3: "Third, the active player gets priority." The step used to keep its
/// window only while a triggered ability waited, so a combat whose damage triggered nothing ended in the same action that dealt
/// the damage - before the state-based actions that follow it, so a creature that died to combat damage died in the
/// postcombat main phase and its "when this dies" ability resolved there instead of in the combat damage step (CR 510.3a).
/// Now the active player gets priority after the damage of every combat damage step, the first-strike one included
/// (CR 510.4), also when no creature is left to assign damage: the step itself is not skipped once attackers were declared
/// (CR 508.8 skips it only when none were). The state-based actions run before that priority, so the abilities that trigger
/// on them are put on the stack in the step.
/// </para>
/// <para>
/// <b>The first-strike combat damage step is a combat damage step.</b> Its window used to be recorded as the declare blockers
/// step's (<see cref="CombatStep.BeforeDamagePriority"/>), so a sentence about "the declare blockers step" (sneak) read it as
/// one; it is <see cref="CombatStep.AfterDamagePriority"/> now, with <see cref="MagicCombatContext.SecondDamageStepPending"/>
/// saying that the second combat damage step follows instead of the end of combat step.
/// </para>
/// <para>
/// <b>The end of combat step is never skipped.</b> CR 511.1: "Once it begins, the active player gets priority." CR 508.8 skips
/// only the declare blockers and combat damage steps of a combat with no attackers, so an empty declaration goes on to the end of
/// combat step too. "At end of combat" abilities trigger as it begins (CR 511.2): Lowland Basilisk's and Cockatrice's delayed
/// destruction, "sacrifice it at end of combat" and the other delayed abilities of <see cref="EndOfCombatDelayed"/>. Creatures
/// stay attacking and blocking through the step and are removed from combat as it ends (CR 511.3), after which the postcombat
/// main phase begins.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>The active player, or the next player in turn order when the active player has left the game (CR 800.4a).</summary>
    private static PlayerId ActiveOrNextPlayer(MatchState state) =>
        state.TryGetPlayer(state.ActivePlayer, out var active) && !active.HasLost ? state.ActivePlayer : NextPlayerAfter(state, state.ActivePlayer);

    /// <summary>
    /// CR 510.3: the active player gets priority in this combat damage step. A step that dealt first-strike damage is the
    /// first of two (CR 510.4).
    /// </summary>
    /// <param name="emit">
    /// False on the pass path: <see cref="PassPriority"/> hands priority to the active player itself once the step advanced.
    /// </param>
    private static void OpenCombatDamagePriority(MatchState state, MagicCombatContext combat, IEffectRuntime runtime, bool emit)
    {
        if (combat.UsesStrikeDamage && !combat.FirstStrikePassCompleted)
        {
            // CR 510.4: after the first-strike combat damage step, a second combat damage step instead of the end of combat step.
            combat.FirstStrikePassCompleted = true;
            combat.SecondDamageStepPending = true;
            combat.DamageStepEntered = false;
        }
        combat.Current = CombatStep.AfterDamagePriority;
        var priority = ActiveOrNextPlayer(state);
        state.PriorityPlayer = state.PriorityChainStart = priority;
        state.PriorityPassedTwice = false;
        if (emit && priority.IsValid) runtime.Emit(new PriorityReceivedEvent(priority));
    }

    /// <summary>Every player passed in succession in a combat damage step with an empty stack: the next step begins.</summary>
    private void EndCombatDamageStep(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        if (!combat.SecondDamageStepPending)
        {
            BeginEndOfCombatStep(state, combat, runtime);
            return;
        }
        // CR 510.4: the second combat damage step; the attacking player announces its damage (CR 510.1).
        combat.SecondDamageStepPending = false;
        combat.Current = CombatStep.AssignDamage;
        // A combat step ending is a step ending (CR 106.4, 500.4).
        EmptyManaPools(state, runtime);
        BeginStrikeDamageStep(state, combat);
        state.PriorityPlayer = state.PriorityChainStart = combat.AttackingPlayer;
        state.PriorityPassedTwice = false;
        runtime.Emit(new PriorityReceivedEvent(combat.AttackingPlayer));
    }

    /// <summary>
    /// CR 511.1-511.2: the end of combat step begins - its "at end of combat" abilities trigger, and the active player gets
    /// priority (handed out by <see cref="PassPriority"/>, the only path that ends the step before it).
    /// </summary>
    private void BeginEndOfCombatStep(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        combat.Current = CombatStep.EndOfCombatPriority;
        combat.SecondDamageStepPending = false;
        // A combat step ending is a step ending (CR 106.4, 500.4).
        EmptyManaPools(state, runtime);
        QueueBasiliskEndTriggers(state, combat, runtime);
        CollectEndOfCombatDelayedTriggers(state, runtime);
        CollectClockworkEndOfCombatTriggers(state, combat, runtime);
        CollectWretchedEndOfCombatTriggers(state, combat, runtime);
        var priority = ActiveOrNextPlayer(state);
        state.PriorityPlayer = state.PriorityChainStart = priority;
        state.PriorityPassedTwice = false;
    }

    /// <summary>
    /// CR 511.3: as the end of combat step ends, every creature is removed from combat; then the combat phase is over and the
    /// postcombat main phase begins.
    /// </summary>
    private void EndEndOfCombatStep(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        var combatants = combat.Attackers.Concat(combat.BlockingCreatures ?? []).Distinct()
            .Concat(state.Battlefields.Where(card => card.IsAttacking || card.HasBeenBlocked || card.BlockedBy.Count > 0).Select(card => card.Id))
            .Distinct().ToArray();
        foreach (var id in combatants)
            if (state.Cards.TryGet(id) is { } card)
            {
                card.IsAttacking = false;
                card.HasBeenBlocked = false;
                card.BlockedBy.Clear();
            }
        EndCombat(state, runtime);
    }

    /// <summary>
    /// The second-combat-damage-step mark and the first-strike combat damage step's priority window, both ways (CR 510.4): a
    /// saved mark belongs to that window, and that window - first-strike damage dealt by initial strikers, the regular step not
    /// entered yet - carries the mark, so a snapshot can neither add a second step nor drop it.
    /// </summary>
    private bool TryValidateCombatStepPrioritySnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        if (state.Phase != nameof(MagicPhase.Combat)
            || ParsePhaseContext(state.PhaseContextJson ?? "") is not MagicCombatContext combat) return true;
        var firstStrikeWindow = combat is { Current: CombatStep.AfterDamagePriority, UsesStrikeDamage: true, FirstStrikePassCompleted: true,
            DamageStepEntered: false } && combat.InitialStrikeParticipants.Count > 0;
        if (combat.SecondDamageStepPending == firstStrikeWindow)
        {
            // CR 508.8: the mark of a creature put onto the battlefield attacking belongs to a combat whose declaration was empty.
            if (!combat.EnteredAttackingAfterEmptyDeclaration || combat.NoAttackersDeclared) return true;
            error = "The snapshot marks a creature put onto the battlefield attacking after an attack declaration that was not empty.";
            return false;
        }
        if (combat.SecondDamageStepPending)
            error = "The snapshot marks a second combat damage step outside the first-strike combat damage step.";
        else
            error = "The snapshot ends the first-strike combat damage step without the second combat damage step.";
        return false;
    }
}

public sealed partial class MagicCombatContext
{
    /// <summary>
    /// In the first-strike combat damage step's priority window: the second combat damage step follows, not the end of combat
    /// step (CR 510.4).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool SecondDamageStepPending { get; set; }

    /// <summary>
    /// A creature was put onto the battlefield attacking after an empty attack declaration (CR 508.8): this combat has its
    /// declare blockers and combat damage steps even when that creature has left. Written only when set, so every other
    /// combat serializes as before.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool EnteredAttackingAfterEmptyDeclaration { get; set; }
}
