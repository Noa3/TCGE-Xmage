// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BlackViseWarpEntry
{
    private const string Prefix = "magic.black-vise.warp-entry:";

    internal static string Key(AbilityInstanceId resolution, CardInstanceId entering) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:{entering.Value}");

    internal static DecisionRequest Request(DecisionId id, PlayerId owner, AbilityResolution resolution,
        CardInstanceId entering, DecisionOption[] options) =>
        new(id, owner, DecisionKind.ChooseOne, BlackViseRecipe.EntryPrompt, options, abilityId: Key(resolution.Id, entering));

    internal static bool IsChoice(DecisionRequest request) => IsChoice(request.AbilityId);
    internal static bool IsChoice(string? key) => key?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static bool Offer(EffectContext context, CardInstance entering)
    {
        if (context.Resolution.Ability.Effects is not [ChaosWarpEffect { Slot: 0 }]
            || entering.IsFaceDown || !BlackViseRecipe.Matches(context.State.Cards.GetDefinition(entering.Id))) return false;
        var options = BlackViseRecipe.OpponentOptions(context.State, context.Runtime.OpponentsOf(entering.Owner));
        if (options.Length == 0) return false;
        context.Runtime.Log("Chaos Warp: Black Vise is revealed.");
        var id = context.Runtime.NewDecisionId();
        context.Resolution.SuspendForDecision(id);
        context.Runtime.CreateDecision(Request(id, entering.Owner, context.Resolution, entering.Id, options));
        return true;
    }

    internal static bool IsWaiting(MatchState state, AbilityResolution resolution) =>
        resolution.SuspendedDecision is { } id && state.FindPendingDecision(id) is { } request && IsChoice(request);

    internal static bool TryGetPending(MatchState state, StackEntry entry,
        out DecisionRequest request, out CardInstanceId entering)
    {
        request = null!;
        entering = default;
        if (entry is not { Kind: StackItemKind.Spell, Countered: false }
            || entry.SourceCard != entry.Resolution.Source || entry.Controller != entry.Resolution.Controller
            || entry.Resolution.Ability.Effects is not [ChaosWarpEffect { Slot: 0 }]
            || entry.Resolution.SuspendedDecision is not { } id || state.FindPendingDecision(id) is not { AbilityId: { } key } pending
            || !IsChoice(pending) || pending.Kind != DecisionKind.ChooseOne || pending.Prompt != BlackViseRecipe.EntryPrompt
            || pending.MinSelections != 1 || pending.MaxSelections != 1 || pending.RequiresOrdering
            || pending.MoveToZone is not null || pending.TapOnArrival
            || !long.TryParse(key.AsSpan(key.LastIndexOf(':') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || value <= 0 || key != Key(entry.Resolution.Id, new CardInstanceId(value))) return false;
        request = pending;
        entering = new CardInstanceId(value);
        return true;
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ValidateBlackViseWarpEntry(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        return state.Stack.LastOrDefault() is { } entry && BlackViseWarpEntry.TryGetPending(state, entry, out var pending, out var entering)
            && pending.Id == request.Id && state.TryGetPlayer(request.Player, out var owner) && !owner.HasLost
            && entry.Resolution.Targets is [var original] && state.Cards.TryGet(original) is { } target && target.Owner == owner.Id
            && state.Cards.TryGet(entering) is { IsToken: false, IsFaceDown: false } card && card.Owner == owner.Id
            && card.Zone == ZoneId.Of(ZoneKind.Library, owner.Id)
            && state.TryGetZone(card.Zone, out var library) && library.Order.FirstOrDefault() == entering
            && BlackViseRecipe.Matches(state.Cards.GetDefinition(entering))
            && (state.Cards.TryGet(entry.SourceCard) switch
            {
                null => state.Player(entry.Controller).HasLost,
                { Zone.Kind: ZoneKind.Stack, IsFaceDown: false } source => source.Controller == entry.Controller,
                _ => false,
            })
            && request.Options.SequenceEqual(BlackViseOpponents(state, request.Player))
            ? DecisionValidation.Ok : DecisionValidation.Fail("That revealed Black Vise entry choice is no longer available.");
    }

    private DecisionValidation ApplyBlackViseWarpEntry(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = ValidateBlackViseWarpEntry(state, request, answer);
        if (!valid.Success) return valid;
        var entry = state.Stack.Last();
        if (!BlackViseWarpEntry.TryGetPending(state, entry, out _, out var entering))
            return DecisionValidation.Fail("The revealed Black Vise entry choice is no longer available.");
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        var card = state.Cards.Get(entering);
        card.Controller = request.Player;
        BlackViseRecipe.ChooseOpponent(card, answer.SelectedOptionIds[0]);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        runtime.MoveCard(entering, ZoneId.Battlefield);
        runtime.Log("Chaos Warp: Black Vise is put onto the battlefield.");
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private void ReconcileBlackViseWarpEntry(MatchState state, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault() is not { } entry
            || !BlackViseWarpEntry.TryGetPending(state, entry, out var request, out var entering)) return;
        var options = state.Player(request.Player).HasLost ? [] : BlackViseOpponents(state, request.Player);
        if (options.Length == 0)
        {
            // A departed library owner cannot make the entry choice. Do not repeat the shuffle or reveal.
            state.RemovePendingDecision(request.Id);
            state.PopStack();
            CompleteResolution(state, entry, runtime);
        }
        else if (!request.Options.SequenceEqual(options))
            state.ReplacePendingDecisions(state.PendingDecisions.Select(other => other.Id == request.Id
                ? BlackViseWarpEntry.Request(request.Id, request.Player, entry.Resolution, entering, options) : other).ToArray());
    }
}
