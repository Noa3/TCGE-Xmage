// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Binds an already milled public two-card group to its resolving self-mill/draw spell.</summary>
internal static class SelfMillTwoRequest
{
    public static string KeyFor(AbilityResolution resolution) => $"magic.self-mill-two:{resolution.Id.Value}";
    public static bool IsMill(DecisionRequest request) => request.AbilityId?.StartsWith("magic.self-mill-two:", StringComparison.Ordinal) == true;

    public static StackEntry? EntryFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Kind: StackItemKind.Spell, Countered: false }
            && entry.Controller == request.Player && request.AbilityId == KeyFor(entry.Resolution)
            && state.TryGetPlayer(request.Player, out var player) && !player.HasLost
            && entry.Resolution.Ability.Effects is [SelfMillTwoEffect, DrawCardsEffect { Count: 1, Who: null }]
            && entry.Resolution.Ability.Targets.Count == 0 && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0
            && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } ? entry : null;
    }

    public static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (!IsMill(request) || EntryFor(state, request) is null || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Options is not [{ Id: "first-top", Enabled: true, Card: { } first },
                { Id: "second-top", Enabled: true, Card: { } second }]
            || first == second || request.Options.Any(option => option.Amount != 0 || option.Group is not null))
            return DecisionValidation.Fail("The resolving mill order choice is no longer available.");
        var graveyard = state.Zone(ZoneId.Of(ZoneKind.Graveyard, request.Player));
        var cards = new[] { first, second };
        return graveyard.Order.Take(2).ToHashSet().SetEquals(cards)
            && cards.All(id => state.Cards.TryGet(id) is { } card && card.Owner == request.Player && card.Zone == graveyard.Id)
            ? DecisionValidation.Ok : DecisionValidation.Fail("The milled graveyard group is no longer available.");
    }

    public static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        var cards = request.Options.Select(option => option.Card!.Value).ToArray();
        var top = answer.SelectedOptionIds[0] == "first-top" ? cards : cards.Reverse().ToArray();
        var graveyard = state.Zone(ZoneId.Of(ZoneKind.Graveyard, request.Player));
        // Same-zone order only: never emit a second movement or reveal a still-hidden library card.
        graveyard.Reorder(top.Concat(graveyard.Order.Where(id => !cards.Contains(id))).ToArray());
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
