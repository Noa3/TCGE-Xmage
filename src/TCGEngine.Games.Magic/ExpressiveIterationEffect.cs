// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Look at the top three cards of your library. Put one of them into your hand, put one
/// of them on the bottom of your library, and exile one. You may play the exiled card
/// this turn." (Expressive Iteration): a sequential dispatcher process — choose one for
/// the hand, choose one for the bottom, the rest is exiled with a play permission for
/// this turn (ImpulsePermission) — with progress carried by the question keys, the
/// Sylvan Library pattern.
/// </summary>
internal sealed class ExpressiveIterationEffect : EffectComponent
{
    public override string Id => "magic:expressive-iteration-process";
    public override string Describe() =>
        "look at the top three cards of your library; put one into your hand, put one on the bottom of your library, and exile one; you may play the exiled card this turn";

    public override void Resolve(EffectContext context)
    {
        var top = context.State.Zone(ZoneId.Of(ZoneKind.Library, context.Controller)).Order.Take(3).ToArray();
        if (top.Length == 0) return;
        ExpressiveIteration.AskHand(context.State, context.Runtime, context.Resolution.Id, context.Controller, top);
    }
}

internal static class ExpressiveIteration
{
    internal const string Prefix = "magic.expressive-iteration:";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static DecisionOption[] TopOptions(MatchState state, PlayerId player, int count) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(count)
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToArray();

    internal static void AskHand(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId controller, CardInstanceId[] top)
    {
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), controller, DecisionKind.ChooseOne,
            "Put one of the top cards into your hand.",
            top.Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToArray(), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:0:0:0")));
    }

    internal static void AskBottom(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId player, CardInstanceId hand)
    {
        var remaining = state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(2).ToArray();
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            "Put one of them on the bottom of your library.",
            remaining.Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToArray(), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:1:{hand.Value}:0")));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyExpressiveIteration(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Expressive Iteration choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(ExpressiveIteration.Prefix.Length).Split(':');
        if (key.Length != 4
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var phase)
            || !long.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var first)
            || !long.TryParse(key[3], NumberStyles.None, CultureInfo.InvariantCulture, out var second)
            || entry.Resolution.Id.Value != resolutionId
            || request.Player != entry.Controller)
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        void Complete()
        {
            state.PopStack();
            var program = entry.Resolution.Ability.Effects;
            var index = -1;
            for (var i = 0; i < program.Count; i++)
                if (program[i] is ExpressiveIterationEffect) { index = i; break; }
            var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
            if (remaining.Length > 0)
                ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            else
                CompleteResolution(state, entry, runtime);
        }

        switch (phase)
        {
            case 0:
            {
                var topCount = Math.Min(3, state.Zone(ZoneId.Of(ZoneKind.Library, request.Player)).Order.Count);
                var expected = ExpressiveIteration.TopOptions(state, request.Player, topCount);
                if (request.Kind != DecisionKind.ChooseOne || request.Prompt != "Put one of the top cards into your hand."
                    || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
                    || request.MoveToZone is not null || request.TapOnArrival
                    || !request.Options.SequenceEqual(expected))
                    return DecisionValidation.Fail(unavailable);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                var hand = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
                runtime.MoveCard(hand, ZoneId.Of(ZoneKind.Hand, request.Player));
                runtime.Log(FormattableString.Invariant($"{state.Cards.GetDefinition(hand).Name} is put into {request.Player}'s hand."));
                if (state.Zone(ZoneId.Of(ZoneKind.Library, request.Player)).Order.Count == 0) { Complete(); return DecisionValidation.Ok; }
                ExpressiveIteration.AskBottom(state, runtime, entry.Resolution.Id, request.Player, hand);
                return DecisionValidation.Ok;
            }
            case 1:
            {
                var expected = ExpressiveIteration.TopOptions(state, request.Player, 2);
                if (expected.Length == 0) return DecisionValidation.Fail(unavailable);
                if (request.Kind != DecisionKind.ChooseOne || request.Prompt != "Put one of them on the bottom of your library."
                    || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
                    || request.MoveToZone is not null || request.TapOnArrival
                    || !request.Options.SequenceEqual(expected))
                    return DecisionValidation.Fail(unavailable);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                var bottom = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
                // MoveCard appends at the end of the library order: the bottom (Order[^1] is the bottom).
                runtime.MoveCard(bottom, ZoneId.Of(ZoneKind.Library, request.Player));
                runtime.Log(FormattableString.Invariant($"{state.Cards.GetDefinition(bottom).Name} is put on the bottom of the library."));
                foreach (var exiled in state.Zone(ZoneId.Of(ZoneKind.Library, request.Player)).Order.Take(1).ToArray())
                {
                    var owner = state.Cards.Get(exiled).Owner;
                    runtime.MoveCard(exiled, ZoneId.Of(ZoneKind.Exile, owner));
                    if (state.Cards.TryGet(exiled) is { Zone.Kind: ZoneKind.Exile } exiledCard)
                    {
                        ImpulsePermission.Grant(exiledCard, request.Player, lands: true, state.TurnNumber);
                        runtime.Log(FormattableString.Invariant($"{state.Cards.GetDefinition(exiled).Name} is exiled; {request.Player} may play it this turn."));
                    }
                }
                Complete();
                return DecisionValidation.Ok;
            }
            default:
                return DecisionValidation.Fail(unavailable);
        }
    }
}
