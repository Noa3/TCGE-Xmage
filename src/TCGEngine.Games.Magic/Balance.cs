// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each player chooses a number of lands they control equal to the number of lands controlled by
/// the player who controls the fewest, then sacrifices the rest. Players discard cards and
/// sacrifice creatures the same way." (Balance): the three counts are read from the board at
/// resolution (the choices are independent - each player's options are only their own cards - so
/// they are all asked at once, in turn order from the active player, like an edict's). A player
/// who must give up everything in a category does so without a question; the rest answer the
/// ordinary sacrifice/discard questions (<see cref="SacrificeEffect.KeyFor"/> /
/// <see cref="DiscardEffect.KeyFor"/>).
/// </summary>
internal sealed class BalanceEffect : EffectComponent
{
    public override string Id => "balance";
    public override string Describe() => "each player sacrifices lands, discards cards and sacrifices creatures down to the fewest any player has";

    public override void Resolve(EffectContext ctx)
    {
        var order = ctx.State.TurnOrder.ToList();
        var start = order.IndexOf(ctx.State.ActivePlayer);
        if (start > 0) order = [.. order.Skip(start), .. order.Take(start)];
        var alive = order.Where(player => !ctx.State.Player(player).HasLost).ToList();
        if (alive.Count == 0) return;

        var lands = alive.ToDictionary(player => player, player => ctx.State.Battlefields
            .Where(card => card.Controller == player && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Land))
            .Select(card => card.Id).ToList());
        var hands = alive.ToDictionary(player => player,
            player => ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToList());
        var creatures = alive.ToDictionary(player => player, player => ctx.State.Battlefields
            .Where(card => card.Controller == player && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToList());

        var fewestLands = lands.Values.Min(cards => cards.Count);
        var fewestCards = hands.Values.Min(cards => cards.Count);
        var fewestCreatures = creatures.Values.Min(cards => cards.Count);

        var automaticSacrifices = new List<CardInstanceId>();
        var automaticDiscards = new List<CardInstanceId>();
        foreach (var player in alive)
        {
            Ask(ctx, player, lands[player], lands[player].Count - fewestLands, "land", automaticSacrifices);
            Ask(ctx, player, hands[player], hands[player].Count - fewestCards, "card", automaticDiscards);
            Ask(ctx, player, creatures[player], creatures[player].Count - fewestCreatures, "creature", automaticSacrifices);
        }

        if (automaticSacrifices.Count == 1) Sacrifices.One(ctx.Runtime, automaticSacrifices[0]);
        else if (automaticSacrifices.Count > 1) Sacrifices.Together(ctx.Runtime, automaticSacrifices);
        if (automaticDiscards.Count > 0) ctx.Runtime.DiscardCardsTogether(automaticDiscards);
        ctx.Log("Balance equalizes lands, hands and creatures.");
    }

    private void Ask(EffectContext ctx, PlayerId player, List<CardInstanceId> cards, int giveUp, string kind,
        List<CardInstanceId> automatic)
    {
        if (giveUp <= 0) return;
        if (giveUp >= cards.Count)
        {
            automatic.AddRange(cards);
            return;
        }
        var options = cards.Select(id => new DecisionOption(id.Value.ToString(),
            ctx.State.Cards.GetDefinition(id).Name, id)).ToArray();
        var prompt = kind == "card"
            ? $"Discard exactly {giveUp} cards."
            : giveUp == 1 ? $"Sacrifice a {kind}." : $"Sacrifice {giveUp} {kind}s.";
        ctx.Runtime.CreateDecision(new DecisionRequest(ctx.Runtime.NewDecisionId(), player, DecisionKind.ChooseCard,
            prompt, options, giveUp, giveUp,
            kind == "card" ? DiscardEffect.KeyFor(ctx) : SacrificeEffect.KeyFor(ctx))
        {
            MoveToZone = kind == "card" ? ZoneId.Of(ZoneKind.Graveyard, player) : null,
        });
    }
}
