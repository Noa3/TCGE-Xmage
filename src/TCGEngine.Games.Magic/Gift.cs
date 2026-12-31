// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Gift a card" (Bloomburrow): an optional additional cost - put a card from your hand onto the
/// battlefield face down as a 2/2 creature (the morph face-down object). Announced with the cast
/// (magic.gift mode, the gifted card as a chosen cost card, put face down when the cost is paid
/// in MagicRules.PayCastingCardCosts); the spell card is tagged gift-promised for its
/// "If the gift was promised" instructions. The plain cast is always legal (the gift is optional).
/// </summary>
internal static class GiftCost
{
    internal const string Choice = "magic.gift";
    internal const string Tag = "magic.gift-promised";

    internal static bool IsLine(string line) => line.Trim() == "Gift a card";

    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        choices is not null && choices.Contains(Choice);

    /// <summary>Whether this hand card can be gifted (any other card in your hand).</summary>
    internal static bool IsEligible(MatchState state, PlayerId player, CardInstanceId source, CardInstanceId id) =>
        id != source && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand } card && card.Controller == player;
}

public sealed partial class MagicRules
{
    private string? GiftCostError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen) =>
        chosen.Count == 1 && GiftCost.IsEligible(state, player, source, chosen[0])
            ? null : "Gift a card from your hand as the additional cost.";

    // Gifted variants of one enumerated cast, per giftable hand card (called beside the plain,
    // sacrifice and return variants in both offer branches: the promised target count differs
    // from the plain one, so the variants must be generated per combination, not wrapped).
    private IEnumerable<LegalAction> GiftCastOffers(MatchState state, PlayCardAction play)
    {
        var definition = state.Cards.GetDefinition(play.Card);
        if (!GiftCost.Has(definition)) yield break;
        foreach (var giftCard in state.Zone(ZoneId.Of(ZoneKind.Hand, play.Player)).Order
                     .Where(candidate => GiftCost.IsEligible(state, play.Player, play.Card, candidate)))
        {
            var gifted = play with { ChosenModes = [.. play.ChosenModes, GiftCost.Choice], ChosenCostCards = [giftCard] };
            if (Validate(state, gifted).Accepted)
                yield return new LegalAction(gifted, $"Cast {definition.Name} (gift)", definition.Name);
        }
    }
}
