// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Put target creature card from a graveyard onto the battlefield under your control." (Reanimate also costs life equal to
/// the card's mana value.) The target is re-checked against its original description as the spell resolves; a card that has
/// left the graveyard, or stopped being a legal card for the spell, does nothing (CR 608.2b).
/// </summary>
internal sealed class ReanimateTargetEffect(TargetSpec spec, bool loseLifeEqualToManaValue = false) : EffectComponent
{
    public override string Id => "reanimate_target_under_your_control" + (loseLifeEqualToManaValue ? ":lose_life_mana_value" : "");

    public override string Describe() => "put the target card from a graveyard onto the battlefield under your control"
        + (loseLifeEqualToManaValue ? "; you lose life equal to its mana value" : "");

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { } card || !spec.IsLegalTarget(ctx.State, card.Id, ctx.Controller))
        {
            ctx.Log("The target card is no longer in a legal graveyard.");
            return;
        }
        // Read before the card changes zones: the card's own mana value, with X as zero outside the stack and battlefield.
        var manaValue = MagicPermanentManaValue.OfDefinition(ctx.State.Cards.GetDefinition(card.Id));
        card.Controller = ctx.Controller;
        ctx.Runtime.MoveCard(card.Id, ZoneId.Battlefield);
        if (card.Zone.Kind != ZoneKind.Battlefield) card.Controller = card.Owner;
        if (loseLifeEqualToManaValue && manaValue > 0) ctx.Runtime.LoseLife(ctx.Controller, (int)manaValue);
    }
}

/// <summary>
/// "At the beginning of your next end step, exile it." (Puppeteer Clique): the returned
/// creature is tagged on resolution and exiled by the end-step sweep
/// (MagicRules.CollectStepTriggers), the Blitz pattern at its own step.
/// </summary>
internal sealed class MarkExileAtNextEndStepEffect : EffectComponent
{
    internal const string Tag = "magic.exile-at-next-end-step";

    public override string Id => "mark-exile-at-next-end-step";
    public override string Describe() => "exile it at the beginning of your next end step";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { } target) return;
        if (ctx.State.Cards.TryGet(target.Id) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        card.Tags.Add(Tag);
        ctx.Log($"{ctx.State.Cards.GetDefinition(card.Id).Name} will be exiled at the beginning of your next end step.");
    }

    internal static void ExileDue(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Cards.All().Where(card => card.Tags.Contains(Tag) && card.Zone.Kind != ZoneKind.Battlefield))
            card.Tags.Remove(Tag);
        foreach (var card in state.Battlefields.Where(card => card.Tags.Contains(Tag) && card.Controller == state.ActivePlayer).ToArray())
        {
            card.Tags.Remove(Tag);
            runtime.ExileCardsTogether([card.Id]);
        }
    }
}
