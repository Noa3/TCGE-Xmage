// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Explicit one- or two-card additional casting costs, separate from targets and resolution.</summary>
internal static class MagicCastingDiscardCosts
{
    internal static bool Knows(string name) => AdditionalDiscardTreasureRecipe.Knows(name) || AdditionalDiscardDrawRecipe.Knows(name);
    internal static bool Supports(CardDefinition definition, ActivatedAbility ability) =>
        AdditionalDiscardTreasureRecipe.Supports(definition, ability) || AdditionalDiscardDrawRecipe.Supports(definition, ability);

    internal static string? Error(MatchState state, PlayerId payer, CardInstanceId source, ICardAbility? ability,
        IReadOnlyList<CardInstanceId>? chosen)
    {
        if (chosen is null) return "Casting cost selections cannot be null.";
        var costs = ability?.Costs.OfType<DiscardCost>().ToArray() ?? [];
        if (costs.Length == 0) return chosen.Count == 0 ? null : "This spell has no additional discard cost.";
        if (ability is not ActivatedAbility { IsManaAbility: false } || costs is not [DiscardCost { Count: 1 or 2 } discard])
            return "This additional discard casting cost is not supported.";
        if (chosen.Count != discard.Count || chosen.Contains(source) || chosen.Distinct().Count() != chosen.Count)
            return "Choose the exact required number of distinct other cards to discard as a casting cost.";
        foreach (var id in chosen)
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone != ZoneId.Of(ZoneKind.Hand, payer) || card.Controller != payer)
                return "Every additional discard cost card must be in your hand.";
        }
        return null;
    }
    internal static IEnumerable<PlayCardAction> Choices(MatchState state, ICardAbility? ability, PlayCardAction action)
    {
        var costs = ability?.Costs.OfType<DiscardCost>().ToArray() ?? [];
        if (costs.Length == 0) { yield return action; yield break; }
        if (ability is not ActivatedAbility { IsManaAbility: false } || costs is not [DiscardCost { Count: 1 or 2 } discard]) yield break;
        var cards = state.Cards.InZone(ZoneId.Of(ZoneKind.Hand, action.Player))
            .Where(card => card.Id != action.Card && card.Controller == action.Player).Select(card => card.Id).ToArray();
        for (var first = 0; first < cards.Length; first++)
            if (discard.Count == 1) yield return action with { ChosenCostCards = new[] { cards[first] } };
            else for (var second = first + 1; second < cards.Length; second++)
                yield return action with { ChosenCostCards = new[] { cards[first], cards[second] } };
    }
    internal static void Pay(MatchState state, IReadOnlyList<CardInstanceId> discards, IEffectRuntime runtime)
    {
        foreach (var id in discards)
        {
            var card = state.Cards.Get(id); runtime.MoveCard(id, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
            runtime.Log("A card was discarded as an additional casting cost.");
        }
    }
}

public sealed partial class MagicRules
{
    private static IReadOnlyList<CardInstanceId> CastingDiscards(UnpaidSpellCost spell) => spell.DiscardCard is not { } first ? []
        : spell.SecondDiscardCard is { } second ? [first, second, .. spell.FurtherCostCards] : [first];

    private string? SpellDiscardPaymentError(MatchState state, UnpaidSpellCost spell)
    {
        if (spell.DiscardUnavailable) return "The selected additional cost card left its original hand object; cancel this cast and choose again.";
        var source = state.Cards.TryGet(spell.Card);
        if (source is null) return spell.DiscardCard is null && spell.SecondDiscardCard is null ? null : "The additional casting cost lost its source spell.";
        // The cost cards were checked as the cast was announced; they must still pay as the cast is paid (CR 601.2h).
        if (OwnCardCostChoice(state, spell.Card) is { } own)
            return Escape.IsChosen(own) ? EscapeExileError(state, spell)
                : JumpStart.IsChosen(own) ? JumpStart.DiscardError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : Retrace.IsChosen(own) ? Retrace.DiscardError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : ConflagrateRecipe.IsChosen(own) ? ConflagrateRecipe.DiscardError(state, spell.Payer, spell.Card, own, CastingDiscards(spell))
                : Casualty.IsChosen(own) ? CasualtyError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : Conspire.IsChosen(own) ? ConspireError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : Teamwork.IsChosen(own) ? TeamworkError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : DiscardOrPay.IsDiscardChosen(own) ? DiscardOrPayError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : CastSacrifice.IsSacrificeChosen(own) ? CastSacrificeError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : CastSacrifice.IsDiscardChosen(own) ? CastDiscardError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : CastReturn.IsChosen(own) ? CastReturnError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : CastTapOrPay.IsTapChosen(own) ? CastTapError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : CastTapOrPay.IsBlightChosen(own) ? CastBlightError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : CastTapOrPay.IsPayChosen(own) ? null
                : RevealCastCost.IsChosen(own) ? RevealCostError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : Flare.IsChosen(own) ? FlareError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : FoilCast.IsChosen(own) ? FoilError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : CastSacrifice.IsPayChosen(own) ? null
                : Sneak.IsChosen(own) ? SneakError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : Emerge.CreatureIn(own) is not null ? EmergeError(state, spell.Payer, spell.Card, own, CastingDiscards(spell))
                : WebSlinging.IsChosen(own) ? WebSlingingError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : BorderpostAltCost.IsChosen(own) ? BorderpostError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : ExileCastCost.IsChosen(own) ? ExileCostError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : GiftCost.IsChosen(own) ? GiftCostError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : Kicker.IsKicked(own) && ViciousOffering.Of(state.Cards.GetDefinition(spell.Card)) ? ViciousKickerError(state, spell.Payer, spell.Card, CastingDiscards(spell))
                : Bargain.IsChosen(own) ? BargainError(state, spell.Payer, spell.Card, CastingDiscards(spell)) : null;
        return MagicCastingDiscardCosts.Error(state, spell.Payer, spell.Card, _pool.SpellEntryOf(source.DefinitionId),
            CastingDiscards(spell));
    }

    // Escape's exile is paid with the other costs: the named cards (or, with none named, the first N others) must still be
    // in the graveyard; a payment that cannot exile them is refused, never paid without them.
    private static string? EscapeExileError(MatchState state, UnpaidSpellCost spell) =>
        Escape.CostOf(state.Cards.GetDefinition(spell.Card)) is { } escape
        && Escape.Exiled(state, spell.Payer, spell.Card, escape.Exile, CastingDiscards(spell)) is null
            ? "An escape cast needs enough other graveyard cards to exile and no other modes." : null;

    private void InvalidateCastingDiscardCosts(CardInstanceId card, ZoneId from)
    {
        if (from.Kind != ZoneKind.Hand || _unpaidSpells.Count == 0) return;
        foreach (var (question, spell) in _unpaidSpells.ToArray())
            if ((spell.DiscardCard == card || spell.SecondDiscardCard == card) && from == ZoneId.Of(ZoneKind.Hand, spell.Payer))
                _unpaidSpells[question] = spell with { DiscardUnavailable = true };
    }
}
