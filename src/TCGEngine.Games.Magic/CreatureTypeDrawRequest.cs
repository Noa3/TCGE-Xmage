// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The saved flat spell and its authoritative question are the entire bounded continuation.</summary>
internal static class CreatureTypeDrawRequest
{
    private const string Prefix = "magic.creature-type-draw:";
    internal const string Prompt = "Choose a creature type.";
    public static string KeyFor(AbilityResolution resolution) => Prefix + resolution.Id.Value;
    public static bool IsChoice(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    public static DecisionOption[] Options() => CreatureTypes.All.Select(type => new DecisionOption(type, type)).ToArray();

    public static StackEntry? EntryFor(MatchState state, DecisionRequest request) =>
        IsChoice(request) && state.Stack.LastOrDefault() is { Kind: StackItemKind.Spell, Countered: false } entry
        && entry.SourceCard == entry.Resolution.Source && entry.Controller == entry.Resolution.Controller
        && entry.Controller == request.Player && request.AbilityId == KeyFor(entry.Resolution)
        && state.TryGetPlayer(request.Player, out var player) && !player.HasLost
        && entry.Resolution.Ability.Effects is [ChooseCreatureTypeDrawEffect]
        && entry.Resolution.Ability.Targets.Count == 0 && entry.Resolution.Targets.Count == 0
        && entry.Resolution.StackTargets.Count == 0 && entry.Resolution.ChosenModes.Count == 0
        && entry.Resolution.PlayerTargets.Count == 0 && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } ? entry : null;

    public static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (EntryFor(state, request) is null || request.Kind != DecisionKind.ChooseOne || request.Prompt != Prompt
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival || !request.Options.SequenceEqual(Options()))
            return DecisionValidation.Fail("That creature-type draw choice no longer belongs to the resolving spell.");
        return DecisionValidation.Ok;
    }

    public static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
