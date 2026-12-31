// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "That spell deals damage to each opponent equal to the number of instant or sorcery spells
/// you've cast this turn." (Sorcerer Class level 3): the spell that was just cast (the trigger's
/// event object) deals that much damage to each opponent of its caster as this trigger resolves.
/// </summary>
internal sealed class CastSpellDealsDamageEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "cast-spell-deals-damage";

    public override string Describe() => "that spell deals damage to each opponent equal to the number of instant or sorcery spells you've cast this turn";

    public override void Resolve(EffectContext context)
    {
        var caster = EventPlayer.Of(context) ?? context.Controller;
        var amount = SpellCastCounts.InstantOrSorceryOfPlayer(context.State, caster, context.State.TurnNumber);
        if (amount <= 0) return;
        var spell = context.Resolution.EventController?.Object is { IsValid: true } chosen
            ? chosen : context.Resolution.Source;
        foreach (var opponent in context.State.OpponentsOf(caster))
            if (!opponent.HasLost)
                context.Runtime.DealDamageToPlayer(new PlayerDamage(spell, caster, opponent.Id, amount));
    }
}
