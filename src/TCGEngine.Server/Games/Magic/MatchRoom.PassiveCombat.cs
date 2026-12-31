// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Server;

public sealed partial class MatchRoom
{
    private string? _passiveCombatOffersMore;

    /// <summary>
    /// Whether an absent seat's passive step may skip the pacing: a Magic combat priority window - the beginning of combat
    /// step (CR 507.2), a combat damage step after its damage (CR 510.3) or the end of combat step (CR 511.1) - in which
    /// passing is all the seat could do, apart from mana abilities that only tap and add mana and that it never uses.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>When, not what.</b> The passive step itself is unchanged: it submits the same pass it would submit after the
    /// pause, so the match, its recording and its snapshots are the same; only the wall-clock wait before it goes. At most
    /// one passive step still runs per tick, and every table view is still broadcast between two of them.
    /// </para>
    /// <para>
    /// Every other moment keeps the pause, and so does a combat window in which the absent seat could have done something
    /// else (an instant, an ability, a mana ability with another cost). A state found to offer more is not asked again until
    /// it changes, so the legal actions are not computed on every tick of the pause.
    /// </para>
    /// </remarks>
    private bool PassesCombatWindowAtOnce(DecisionRequest? pending, PlayerId owner, string stateKey)
    {
        if (pending is not null || Engine is not { } engine || _passiveCombatOffersMore == stateKey
            || engine.State.PhaseContext is not MagicCombatContext { Current: CombatStep.BeginningOfCombatPriority
                or CombatStep.AfterDamagePriority or CombatStep.EndOfCombatPriority }
            || engine.State.PriorityPlayer != owner) return false;
        var legal = engine.Rules.GetLegalActions(engine.State, owner);
        if (legal.Count(offer => offer.Action is PassPriorityAction) == 1 && legal.All(offer =>
                offer.Action is PassPriorityAction or ConcedeAction
                || offer.Action is ActivateAbilityAction { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0 }
                    && offer.ResourceGain is { Count: > 0 }))
            return true;
        _passiveCombatOffersMore = stateKey;
        return false;
    }
}
