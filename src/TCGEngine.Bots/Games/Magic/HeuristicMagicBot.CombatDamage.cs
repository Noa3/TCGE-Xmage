// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    /// <summary>Prefers damage to opponents over damage to itself, using only offered assignments.</summary>
    public GameAction? DecideCombatDamage(PlayerView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view.Outcome is not null || view.PendingDecisions.Count != 0) return null;
        var candidates = view.LegalActions.Where(offer => offer.Action is AssignCombatDamageAction damage
            && damage.Player == view.Viewer && damage.Attacker.IsValid && damage.DamageToPlayer >= 0
            && damage.DamageToBlockers is not null && damage.DamageToBlockers.All(amount => amount >= 0)).ToArray();
        if (candidates.Length == 0) return null;
        var best = candidates.Max(Score);
        var comparable = candidates.Where(offer => Score(offer) == best).ToArray();
        return comparable[_random.Next(comparable.Length)].Action;

        int Score(LegalAction offer)
        {
            var action = (AssignCombatDamageAction)offer.Action;
            return action.Defender == view.Viewer ? -action.DamageToPlayer : action.DamageToPlayer;
        }
    }
}
