// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>These whole two-creature damage programs need both legal original objects to deal damage.</summary>
    private bool TryResolveFailedPairedCreatureDamageTargets(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        var resolution = entry.Resolution;
        var fight = resolution.Ability.Effects is [CreatureFightEffect];
        if (entry.Kind != StackItemKind.Spell || !fight && resolution.Ability.Effects is not [CreaturePowerDamageEffect]) return false;

        var legal = 0;
        if (resolution.Targets.Count == 2 && resolution.Ability.Targets.Count == 2
            && resolution.StackTargets.Count == 0 && resolution.PlayerTargets.Count == 0
            && _auraTargetLocks.TryGetValue(resolution.Id, out var locks) && locks.Length == 2)
        {
            for (var slot = 0; slot < 2; slot++)
            {
                var target = resolution.Targets[slot];
                if (locks[slot] == IncarnationOf(target)
                    && ValidateTargets(state, [resolution.Ability.Targets[slot]], [target], [], entry.Controller, []).Accepted
                    && !HasColorProtectedSpellTarget(state, SpellCardOf(entry), [target])) legal++;
            }
        }
        if (legal == 2) return false;

        ForgetAuraTargetLock(resolution.Id);
        if (legal == 0)
        {
            runtime.Log("The creature-damage spell has no legal targets and does not resolve (CR 608.2b).");
            if (state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } card)
                runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
        }
        else
        {
            // One legal target permits resolution, but an illegal source cannot deal damage and
            // an illegal recipient cannot receive it (CR 608.2b; fight also uses CR 701.14b).
            runtime.Log(fight ? "Neither creature fights because one target is illegal (CR 701.14b)."
                : "The creature deals no damage because one target is illegal (CR 608.2b).");
            ExecuteResolutionEffects(Array.Empty<IEffect>(), new EffectContext(state, entry.Controller, resolution, runtime), entry);
        }
        return true;
    }
}
