// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Flat, resolution-bound as-entry continuation after Chaos Warp has already shuffled and revealed.</summary>
internal static class ChosenTypeWarpEntry
{
    private const string Prefix = "magic.chosen-type-warp-entry:";
    internal static bool IsChoice(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    private static string KeyFor(AbilityResolution resolution, CardInstanceId entering) => Prefix + resolution.Id.Value + ":" + entering.Value;
    private static DecisionOption[] Options(CardInstanceId entering) =>
        CreatureTypes.All.Select(type => new DecisionOption(type, type, entering)).ToArray();

    internal static bool Offer(EffectContext context, CardInstance entering)
    {
        if (context.Resolution.Ability.Effects is not [ChaosWarpEffect { Slot: 0 }]
            || !ChosenTypeEntry.HasProgram(context.State.Cards.GetDefinition(entering.Id))) return false;
        context.Runtime.Log($"Chaos Warp: {context.State.Cards.GetDefinition(entering.Id).Name} is revealed.");
        context.Runtime.CreateDecision(new DecisionRequest(context.Runtime.NewDecisionId(), entering.Owner,
            DecisionKind.ChooseOne, ChosenTypeEntry.Prompt, Options(entering.Id),
            minSelections: 1, maxSelections: 1, abilityId: KeyFor(context.Resolution, entering.Id)));
        return true;
    }

    internal static bool IsWaiting(MatchState state, AbilityResolution resolution) => state.PendingDecisions.Any(request =>
        IsChoice(request) && request.Options.FirstOrDefault()?.Card is { } entering && request.AbilityId == KeyFor(resolution, entering));

    internal static StackEntry? EntryFor(MatchState state, DecisionRequest request) =>
        IsChoice(request) && request.Options.FirstOrDefault()?.Card is { } entering
        && state.Stack.LastOrDefault() is { Kind: StackItemKind.Spell, Countered: false } entry
        && entry.Resolution.Ability.Effects is [ChaosWarpEffect { Slot: 0 }]
        && entry.SourceCard == entry.Resolution.Source && entry.Controller == entry.Resolution.Controller
        && state.Cards.TryGet(entry.SourceCard) is { IsFaceDown: false, Zone.Kind: ZoneKind.Stack }
        && request.AbilityId == KeyFor(entry.Resolution, entering)
        && entry.Resolution.Targets.Count == 1 && state.Cards.TryGet(entry.Resolution.Targets[0]) is { } original
        && original.Owner == request.Player && state.Cards.TryGet(entering) is { } card && card.Owner == request.Player
        && state.TryGetPlayer(request.Player, out var player) && !player.HasLost ? entry : null;

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        return EntryFor(state, request) is not null && request.Options[0].Card is { } entering
            && state.Cards.TryGet(entering) is { IsFaceDown: false } card
            && card.Zone == ZoneId.Of(ZoneKind.Library, request.Player)
            && ScryOneRequest.CurrentTopCard(state, request.Player) == entering
            && ChosenTypeEntry.HasProgram(state.Cards.GetDefinition(entering))
            && request.Kind == DecisionKind.ChooseOne && request.Prompt == ChosenTypeEntry.Prompt
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival && request.Options.SequenceEqual(Options(entering))
            ? DecisionValidation.Ok : DecisionValidation.Fail("That revealed card's entry choice is no longer available.");
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        var entering = request.Options[0].Card!.Value;
        CreatureTypeChoice.Choose(state, entering, answer.SelectedOptionIds[0]);
        // Chaos Warp puts the revealed card under its owner's control, not the spell caster's.
        state.Cards.Get(entering).Controller = request.Player;
        runtime.MoveCard(entering, ZoneId.Battlefield);
        runtime.Log($"Chaos Warp: {state.Cards.GetDefinition(entering).Name} is put onto the battlefield.");
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
