// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If an effect causes you to discard a card, discard it, but you may put it on top of your
/// library instead of into your graveyard." (Library of Leng): after a discard decision
/// completes, each discarded card's owner chooses per card to put it on top of their library
/// instead (MagicRules.OfferLibraryOfLengPutBack). Direct DiscardCardsTogether discards
/// (random/mass) are not offered the replacement (documented deviation).
/// </summary>
internal static class LibraryOfLengStatics
{
    internal const string Line = "If an effect causes you to discard a card, discard it, but you may put it on top of your library instead of into your graveyard.";
    internal const string Prefix = "magic.library-of-leng:";
    internal const string PutBackId = "put-back";

    internal static bool IsLine(string line) => line.Trim() == Line;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(IsLine);

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$').Where(field => field.Trim().Length > 0).ToArray() is var fields && fields.Length == 2
        && IsLine(fields[1]) && fields[0].Trim() == "You have no maximum hand size."
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText
        && pool.GetAbilities(definition).Count == 0;

    internal static bool Prints(MatchState state, CardInstance card) =>
        !card.IsFaceDown && state.Cards.GetDefinition(card.Id).OracleText is var text
        && text.Split('$').Any(field => IsLine(field));

    internal static bool ActiveFor(MatchState state, PlayerId player) =>
        state.Battlefields.Any(card => card.Controller == player && Prints(state, card));

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static string KeyFor(CardInstanceId card) =>
        FormattableString.Invariant($"{Prefix}{card.Value}");

    internal static string PromptFor(MatchState state, CardInstanceId card) =>
        $"Put {state.Cards.GetDefinition(card).Name} on top of your library instead of your graveyard?";
}

public sealed partial class MagicRules
{
    private void OfferLibraryOfLengPutBack(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        if (!LibraryOfLengStatics.ActiveFor(state, request.Player)) return;
        foreach (var optionId in answer.SelectedOptionIds.Distinct(StringComparer.Ordinal))
        {
            if (request.Options.SingleOrDefault(option => option.Id == optionId)?.Card is not { } id) continue;
            if (state.Cards.TryGet(id) is not { } card || card.Owner != request.Player
                || card.Zone != ZoneId.Of(ZoneKind.Graveyard, request.Player)) continue;
            runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), request.Player, DecisionKind.ChooseOne,
                LibraryOfLengStatics.PromptFor(state, id),
                [new DecisionOption(LibraryOfLengStatics.PutBackId, "Put it on top of your library"),
                 new DecisionOption(DecisionOptions.Decline, "Leave it in your graveyard")],
                1, 1, LibraryOfLengStatics.KeyFor(id)));
        }
    }

    private DecisionValidation ApplyLibraryOfLengChoice(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var cardText = request.AbilityId!.Substring(LibraryOfLengStatics.Prefix.Length);
        if (!long.TryParse(cardText, NumberStyles.None, CultureInfo.InvariantCulture, out var cardId))
            return DecisionValidation.Fail("That put-back choice is no longer available.");
        var card = new CardInstanceId(cardId);
        if (state.Cards.TryGet(card) is not { } held)
            return DecisionValidation.Fail("That put-back choice is no longer available.");
        if (request.AbilityId != LibraryOfLengStatics.KeyFor(card)
            || request.Kind != DecisionKind.ChooseOne || request.Prompt != LibraryOfLengStatics.PromptFor(state, card)
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Options.Count != 2 || request.Options[0].Id != LibraryOfLengStatics.PutBackId
            || request.Options[1].Id != DecisionOptions.Decline
            || !LibraryOfLengStatics.ActiveFor(state, request.Player)
            || held.Owner != request.Player
            || held.Zone != ZoneId.Of(ZoneKind.Graveyard, request.Player))
            return DecisionValidation.Fail("That put-back choice is no longer available.");
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (answer.SelectedOptionIds is [LibraryOfLengStatics.PutBackId])
        {
            runtime.MoveCardToLibraryTop(card, request.Player);
            runtime.Log($"{state.Cards.GetDefinition(card).Name} is put on top of the library instead of the graveyard.");
        }
        return DecisionValidation.Ok;
    }
}
