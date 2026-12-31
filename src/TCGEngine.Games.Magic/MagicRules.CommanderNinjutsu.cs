// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Commander ninjutsu from the command zone (CR 702.49d): "[Cost], Reveal this card from your hand or from the command zone,
/// Return an unblocked attacking creature you control to its owner's hand: Put this card onto the battlefield tapped and
/// attacking." The hand half is an ordinary hand ability (<see cref="GraveyardActivations.IsHandAbility"/>); this partial offers,
/// validates and finds the ability of a card in its owner's command zone.
/// </summary>
/// <remarks>
/// <para>
/// <b>Who activates it.</b> A card in the command zone has no controller, so its owner does (CR 108.4a, 602.2).
/// </para>
/// <para>
/// <b>No commander tax.</b> The tax is an additional cost to cast a commander from the command zone (CR 903.8). Activating
/// commander ninjutsu casts nothing: its price is the printed {cost} and the returned attacker, and the commander's cast count
/// (<c>magic.commander.casts:&lt;card&gt;</c>) neither grows nor is charged (Yuriko, the Tiger's Shadow rulings, 2020-11-10).
/// The card is still its owner's commander on the battlefield (CR 903.3): the designation belongs to the card.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>Whether an activation names a commander ninjutsu ability of a card in a command zone (CR 702.49d).</summary>
    private bool IsCommandZoneNinjutsuActivation(MatchState state, ActivateAbilityAction action) =>
        state.Cards.TryGet(action.Card) is { Zone.Kind: ZoneKind.CommandZone, IsFaceDown: false } card
        && CommandZoneNinjutsuOf(state, card, action.AbilityId) is not null;

    /// <summary>The card's commander ninjutsu ability with this id, or null.</summary>
    private ActivatedAbility? CommandZoneNinjutsuOf(MatchState state, CardInstance card, string abilityId) =>
        state.Cards.TryGetDefinition(card.DefinitionId, out var definition)
            ? _pool.GetActivatedAbilities(definition).FirstOrDefault(ability => ability.Id == abilityId && Ninjutsu.IsCommanderNinjutsu(ability))
            : null;

    private ActionResult ValidateCommandZoneNinjutsu(MatchState state, ActivateAbilityAction action, CardInstance card)
    {
        var definition = state.Cards.GetDefinition(card.Id);
        var ability = CommandZoneNinjutsuOf(state, card, action.AbilityId)!;
        // CR 108.4a / 602.2: the card's owner activates it, from their own command zone.
        if (card.Owner != action.Player || card.Zone != ZoneId.Of(ZoneKind.CommandZone, action.Player))
            return ActionResult.Rejected("You can only activate this from your own command zone.");
        if (action.ChosenModes is not { Count: 0 })
            return ActionResult.Rejected("This command zone ability has no modes.");
        return ValidateActivationCostsAndTargets(state, action, card, definition, ability);
    }

    /// <summary>The commander ninjutsu offers of the cards in this player's command zone, one per unblocked attacker it may return.</summary>
    private IEnumerable<LegalAction> GetCommandZoneNinjutsuActions(MatchState state, PlayerId player)
    {
        if (state.Player(player).HasLost || !state.TryGetZone(ZoneId.Of(ZoneKind.CommandZone, player), out var zone))
            yield break;
        foreach (var id in zone.Order.ToList())
        {
            if (state.Cards.TryGet(id) is not { IsFaceDown: false } card || card.Owner != player
                || !state.Cards.TryGetDefinition(card.DefinitionId, out var definition))
                continue;
            foreach (var ability in _pool.GetActivatedAbilities(definition).Where(Ninjutsu.IsCommanderNinjutsu))
                foreach (var offer in OtherZoneAbilityOffers(state, player, card, ability))
                    yield return offer;
        }
    }
}
