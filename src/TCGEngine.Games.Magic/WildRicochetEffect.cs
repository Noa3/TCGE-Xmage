// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may choose new targets for target instant or sorcery spell. Then copy that spell. You
/// may choose new targets for the copy." (Wild Ricochet): a sequential dispatcher process —
/// retarget the original (single-target shapes, via the shared ChooseNewTargetsEffect
/// questions), copy it with those targets, then retarget the copy the same way. Multi-target
/// originals keep their targets in both retarget steps (the shared question is single-target).
/// </summary>
internal sealed class WildRicochetEffect : EffectComponent
{
    public override string Id => "magic:wild-ricochet-process";
    public override string Describe() =>
        "choose new targets for target instant or sorcery spell, copy it, then choose new targets for the copy";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Wild Ricochet is driven by the Magic rules module.");
}

internal static class WildRicochet
{
    internal const string Prefix = "magic.wild-ricochet:";
    internal const string RetargetPrompt = "Choose a new target, or keep the current one.";
    internal const string Text = "You may choose new targets for target instant or sorcery spell. Then copy that spell. You may choose new targets for the copy.";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static AbilityResolution Probe(AbilityResolution owner, StackItemId item) =>
        new(new AbilityInstanceId(0), owner.Ability, owner.Source, owner.Controller, [], null, [item]);

    internal static DecisionOption[] RetargetOptions(MatchState state, AbilityResolution owner, StackEntry target) =>
        new ChooseNewTargetsEffect(false).Options(state, Probe(owner, target.Id), target.Controller);
}

public sealed partial class MagicRules
{
    private bool AskWildRicochetRetarget(MatchState state, IEffectRuntime runtime, AbilityResolution owner,
        StackEntry target, int phase, PlayerId chooser)
    {
        var options = WildRicochet.RetargetOptions(state, owner, target);
        if (options.Length == 0) return false;
        var decisionId = runtime.NewDecisionId();
        // The copy goes above this entry, so the phase-one question suspends it explicitly
        // (the Doomsday order-question pattern).
        if (phase == 1) owner.SuspendForDecision(decisionId);
        runtime.CreateDecision(new DecisionRequest(decisionId, chooser, DecisionKind.ChooseOne,
            WildRicochet.RetargetPrompt, options, 1, 1,
            FormattableString.Invariant($"{WildRicochet.Prefix}{owner.Id.Value}:{phase}:{target.Id.Value}")));
        return true;
    }

    private StackEntry? PushWildRicochetCopy(MatchState state, IEffectRuntime runtime, StackEntry target, PlayerId controller)
    {
        var before = state.Stack.Select(entry => entry.Id).ToHashSet();
        PushSpellCopy(state, target, controller, runtime, askNewTargets: false);
        return state.Stack.LastOrDefault(entry => !before.Contains(entry.Id));
    }

    private void StartWildRicochet(EffectContext context)
    {
        var state = context.State;
        if (context.StackTargetOrNull(0) is not { Kind: StackItemKind.Spell, Countered: false } target)
        {
            context.Log("That spell is no longer on the stack; Wild Ricochet does nothing.");
            return;
        }
        if (AskWildRicochetRetarget(state, context.Runtime, context.Resolution, target, 0, context.Controller))
            return;
        var copy = PushWildRicochetCopy(state, context.Runtime, target, context.Controller);
        if (copy is not null)
            AskWildRicochetRetarget(state, context.Runtime, context.Resolution, copy, 1, context.Controller);
    }

    private DecisionValidation ApplyWildRicochet(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Wild Ricochet choice is no longer available.";
        var key = request.AbilityId!.Substring(WildRicochet.Prefix.Length).Split(':');
        if (key.Length != 3
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var phase)
            || !long.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var itemId)
            || phase is < 0 or > 1)
            return DecisionValidation.Fail(unavailable);
        // The copy sits above this entry once pushed, so the entry is found by resolution id.
        if (state.Stack.FirstOrDefault(candidate => candidate.Resolution.Id.Value == resolutionId) is not { } entry
            || request.Player != entry.Controller)
            return DecisionValidation.Fail(unavailable);
        if (state.Stack.FirstOrDefault(item => item.Id.Value == itemId) is not { Countered: false } target)
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var expected = WildRicochet.RetargetOptions(state, entry.Resolution, target);
        if (expected.Length == 0 || request.Kind != DecisionKind.ChooseOne
            || request.Prompt != WildRicochet.RetargetPrompt
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        new ChooseNewTargetsEffect(false).Apply(state, runtime, entry.Controller, answer.SelectedOptionIds);

        if (phase == 0)
        {
            var copy = PushWildRicochetCopy(state, runtime, target, entry.Controller);
            if (copy is not null && AskWildRicochetRetarget(state, runtime, entry.Resolution, copy, 1, entry.Controller))
                return DecisionValidation.Ok;
        }

        state.RemoveFromStack(entry.Id);
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is WildRicochetEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
