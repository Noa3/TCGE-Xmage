// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "The owner of target nonland permanent puts it on the top or bottom of their library." (Run Ashore,
/// Riverwalk Technique): the targeted permanent's owner chooses top or bottom; the resolution waits on the
/// stack until they answer (MagicRules.ApplyOwnerTopOrBottom), then the permanent moves.
/// </summary>
internal sealed class OwnerPutsOnTopOrBottomEffect : EffectComponent
{
    public override string Id => "magic:owner-library-top-or-bottom";
    public override string Describe() =>
        "the owner of target nonland permanent puts it on the top or bottom of their library";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        context.Runtime.CreateDecision(new DecisionRequest(
            context.Runtime.NewDecisionId(), target.Owner, DecisionKind.ChooseOne,
            TopOrBottomLibrary.PromptFor(context.State, target.Id),
            [new DecisionOption(TopOrBottomLibrary.TopId, "On top"),
             new DecisionOption(TopOrBottomLibrary.BottomId, "On the bottom")],
            1, 1, TopOrBottomLibrary.KeyFor(context.Resolution.Id, target.Owner)));
    }
}

internal static class TopOrBottomLibrary
{
    internal const string Prefix = "magic.owner-library-top-or-bottom:";
    internal const string TopId = "top";
    internal const string BottomId = "bottom";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static string KeyFor(AbilityInstanceId resolution, PlayerId owner) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:{owner.Value}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static string PromptFor(MatchState state, CardInstanceId card) =>
        $"Put {state.Cards.GetDefinition(card).Name} on the top or bottom of its owner's library?";
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyOwnerTopOrBottom(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime)
    {
        const string unavailable = "That library-position choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(TopOrBottomLibrary.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId
            || request.AbilityId != TopOrBottomLibrary.KeyFor(entry.Resolution.Id, new PlayerId(seat))
            || request.Player != new PlayerId(seat)
            || entry.Resolution.Targets.Count == 0)
            return DecisionValidation.Fail(unavailable);
        var targetId = entry.Resolution.Targets[0];
        if (state.Cards.TryGet(targetId) is not { } card
            || card.Zone.Kind != ZoneKind.Battlefield || card.Owner != request.Player
            || !MagicCardTypes.IsPermanent(CurrentTypeSymbols(state, targetId))
            || HasCurrentType(state, targetId, MagicCardTypes.Land))
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != TopOrBottomLibrary.PromptFor(state, targetId)
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Options.Count != 2 || request.Options[0].Id != TopOrBottomLibrary.TopId
            || request.Options[1].Id != TopOrBottomLibrary.BottomId)
            return DecisionValidation.Fail(unavailable);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        card.IsFaceDown = false;
        card.Controller = card.Owner;
        if (answer.SelectedOptionIds is [TopOrBottomLibrary.TopId])
        {
            runtime.MoveCardToLibraryTop(card.Id, card.Owner);
            runtime.Log($"{card.Owner} puts {state.Cards.GetDefinition(card.Id).Name} on top of their library.");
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
            if (program[i] is OwnerPutsOnTopOrBottomEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
