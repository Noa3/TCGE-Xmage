// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// CR 510.2-510.3a: the abilities that triggered on combat damage are put on the stack in the combat damage step that dealt
/// it, before the active player gets priority in that step - with first or double strike in the first-strike combat damage
/// step for that damage (CR 510.4) - and never later, when combat has ended.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every trigger, not a list of them.</b> The damage step used to stay open only for the triggers named one by one (the
/// monarch and the initiative, the creature's own "deals combat damage to a player" sentence, Yuriko's Ninjas, Fungusaur, a
/// "deals combat damage to a creature" trigger), so every other one - "whenever a creature you control deals combat damage to
/// a player", renown, enrage, "whenever ~ deals damage", a life-gain trigger of a lifelink hit, a vanguard avatar's combat
/// damage ability - waited until the postcombat main phase. CR 510.3a names no source: "any abilities that triggered on damage
/// being dealt". So every ability that waits once the damage is dealt is put on the stack in the step, whoever controls it and
/// wherever its source is (a permanent, a vanguard card in the command zone); the existing placement puts them on the stack
/// in APNAP order, with its trigger-order and target questions (CR 603.3b), in a Planechase game too. Planar abilities never
/// wait here: an implemented plane triggers on planeswalking, chaos, the planar die and steps only (PlanarTrigger).
/// </para>
/// <para>
/// <b>Damage to permanents is dispatched here.</b> It is recorded on the damaged permanent and otherwise dispatched before the
/// next state-based check (<see cref="CollectDamageEventTriggers"/>), which for the last combat damage step came after combat
/// had already ended. Dispatching it as the damage step finishes is the same collection at the moment the damage was dealt
/// (CR 510.2); without a recorded event it does nothing.
/// </para>
/// <para>
/// <b>Every combat damage step gives priority now</b> (CR 510.3, MagicRules.CombatStepPriority.cs), whether its damage triggered
/// something or not, so the abilities that trigger on the state-based actions after the damage - a creature that died to it -
/// are put on the stack in the step as well.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>Puts the abilities that triggered on this combat damage on the waiting list as the damage is dealt (CR 510.3a).</summary>
    private void DispatchCombatDamageTriggers(MatchState state, IEffectRuntime runtime) => CollectDamageEventTriggers(state, runtime);
}
