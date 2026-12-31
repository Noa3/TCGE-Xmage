// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Applies a search answer: moves the chosen cards out of the library and where the card says
/// (CR 701.7a).
/// </summary>
/// <remarks>
/// <para>
/// A search decision is answered once and the answer is applied immediately, because a search names
/// one outcome: the card leaves the library, and the library was already shuffled when the request
/// was made. There is no "resolve later" step because there is nothing to wait for.
/// </para>
/// <para>
/// The answer is validated against the request's own option list rather than re-derived from the
/// library, so a card id that was not on offer is refused even if a card with that id has since
/// moved. A player who answers a search with a card from their graveyard is not choosing badly,
/// they are being told they are wrong.
/// </para>
/// </remarks>
public static class SearchRequest
{
    /// <summary>Prefix that marks a decision as belonging to a search.</summary>
    public const string Prefix = "search:";

    /// <summary>Prefix that marks a decision as a creature-type choice.</summary>
    public const string CreatureTypePrefix = "creature-type:";

    /// <summary>The key a search writes into the request, tying the answer back to the effect.</summary>
    public static string SearchKey(AbilityResolution resolution) => Prefix + resolution.Id.Value;

    /// <summary>Whether a request came from a search, rather than from any other decision.</summary>
    public static bool IsSearch(DecisionRequest request) =>
        request.AbilityId is not null && request.AbilityId.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>Whether a request asked for a creature type, and on which permanent.</summary>
    public static bool IsCreatureTypeChoice(DecisionRequest request, out CardInstanceId permanent)
    {
        permanent = CardInstanceId.None;

        if (request.AbilityId is null
            || !request.AbilityId.StartsWith(CreatureTypePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        return long.TryParse(request.AbilityId[CreatureTypePrefix.Length..], out var value)
            && (permanent = new CardInstanceId(value)) is var _ && permanent.IsValid;
    }

    /// <summary>
    /// Applies the answer, or returns the reason it was refused. Never throws: an answer is input
    /// from a client, and a bad one is a rejection rather than a crash.
    /// </summary>
    public static DecisionValidation Apply(
        MatchState state,
        DecisionRequest request,
        DecisionAnswer answer,
        IEffectRuntime runtime)
    {
        var general = DecisionValidator.Validate(request, answer);

        if (!general.Success)
            return general;

        // A creature-type choice is not a search and has no zone to move a card to: the answer is the
        // chosen word, recorded on the permanent that asked. Same routing, different outcome - which
        // is the point of routing by what asked rather than by what was chosen.
        if (IsCreatureTypeChoice(request, out var permanent))
        {
            var choice = answer.SelectedOptionIds.SingleOrDefault() ?? string.Empty;
            var offered = request.Options.Any(o => string.Equals(o.Id, choice, StringComparison.Ordinal));

            if (!offered)
                return DecisionValidation.Fail($"'{choice}' is not a creature type this decision offers.");

            // The permanent may have left the battlefield while the question was open - a removal
            // spell resolved in the same window. Recording the choice on a card that is gone would
            // put a rule on a card nobody can see, so the answer is refused instead.
            if (state.Cards.TryGet(permanent) is not { Zone.Kind: ZoneKind.Battlefield })
                return DecisionValidation.Fail("That permanent has left the battlefield.");

            CreatureTypeChoice.Choose(state, permanent, choice);
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            return DecisionValidation.Ok;
        }

        var offer = request.Options.ToDictionary(o => o.Id, StringComparer.Ordinal);

        foreach (var chosen in answer.SelectedOptionIds)
        {
            if (!offer.TryGetValue(chosen, out var option))
                return DecisionValidation.Fail($"Option {chosen} was not on offer for this search.");

            if (option.Card is not { } card)
                return DecisionValidation.Fail("A search option without a card is a server bug.");

            var instance = state.Cards.Get(card);
            var library = ZoneId.Of(ZoneKind.Library, request.Player);

            // The card may have left the library since the request was made - a concurrent fetch, a
            // resolved effect. Acting on it anyway would move a card out of wherever it now is.
            if (instance.Zone != library)
                return DecisionValidation.Fail("That card is no longer in the library.");

            var to = request.MoveToZone
                ?? throw new InvalidOperationException("A search request has no destination zone.");

            runtime.MoveCard(card, to);

            // "Put that card onto the battlefield tapped" is one outcome, not a follow-up the player
            // has to be asked about. A fetched land that arrives untapped is a different card.
            if (request.TapOnArrival)
                runtime.Tap(card);
        }

        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }

}
