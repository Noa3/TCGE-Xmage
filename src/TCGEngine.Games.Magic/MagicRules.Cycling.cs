// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>Cycling is the one ability a player activates from the hand; it needs priority, the mana, and the card in their own hand.</summary>
    private ActionResult ValidateCyclingFromHand(MatchState state, ActivateAbilityAction action, CardInstance card)
    {
        var def = state.Cards.GetDefinition(card.Id);
        var ability = _pool.GetActivatedAbilities(def).FirstOrDefault(candidate => candidate.Id == action.AbilityId);
        if (ability is not null && GraveyardActivations.IsHandAbility(ability))
        {
            if (card.Owner != action.Player || card.Zone != ZoneId.Of(ZoneKind.Hand, action.Player))
                return ActionResult.Rejected("You can only activate this from your own hand.");
            if (!GraveyardActivations.ModesFit(ability, action.ChosenModes)
                || action.ChosenCostCards is not { Count: 0 } && !ability.Costs.OfType<SelectedCardsCost>().Any())
                return ActionResult.Rejected("This hand ability has no modes or selected costs.");
            return ValidateActivationCostsAndTargets(state, action, card, def, ability);
        }
        if (ability is null || !CyclingRecipe.Supports(def, ability))
            return ActionResult.Rejected("Only Cycling can be activated from the hand.");
        if (card.Owner != action.Player || card.Controller != action.Player)
            return ActionResult.Rejected("You can only cycle a card from your own hand.");
        // "Cycling {X}{2}{W}": the announced X rides in the activation's choices (x:N), nothing else may.
        var modesOk = ability.Costs.OfType<XManaCost>().Any()
            ? action.ChosenModes.Count == 1 && XCostActivation.TryRead(action.ChosenModes, out _)
            : action.ChosenModes.Count == 0;
        if (!modesOk || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 })
            return ActionResult.Rejected("Cycling has no targets or choices.");
        return ValidateActivationCostsAndTargets(state, action, card, def, ability);
    }

    private IEnumerable<LegalAction> GetCyclingActions(MatchState state, PlayerId player)
    {
        if (state.Player(player).HasLost) yield break;
        foreach (var card in state.Cards.InZone(ZoneId.Of(ZoneKind.Hand, player)).ToList())
        {
            var def = state.Cards.GetDefinition(card.Id);
            foreach (var ability in _pool.GetActivatedAbilities(def).Where(candidate => CyclingRecipe.Supports(def, candidate)))
            {
                var action = new ActivateAbilityAction { Player = player, Card = card.Id, AbilityId = ability.Id };
                foreach (var expanded in XCostActivation.Expand(state, ability, action))
                    if (Validate(state, expanded).Accepted) yield return new LegalAction(expanded, ability.Text, def.Name);
            }
            foreach (var ability in _pool.GetActivatedAbilities(def).Where(GraveyardActivations.IsHandAbility))
                foreach (var offer in OtherZoneAbilityOffers(state, player, card, ability)) yield return offer;
        }
    }
}
