// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Explicit single-card discard costs for targetless mana and registered non-mana activations.</summary>
internal static class MagicDiscardCosts
{
    private static bool Supports(MatchState state, CardInstanceId source, ActivatedAbility ability, DiscardCost[] costs) =>
        costs is [{ Count: 1 }] && (!ability.IsManaAbility || ability.Targets.Count == 0) && (ability.IsManaAbility
            || (state.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false }
                || state.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Graveyard } && GraveyardActivations.IsGraveyardAbility(ability))
                && (PublicDiscardActivationRecipe.Supports(state.Cards.GetDefinition(source), ability)
                    || MagicActivationCardCosts.IsGenericReadActivation(state.Cards.GetDefinition(source), ability)));

    internal static string? Error(MatchState state, PlayerId player, CardInstanceId source, ActivatedAbility ability,
        IReadOnlyList<CardInstanceId>? chosen)
    {
        if (chosen is null) return "Activation cost selections cannot be null.";
        var costs = ability.Costs.OfType<DiscardCost>().ToArray();
        if (costs.Length == 0)
            return chosen.Count == 0 ? null : "This activation has no discard cost.";
        if (!Supports(state, source, ability, costs))
            return "This activation does not have a supported single-card discard cost.";
        if (chosen.Count != 1) return "Choose exactly one card to discard as an activation cost.";
        var card = state.Cards.TryGet(chosen[0]);
        return card is not null && card.Zone == ZoneId.Of(ZoneKind.Hand, player) && card.Controller == player
            ? null : "The discard cost requires a card in your hand.";
    }

    internal static IEnumerable<ActivateAbilityAction> Choices(MatchState state, ActivatedAbility ability,
        ActivateAbilityAction action)
    {
        var costs = ability.Costs.OfType<DiscardCost>().ToArray();
        if (costs.Length == 0) { yield return action; yield break; }
        if (!Supports(state, action.Card, ability, costs))
            yield break;
        foreach (var card in state.Cards.InZone(ZoneId.Of(ZoneKind.Hand, action.Player)))
            if (card.Controller == action.Player)
                yield return action with { ChosenCostCards = new[] { card.Id } };
    }
}
