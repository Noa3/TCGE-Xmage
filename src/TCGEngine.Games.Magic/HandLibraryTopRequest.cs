// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Two private, snapshot-safe stages of a terminal hand-to-library instruction.</summary>
internal static partial class HandLibraryTopRequest
{
    private const string Prefix = "magic.hand-library-top:";

    public static string KeyFor(AbilityResolution resolution, PlayerId? sourceOwner = null, long? sourceVersion = null) =>
        Prefix + resolution.Id.Value.ToString(CultureInfo.InvariantCulture)
        + (sourceOwner is { } owner ? ":owner:" + owner.Value.ToString(CultureInfo.InvariantCulture) : string.Empty)
        + (sourceVersion is { } version ? ":source:" + version.ToString(CultureInfo.InvariantCulture) : string.Empty);
    public static string OptionId(CardInstanceId card) => "hand-top:" + card.Value.ToString(CultureInfo.InvariantCulture);
    private static string OrderKey(AbilityResolution resolution, IEnumerable<CardInstanceId> cards, PlayerId? sourceOwner = null, long? sourceVersion = null) =>
        KeyFor(resolution, sourceOwner, sourceVersion) + ":order:" + string.Join(",", cards.OrderBy(card => card.Value)
            .Select(card => card.Value.ToString(CultureInfo.InvariantCulture)));

    public static bool IsChoice(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool IsProgram(ICardAbility ability) => ability.Targets.Count == 0
        && ability.Effects is [DrawCardsEffect { Count: 3 or 4, Who: null }, HandLibraryTopEffect];

    public static IReadOnlyList<CardInstanceId> CurrentHand(MatchState state, PlayerId player)
    {
        var hand = ZoneId.Of(ZoneKind.Hand, player);
        return state.Zone(hand).Order.Where(id => state.Cards.TryGet(id) is { IsToken: false } card
            && card.Owner == player && card.Zone == hand).ToArray();
    }

    public static bool IsBoundTo(StackEntry entry, DecisionRequest request)
    {
        var key = BoundKey(entry, request, out var sourceOwner);
        return key is not null && entry.Kind == StackItemKind.Spell && !entry.Countered && IsProgram(entry.Resolution.Ability)
        && entry.Controller == request.Player && entry.Resolution.Controller == request.Player
        && entry.Resolution.Source == entry.SourceCard
        && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0
        && entry.Resolution.PlayerTargets.Count == 0 && entry.Resolution.ChosenModes.Count == 0
        && (request.AbilityId == key
            || (request.Options.Count == 2 && request.Options.All(option => option.Card is not null)
                && request.AbilityId == OrderKey(entry.Resolution, request.Options.Select(option => option.Card!.Value), sourceOwner, SourceVersion(entry, request)))
            || sourceOwner is not null && TryReadPlacement(request, key, out _));
    }

    public static bool IsCapturedContinuation(StackEntry entry, DecisionRequest request) =>
        IsBoundTo(entry, request) && BoundKey(entry, request, out var owner) is not null && owner is not null;

    public static StackEntry? EntryFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        if (entry is null || !IsBoundTo(entry, request)
            || !state.TryGetPlayer(request.Player, out var player) || player.HasLost) return null;
        BoundKey(entry, request, out var sourceOwner);
        var source = state.Cards.TryGet(entry.SourceCard);
        return source is { Zone.Kind: ZoneKind.Stack } && (sourceOwner is null || source.Owner == sourceOwner)
            || source is null && sourceOwner is { } owner && state.TryGetPlayer(owner, out var physicalOwner)
                && physicalOwner.HasLost ? entry : null;
    }

    public static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer,
        Func<CardInstanceId, bool>? isCommander = null, Func<CardInstanceId, long>? moveVersion = null,
        Func<CardInstanceId, long>? sourceIncarnation = null)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var entry = EntryFor(state, request);
        if (entry is not null && isCommander is not null && !IsCapturedContinuation(entry, request))
            return DecisionValidation.Fail("This Commander hand-to-library choice lacks its captured physical source owner.");
        if (entry is not null && sourceIncarnation is not null
            && SourceVersion(entry, request) != sourceIncarnation(entry.SourceCard))
            return DecisionValidation.Fail("The original hand-to-library spell source incarnation is no longer available.");
        if (entry is not null && TryReadPlacement(request, BoundKey(entry, request, out _)!, out var placement))
            return ValidatePlacement(state, request, placement!, isCommander, moveVersion);
        if (entry is null || request.MoveToZone is not null || request.TapOnArrival
            || request.Options.Any(option => !option.Enabled || option.Card is null
                || option.Id != OptionId(option.Card.Value))
            || request.Options.Select(option => option.Card).Distinct().Count() != request.Options.Count)
            return DecisionValidation.Fail("The hand-to-library choice is no longer bound to its resolving spell.");
        var hand = CurrentHand(state, request.Player);
        if (request.AbilityId == BoundKey(entry, request, out _))
        {
            var count = Math.Min(2, hand.Count);
            if (count == 0 || request.Kind != DecisionKind.ChooseCard || request.RequiresOrdering
                || request.MinSelections != count || request.MaxSelections != count
                || !request.Options.Select(option => option.Card!.Value).SequenceEqual(hand))
                return DecisionValidation.Fail("The offered hand selection no longer matches the player's hand.");
        }
        else if (request.Kind != DecisionKind.OrderCards || !request.RequiresOrdering
            || request.MinSelections != 2 || request.MaxSelections != 2 || request.Options.Count != 2
            || request.Options.Any(option => !hand.Contains(option.Card!.Value)))
            return DecisionValidation.Fail("The selected cards are no longer available to order on top of the library.");
        return DecisionValidation.Ok;
    }

    public static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime,
        Func<CardInstanceId, bool>? isCommander = null, Func<CardInstanceId, long>? moveVersion = null,
        Func<CardInstanceId, long>? sourceIncarnation = null)
    {
        var validation = Validate(state, request, answer, isCommander, moveVersion, sourceIncarnation);
        if (!validation.Success) return validation;
        var entry = EntryFor(state, request)!;
        var key = BoundKey(entry, request, out var sourceOwner)!;
        if (TryReadPlacement(request, key, out var placement))
            return ApplyPlacement(state, request, answer, runtime, key, placement!);
        var cards = answer.SelectedOptionIds.Select(id => request.Options.Single(option => option.Id == id).Card!.Value).ToArray();
        if (request.Kind == DecisionKind.ChooseCard && cards.Length == 2)
        {
            // Selection is not movement. The next question orders exactly this selected subset,
            // rather than weakening Core's rule that every ordering option must be included.
            state.RemovePendingDecision(request.Id);
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), request.Player,
                DecisionKind.OrderCards, "Order the selected hand cards on top of your library (first card drawn next).",
                cards.OrderBy(card => card.Value).Select(id =>
                    new DecisionOption(OptionId(id), state.Cards.GetDefinition(id).Name, id)).ToArray(),
                2, 2, OrderKey(entry.Resolution, cards, sourceOwner, SourceVersion(entry, request))) { RequiresOrdering = true });
            return DecisionValidation.Ok;
        }
        if (sourceOwner is not null && isCommander is not null && moveVersion is not null)
        {
            var mask = cards.Select((card, index) => isCommander(card) ? 1 << index : 0).Aggregate(0, (left, right) => left | right);
            if (mask != 0)
            {
                var frame = new Placement(cards, cards.Select(moveVersion).ToArray(), mask, 0, 0);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                OfferPlacement(state, request.Player, runtime, key, frame);
                return DecisionValidation.Ok;
            }
        }
        // Validate every physical card first. Inserting in reverse makes the received first card
        // the next draw, preserves the rest of the library and emits no discard event.
        foreach (var card in cards.Reverse()) runtime.MoveCardToLibraryTop(card, request.Player);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
