// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "choose a card at random in your graveyard. If it's a creature card, put it onto the battlefield. Otherwise, put it into
/// your hand." (Deadbridge Chant's upkeep body): one card of the controller's graveyard is chosen at random (the
/// engine's seeded RNG picks it, as for the other random choices); a creature card enters under the
/// controller's control, any other card goes to its owner's hand. An empty graveyard does nothing.
/// </summary>
internal sealed class RandomGraveyardCardEffect : EffectComponent
{
    internal const string Body = "choose a card at random in your graveyard. If it's a creature card, put it onto the battlefield. Otherwise, put it into your hand.";

    public override string Id => "random-graveyard-card:creature-battlefield-else-hand";
    public override string Describe() => "choose a card at random in your graveyard; a creature card enters the battlefield, any other card goes to your hand";

    internal static IReadOnlyList<IEffect>? Read(string body) =>
        body.Trim() == Body || body.Trim() == Body.TrimEnd('.') ? [new RandomGraveyardCardEffect()] : null;

    public override void Resolve(EffectContext context)
    {
        var cards = context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, context.Controller)).Order.ToArray();
        if (cards.Length == 0)
        {
            context.Log("The graveyard is empty.");
            return;
        }
        var chosen = cards[context.Runtime.Rng.NextUnbiasedInt(cards.Length)];
        var definition = context.State.Cards.GetDefinition(chosen);
        if (definition.HasType(MagicCardTypes.Creature))
        {
            context.Runtime.MoveCard(chosen, ZoneId.Battlefield);
            context.Log($"{definition.Name} was chosen at random and enters the battlefield.");
        }
        else
        {
            context.Runtime.MoveCard(chosen, ZoneId.Of(ZoneKind.Hand, context.State.Cards.Get(chosen).Owner));
            context.Log($"{definition.Name} was chosen at random and goes to the hand.");
        }
    }
}
