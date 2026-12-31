// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal enum GraveyardReturnSweep
{
    /// <summary>Living Death: exile creature cards from graveyards, sacrifice all creatures, put the exiled cards onto the battlefield.</summary>
    LivingDeath,
    /// <summary>Rise of the Dark Realms: all creature cards from all graveyards, under your control.</summary>
    AllCreatureCardsUnderYourControl,
    /// <summary>Return to the Light Realms: all nonland permanent cards from your graveyard.</summary>
    OwnNonlandPermanentCards,
    /// <summary>Splendid Reclamation: all land cards from your graveyard to the battlefield tapped.</summary>
    OwnLandCardsTapped,
    /// <summary>The Mending of Dominaria: all land cards from your graveyard to the battlefield (untapped).</summary>
    OwnLandCards,
}

/// <summary>
/// Whole-graveyard returns. Every group moves together (CR 701.x group instructions), the cards come back under the stated
/// player's control, and only non-token cards are considered.
/// </summary>
/// <remarks>Auras that return this way are not attached to anything by this effect; whether they stay is left to the
/// engine's state-based action for an unattached Aura.</remarks>
internal sealed class GraveyardReturnSweepEffect(GraveyardReturnSweep sweep) : EffectComponent
{
    public override string Id => "graveyard_return_sweep:" + sweep;

    public override string Describe() => sweep switch
    {
        GraveyardReturnSweep.LivingDeath => "each player exiles all creature cards from their graveyard, then sacrifices all creatures they control, then puts the exiled cards onto the battlefield",
        GraveyardReturnSweep.AllCreatureCardsUnderYourControl => "put all creature cards from all graveyards onto the battlefield under your control",
        GraveyardReturnSweep.OwnLandCardsTapped => "return all land cards from your graveyard to the battlefield tapped",
        GraveyardReturnSweep.OwnLandCards => "return all land cards from your graveyard to the battlefield",
        _ => "return all nonland permanent cards from your graveyard to the battlefield",
    };

    public override void Resolve(EffectContext ctx)
    {
        switch (sweep)
        {
            case GraveyardReturnSweep.LivingDeath:
                LivingDeath(ctx);
                break;
            case GraveyardReturnSweep.AllCreatureCardsUnderYourControl:
                Return(ctx, ctx.State.TurnOrder.SelectMany(player => GraveyardCards(ctx, player, creature: true)).ToArray(), ctx.Controller);
                break;
            case GraveyardReturnSweep.OwnLandCardsTapped or GraveyardReturnSweep.OwnLandCards:
                var lands = ctx.State.Cards.InZone(ZoneId.Of(ZoneKind.Graveyard, ctx.Controller))
                    .Where(card => !card.IsToken && ctx.State.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Land))
                    .Select(card => card.Id).ToArray();
                if (lands.Length > 0)
                {
                    foreach (var id in lands) ctx.State.Cards.Get(id).Controller = ctx.Controller;
                    if (sweep == GraveyardReturnSweep.OwnLandCards) ctx.Runtime.MoveCardsToBattlefieldTogether(lands);
                    else ctx.Runtime.MoveCardsToBattlefieldTappedTogether(lands);
                }
                break;
            default:
                Return(ctx, GraveyardCards(ctx, ctx.Controller, creature: false), ctx.Controller);
                break;
        }
    }

    private static CardInstanceId[] GraveyardCards(EffectContext ctx, PlayerId player, bool creature) =>
        ctx.State.Cards.InZone(ZoneId.Of(ZoneKind.Graveyard, player))
            .Where(card => !card.IsToken && ctx.State.Cards.GetDefinition(card.Id) is var definition
                && (creature ? definition.HasType(MagicCardTypes.Creature)
                    : MagicCardTypes.IsPermanent(definition.Types) && !definition.HasType(MagicCardTypes.Land)))
            .Select(card => card.Id).ToArray();

    private static void Return(EffectContext ctx, CardInstanceId[] cards, PlayerId controller)
    {
        if (cards.Length == 0) return;
        foreach (var id in cards) ctx.State.Cards.Get(id).Controller = controller;
        ctx.Runtime.MoveCardsToBattlefieldTogether(cards);
        // A card that did not arrive goes back to its owner's control record so a stale value never leaks.
        foreach (var id in cards)
            if (ctx.State.Cards.Get(id) is { Zone.Kind: not ZoneKind.Battlefield } card) card.Controller = card.Owner;
    }

    private static void LivingDeath(EffectContext ctx)
    {
        var order = ctx.State.TurnOrder.ToList();
        var start = order.IndexOf(ctx.State.ActivePlayer);
        if (start > 0) order = [.. order.Skip(start), .. order.Take(start)];
        var exiled = order.SelectMany(player => GraveyardCards(ctx, player, creature: true)).ToArray();
        if (exiled.Length > 0) ctx.Runtime.ExileCardsTogether(exiled);
        var creatures = ctx.State.Battlefields.Where(card => MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        if (creatures.Length > 0) Sacrifices.Together(ctx.Runtime, creatures);
        // Each player puts back only the cards they exiled, under their own control (they are their own graveyard's cards).
        var back = exiled.Where(id => ctx.State.Cards.Get(id).Zone.Kind == ZoneKind.Exile).ToArray();
        foreach (var id in back) ctx.State.Cards.Get(id).Controller = ctx.State.Cards.Get(id).Owner;
        if (back.Length > 0) ctx.Runtime.MoveCardsToBattlefieldTogether(back);
    }
}

/// <summary>"Return all creature cards with power N or less from your graveyard to your hand"
/// (Dawn): printed power decides, the cards are in the graveyard when the instruction resolves.</summary>
internal sealed class ReturnWeakGraveyardCreaturesEffect(int maxPower) : EffectComponent
{
    public override string Id => $"return_graveyard_creatures_power_at_most:{maxPower}";
    public override string Describe() => $"return all creature cards with power {maxPower} or less from your graveyard to your hand";

    public override void Resolve(EffectContext ctx)
    {
        var cards = ctx.State.Cards.InZone(ZoneId.Of(ZoneKind.Graveyard, ctx.Controller))
            .Where(card => !card.IsToken && ctx.State.Cards.GetDefinition(card.Id) is var definition
                && definition.HasType(MagicCardTypes.Creature) && definition.Stats.Power <= maxPower)
            .Select(card => card.Id).ToArray();
        foreach (var id in cards)
            ctx.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, ctx.Controller));
        if (cards.Length > 0) ctx.Log($"{cards.Length} creature card(s) returned to your hand.");
    }
}
