// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Target player sacrifices a creature." The target player, not the caster, picks which creature (CR 701.21a), through
/// the standard sacrifice question. Chosen at resolution from the creatures that player controls then, so hexproof and
/// protection on them are irrelevant: nothing is targeted but the player.
/// </summary>
internal sealed class TargetPlayerSacrificeEffect : EffectComponent
{
    public override string Id => "sacrifice:creature:target-player";
    public override string Describe() => "target player sacrifices a creature";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } player)
        {
            ctx.Log("The target player is gone.");
            return;
        }
        var options = ctx.State.Zone(ZoneId.Battlefield).Order
            .Select(id => ctx.State.Cards.Get(id))
            .Where(card => card.Controller == player.Id && card.Zone.Kind == ZoneKind.Battlefield
                && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature))
            .Select(card => new DecisionOption(card.Id.Value.ToString(), card.IsFaceDown ? "Face-down creature" : ctx.State.Cards.GetDefinition(card.Id).Name, card.Id))
            .ToArray();
        if (options.Length == 0)
        {
            ctx.Log($"{player.Id} controls no creature to sacrifice.");
            return;
        }
        ctx.Runtime.CreateDecision(new DecisionRequest(ctx.Runtime.NewDecisionId(), player.Id, DecisionKind.ChooseCard,
            "Sacrifice a creature.", options, 1, 1, SacrificeEffect.KeyFor(ctx)));
    }
}
