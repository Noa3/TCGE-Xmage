// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static void RetireResolvedBattlefieldModifiers(MatchState state, CardInstanceId id, ZoneId from, ZoneId to)
    {
        if (from.Kind != ZoneKind.Battlefield || to.Kind == ZoneKind.Battlefield)
            return;
        var card = state.Cards.TryGet(id);
        if (card is null) return;

        // CR 400.7: the physical ID can be reused, but resolved bonuses belong to the departed object.
        // Do not erase other module metadata or withdraw bonuses from unrelated recipients when
        // the spell card which originally generated a bonus leaves the stack.
        RetireLiegeEffects(state, card);
        WhileSourceTappedEffects.RemoveForSource(state, id);
        // An "at end of combat" delayed ability refers to the departed object, not to this card's next one (EndOfCombatDelayed).
        EndOfCombatDelayed.ForgetObject(card);
        RetireUndercityGrants(card);
        card.PreventedDamage = 0;
        card.StatModifiers.RemoveAll(modifier => modifier.Stat is "power" or "toughness");
        card.TurnBound.RemoveAll(effect => effect.Kind == PreventCombatDamageToAndByTargetEffect.Kind
            || effect.Kind == CannotBlockUntilEndOfTurnEffect.Kind
            || effect.Kind == LureUntilEndOfTurnEffect.Kind || effect.Kind == LureRequirement.MustBeBlockedThisTurnKind
            || DealtDamageToPlayerThisTurn.IsMark(effect.Kind)
            || effect.Kind == PreventAllDamageToTargetCreaturesEffect.Kind
            || effect.Kind == BlockEachAttackerThisTurn
            || effect.Kind == CannotAttackOrBlockUntilEndOfTurnEffect.Kind
            || effect.Kind == CannotBeBlockedThisTurnEffect.Kind
            || effect.Kind == PendingDeathtouchDamageKind
            || effect.Kind == BlackViseRecipe.ChoiceKind
            || effect.Kind == RegenerateTargetEffect.ShieldKind
            || effect.Kind == DamageAndPreventRegenerationEffect.RestrictionKind
            || NextUntapRestriction.IsKind(effect.Kind)
            || effect.Kind == ControlUntilEndOfTurn.Kind
            || effect.Kind == SkipTargetsNextUntapEffect.Kind
            || effect.Kind == FreezeWhileSourceTappedEffect.Kind
            || LoseSourceKeywordEffect.IsLossState(effect)
            || effect.Kind == DisableOwnDamagePreventionEffect.Kind
            || effect.Kind == MagicTurnDamage.Kind
            || effect.Kind == Crew.Kind
            || LandTypeStamp.IsKind(effect.Kind)
            || SelfAnimation.IsKind(effect.Kind) || effect.Kind == SelfAnimation.NoAbilitiesKind
            || BasePowerToughness.IsKind(effect.Kind)
            || (effect.Keyword is { } keyword && effect.Kind == GrantKeywordUntilEndOfTurnEffect.KindFor(keyword)));

        // The entry choice belongs to the departed Horn incarnation. Already-triggered abilities
        // keep their own captured type rather than reading a future incarnation's choice.
        if (ChosenTypeEntry.HasProgram(state.Cards.GetDefinition(id)))
            card.TurnBound.RemoveAll(effect => effect.Kind == CreatureTypeChoice.Kind);
    }
}
