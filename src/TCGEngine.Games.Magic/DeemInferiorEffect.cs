// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"The owner of target nonland permanent puts it into their library second from
/// the top or on the bottom." (Deem Inferior): the targeted permanent's owner chooses the
/// library position; the resolution waits on the stack until they answer
/// (MagicRules.ApplyDeemInferior), then the permanent moves (second-from-top via the
/// Commit trick, bottom via the append that lands under the library's order end).</summary>
internal sealed class DeemInferiorEffect : EffectComponent
{
    public override string Id => "magic:owner-library-position";
    public override string Describe() =>
        "the owner of target nonland permanent puts it into their library second from the top or on the bottom";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        context.Runtime.CreateDecision(new DecisionRequest(
            context.Runtime.NewDecisionId(), target.Owner, DecisionKind.ChooseOne,
            DeemInferior.PromptFor(context.State, target.Id),
            [new DecisionOption(DeemInferior.SecondId, "Second from the top"),
             new DecisionOption(DeemInferior.BottomId, "On the bottom")],
            1, 1, DeemInferior.KeyFor(context.Resolution.Id, target.Owner)));
    }
}

internal static class DeemInferior
{
    internal const string Prefix = "magic.deem-inferior:";
    internal const string SecondId = "second-from-top";
    internal const string BottomId = "bottom";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static string KeyFor(AbilityInstanceId resolution, PlayerId owner) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:{owner.Value}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static string PromptFor(MatchState state, CardInstanceId card) =>
        $"Put {state.Cards.GetDefinition(card).Name} second from the top or on the bottom of its owner's library?";
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyDeemInferior(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That library-position choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(DeemInferior.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId
            || request.AbilityId != DeemInferior.KeyFor(entry.Resolution.Id, new PlayerId(seat))
            || request.Player != new PlayerId(seat)
            || entry.Resolution.Targets.Count == 0)
            return DecisionValidation.Fail(unavailable);
        var targetId = entry.Resolution.Targets[0];
        if (state.Cards.TryGet(targetId) is not { } card
            || card.Zone.Kind != ZoneKind.Battlefield || card.Owner != request.Player
            || !MagicCardTypes.IsPermanent(MagicRules.CurrentTypeSymbols(state, targetId))
            || MagicRules.HasCurrentType(state, targetId, MagicCardTypes.Land))
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != DeemInferior.PromptFor(state, targetId)
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Options.Count != 2 || request.Options[0].Id != DeemInferior.SecondId
            || request.Options[1].Id != DeemInferior.BottomId)
            return DecisionValidation.Fail(unavailable);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        card.IsFaceDown = false;
        card.Controller = card.Owner;
        if (answer.SelectedOptionIds is [DeemInferior.SecondId])
        {
            var previousTop = state.Zone(ZoneId.Of(ZoneKind.Library, card.Owner)).Order.FirstOrDefault();
            runtime.MoveCardToLibraryTop(card.Id, card.Owner);
            if (previousTop.IsValid && previousTop != card.Id)
                runtime.MoveCardToLibraryTop(previousTop, card.Owner);
            runtime.Log($"{card.Owner} puts {state.Cards.GetDefinition(card.Id).Name} second from the top of their library.");
        }
        else
        {
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Library, card.Owner));
            runtime.Log($"{card.Owner} puts {state.Cards.GetDefinition(card.Id).Name} on the bottom of their library.");
        }
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is DeemInferiorEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
