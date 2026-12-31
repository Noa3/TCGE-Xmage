// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>All bounded hand and remainder placement permutations, bound to the current live looked-at prefix.</summary>
internal static class LibraryPickBottomRequest
{
    private const string BottomPrefix = "magic.library-pick-bottom:";
    internal const string GraveyardPrefix = "magic.library-pick-graveyard:";
    public static string KeyFor(AbilityResolution resolution) =>
        (resolution.Ability.Effects is [LibraryPickBottomEffect { PutRestInGraveyard: true }] ? GraveyardPrefix : BottomPrefix) + resolution.Id.Value;
    public static bool IsPick(DecisionRequest request) => request.AbilityId is { } key
        && (key.StartsWith(BottomPrefix, StringComparison.Ordinal) || key.StartsWith(GraveyardPrefix, StringComparison.Ordinal));
    internal static string Prompt(int count, IEnumerable<string> names) =>
        $"Look {count}: " + string.Join("; ", names.Select((name, index) => $"{index + 1} — {name}"));

    internal static bool IsGraveyardContinuation(StackEntry entry, DecisionRequest request) =>
        entry is { Kind: StackItemKind.Spell, Countered: false, Resolution.Ability.Effects: [LibraryPickBottomEffect { PutRestInGraveyard: true }] }
        && entry.Controller == request.Player && entry.Resolution.SuspendedDecision == request.Id
        && request.AbilityId == KeyFor(entry.Resolution);

    public static StackEntry? EntryFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Kind: StackItemKind.Spell, Countered: false }
            && entry.Controller == request.Player && request.AbilityId == KeyFor(entry.Resolution)
            && state.TryGetPlayer(request.Player, out var player) && !player.HasLost
            && entry.Resolution.Ability.Effects is [LibraryPickBottomEffect effect]
            && (!effect.PutRestInGraveyard || IsGraveyardContinuation(entry, request) && entry.Resolution.PlayerTargets.Count == 0)
            && entry.Resolution.Ability.Targets.Count == 0 && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0
            // A copy of the spell (CR 707.10) has no card; it is on the stack as long as its entry is.
            && (entry.SourceCard == CardInstanceId.None || state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack }) ? entry : null;
    }
    private static IEnumerable<int[]> Permutations(int[] values)
    {
        if (values.Length == 0) { yield return []; yield break; }
        foreach (var first in values)
            foreach (var rest in Permutations(values.Where(value => value != first).ToArray()))
                yield return new[] { first }.Concat(rest).ToArray();
    }
    public static DecisionOption[] OptionsFor(CardInstanceId[] cards, bool putRestInGraveyard) =>
        Permutations(Enumerable.Range(1, cards.Length).ToArray()).Select(order => new DecisionOption(
            $"hand-{order[0]}-{(putRestInGraveyard ? "graveyard" : "bottom")}-{string.Concat(order.Skip(1))}",
            $"Take card {order[0]}; put {string.Join(", ", order.Skip(1))} {(putRestInGraveyard ? "into graveyard" : "on bottom")} (top to bottom)",
            cards[order[0] - 1])).ToArray();

    private static CardInstanceId[]? CurrentLook(MatchState state, DecisionRequest request)
    {
        var entry = EntryFor(state, request);
        if (entry is null || request.Kind != DecisionKind.ChooseOne || request.MinSelections != 1 || request.MaxSelections != 1
            || request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival) return null;
        var effect = (LibraryPickBottomEffect)entry.Resolution.Ability.Effects[0];
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, request.Player));
        var cards = library.Order.Take(effect.LookCount).ToArray();
        if (cards.Length < 2 || cards.Distinct().Count() != cards.Length
            || !cards.All(id => state.Cards.TryGet(id) is { } card && card.Owner == request.Player && card.Zone == library.Id
                && (!effect.PutRestInGraveyard || !card.IsToken))) return null;
        return OptionsFor(cards, effect.PutRestInGraveyard).SequenceEqual(request.Options) ? cards : null;
    }
    public static bool OffersCurrentCard(MatchState state, DecisionRequest request, CardInstanceId card) => CurrentLook(state, request)?.Contains(card) == true;
    public static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        return IsPick(request) && CurrentLook(state, request) is not null ? DecisionValidation.Ok
            : DecisionValidation.Fail("The resolving library choice or looked-at cards are no longer available.");
    }
    public static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        var cards = CurrentLook(state, request)!;
        var selected = answer.SelectedOptionIds[0];
        var chosen = request.Options.Single(option => option.Id == selected).Card!.Value;
        // Validation pinned the complete option set: the suffix now denotes exactly the unchosen cards in destination order.
        var rest = selected[(selected.LastIndexOf('-') + 1)..].Select(position => cards[position - '1']).ToArray();
        if (EntryFor(state, request)!.Resolution.Ability.Effects is [LibraryPickBottomEffect { PutRestInGraveyard: true }])
            runtime.PutLibraryPrefixIntoHandAndGraveyard(request.Player, chosen, rest);
        else
        {
            runtime.MoveCard(chosen, ZoneId.Of(ZoneKind.Hand, request.Player));
            runtime.ReorderLibraryPrefix(request.Player, cards.Where(card => card != chosen).ToArray(), [], rest);
        }
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
