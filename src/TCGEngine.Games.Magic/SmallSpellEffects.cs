// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Return target creature to its owner's hand. Its controller loses N life." The controller is read before it leaves.</summary>
internal sealed class ReturnCreatureControllerLosesLifeEffect(int life) : EffectComponent
{
    public override string Id => $"return_target_to_hand:controller_loses_{life}";
    public override string Describe() => $"return target creature to its owner's hand; its controller loses {life} life";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
            || !MagicRules.HasCurrentType(ctx.State, target.Id, MagicCardTypes.Creature))
        {
            ctx.Log("The target creature is no longer on the battlefield.");
            return;
        }
        var controller = target.Controller;
        ctx.Runtime.MoveCard(target.Id, ZoneId.Of(ZoneKind.Hand, target.Owner));
        ctx.Runtime.LoseLife(controller, life);
    }
}

/// <summary>"You gain N life for each creature attacking you." Counted as the spell resolves.</summary>
internal sealed class GainLifePerAttackerEffect(int perCreature) : EffectComponent
{
    public override string Id => $"gain_life_per_creature_attacking_you:{perCreature}";
    public override string Describe() => $"gain {perCreature} life for each creature attacking you";

    public override void Resolve(EffectContext ctx)
    {
        // CR 802.2a: each creature attacking this player counts, wherever the rest of the attack is aimed.
        if (ctx.State.PhaseContext is not MagicCombatContext combat || !combat.OnDefendingSide(ctx.Controller)) return;
        var attackers = ctx.State.Battlefields.Count(card => card.IsAttacking && combat.Attackers.Contains(card.Id)
            && combat.DefenderOf(card.Id) == ctx.Controller && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature));
        if (attackers > 0) ctx.Runtime.GainLife(ctx.Controller, attackers * perCreature);
    }
}

/// <summary>"Return target creature card from your graveyard to your hand. If it's a Zombie card, draw a card."</summary>
internal sealed class ReturnOwnGraveyardCreatureToHandEffect(TargetSpec spec) : EffectComponent
{
    public override string Id => "return_own_graveyard_creature_to_hand:draw_if_zombie";
    public override string Describe() => "return target creature card from your graveyard to your hand; if it's a Zombie card, draw a card";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { } card || !spec.IsLegalTarget(ctx.State, card.Id, ctx.Controller))
        {
            ctx.Log("The target card is no longer in your graveyard.");
            return;
        }
        // Read before the move: the card's subtypes as a card in the graveyard.
        var zombie = MagicRules.HasCurrentSubtype(ctx.State, card.Id, "Zombie");
        ctx.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
        if (zombie) ctx.Runtime.DrawCard(ctx.Controller, 1);
    }
}

/// <summary>"Each creature deals damage to itself equal to its power." Every amount is fixed from the board first.</summary>
/// <remarks>The damage is dealt by the creature itself in the rules; this runtime has no creature damage source for it,
/// so deathtouch and lifelink of the creature are not applied.</remarks>
internal sealed class EachCreatureDamagesItselfEffect : EffectComponent
{
    public override string Id => "each_creature_damages_itself_equal_to_power";
    public override string Describe() => "each creature deals damage to itself equal to its power";

    public override void Resolve(EffectContext ctx)
    {
        var amounts = ctx.State.Battlefields.Where(card => MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature))
            .Select(card => (card.Id, Power: MagicRules.PowerOf(ctx.State, card))).Where(item => item.Power > 0).ToArray();
        foreach (var (id, power) in amounts)
            ctx.Runtime.DealDamage(id, power, "creature damages itself");
    }
}
