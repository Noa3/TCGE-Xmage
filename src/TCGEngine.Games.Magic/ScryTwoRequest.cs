// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Validates the whole current look-set before applying its grouped library placement.</summary>
internal static class ScryTwoRequest
{
    private static readonly string[] Positions = ["keep-12", "keep-21", "split-12", "split-21", "bottom-12", "bottom-21"];
    public static string KeyFor(AbilityResolution resolution) => $"magic.scry-two:{resolution.Id.Value}";
    public static bool IsScry(DecisionRequest request) => request.AbilityId?.StartsWith("magic.scry-two:", StringComparison.Ordinal) == true;

    public static bool IsDrawTwoLifeLossProgram(ICardAbility ability) => ability.Effects is
        [ScryTwoEffect, DrawCardsEffect { Count: 2, Who: null }, ChangeLifeEffect { Amount: -2, Who: null }];

    // Only these bounded immutable programs encode a snapshot-safe continuation.
    public static int InstructionIndex(ICardAbility ability) => ability.Effects switch
    {
        _ when SpellRestrictionRecipe.CounterScryCount(ability) == 2 => 1,
        [ScryTwoEffect, DrawCardsEffect { Count: 1, Who: null }] => 0,
        [DrawCardsEffect { Count: 1, Who: null }, ScryTwoEffect] => 1,
        _ when IsDrawTwoLifeLossProgram(ability) => 0,
        _ => -1,
    };

    public static StackEntry? EntryFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Kind: StackItemKind.Spell, Countered: false }
            && entry.Controller == request.Player && request.AbilityId == KeyFor(entry.Resolution)
            && state.TryGetPlayer(request.Player, out var player) && !player.HasLost
            && InstructionIndex(entry.Resolution.Ability) >= 0
            && (SpellRestrictionRecipe.CounterScryCount(entry.Resolution.Ability) == 2
                ? ScryOneRequest.IsCounterScryContinuation(state, entry, request)
                : entry.Resolution.Ability.Targets.Count == 0 && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0)
            && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack }
            ? entry : null;
    }

    private static CardInstanceId[]? CurrentLook(MatchState state, DecisionRequest request)
    {
        if (EntryFor(state, request) is null || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Options.Any(option => !option.Enabled || option.Amount != 0 || option.Group is not null)) return null;
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, request.Player));
        var cards = library.Order.Take(2).ToArray();
        if (cards.Length == 1)
        {
            if (request.Options is not [{ Id: "top" }, { Id: "bottom" }]
                || request.Options.Any(option => option.Card != cards[0])) return null;
        }
        else if (cards.Length == 2)
        {
            if (!Positions.SequenceEqual(request.Options.Select(option => option.Id), StringComparer.Ordinal)
                || request.Options.Where((option, index) => option.Card != cards[index % 2]).Any()) return null;
        }
        else return null;
        return cards.Distinct().Count() == cards.Length && cards.All(id => state.Cards.TryGet(id) is { } card
            && card.Owner == request.Player && card.Zone == library.Id) ? cards : null;
    }

    public static bool OffersCurrentCard(MatchState state, DecisionRequest request, CardInstanceId card) =>
        CurrentLook(state, request)?.Contains(card) == true;

    public static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        return IsScry(request) && CurrentLook(state, request) is not null
            ? DecisionValidation.Ok : DecisionValidation.Fail("The resolving scry choice or its looked-at cards are no longer available.");
    }

    public static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        var cards = CurrentLook(state, request)!;
        var chosen = answer.SelectedOptionIds[0];
        CardInstanceId[] top, bottom;
        if (cards.Length == 1)
        {
            top = chosen == "top" ? cards : [];
            bottom = chosen == "bottom" ? cards : [];
        }
        else
        {
            (top, bottom) = chosen switch
            {
                "keep-12" => (cards, Array.Empty<CardInstanceId>()),
                "keep-21" => (new[] { cards[1], cards[0] }, Array.Empty<CardInstanceId>()),
                "split-12" => (new[] { cards[0] }, new[] { cards[1] }),
                "split-21" => (new[] { cards[1] }, new[] { cards[0] }),
                "bottom-12" => (Array.Empty<CardInstanceId>(), cards),
                "bottom-21" => (Array.Empty<CardInstanceId>(), new[] { cards[1], cards[0] }),
                _ => throw new InvalidOperationException("An unvalidated scry position reached application."),
            };
        }
        runtime.ReorderLibraryPrefix(request.Player, cards, top, bottom);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
