// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "you may &lt;instruction&gt;." as the whole body of a trigger (CR 603.5): on resolution its controller is asked yes or no;
/// the resolution waits on the stack (suspended) until the answer, and "yes" performs the instruction.
/// </summary>
internal sealed class OptionalTriggerEffect(IReadOnlyList<IEffect> inner) : EffectComponent
{
    internal IReadOnlyList<IEffect> Inner { get; } = inner;
    public override string Id => "may:" + string.Join("+", Inner.Select(effect => effect.Id));
    public override string Describe() => "you may " + string.Join(" and ", Inner.Select(effect => effect.Describe()));

    public override void Resolve(EffectContext context)
    {
        var question = new DecisionRequest(context.Runtime.NewDecisionId(), context.Controller, DecisionKind.ChooseOne,
            OptionalTriggerChoice.Prompt(this), OptionalTriggerChoice.Options(this), 1, 1, OptionalTriggerChoice.KeyFor(context.Resolution));
        context.Resolution.SuspendForDecision(question.Id);
        context.Runtime.CreateDecision(question);
    }
}

internal static class OptionalTriggerChoice
{
    internal const string Prefix = "magic.optional-trigger:";
    internal const string Yes = "yes";
    internal static string KeyFor(AbilityResolution resolution) => $"{Prefix}{resolution.Id.Value}";
    internal static bool IsChoice(DecisionRequest question) => question.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    internal static string Prompt(OptionalTriggerEffect effect) => $"Do you want to {effect.Describe()["you may ".Length..]}?";

    internal static DecisionOption[] Options(OptionalTriggerEffect effect) =>
        [new(Yes, effect.Describe()["you may ".Length..]), new(DecisionOptions.Decline, "Do nothing")];

    /// <summary>The ability's optional instruction: its only effect, or its last one after intervening-if gates.</summary>
    internal static OptionalTriggerEffect? Of(ICardAbility ability) =>
        ability.Effects is { Count: > 0 } effects && effects[^1] is OptionalTriggerEffect last
        && effects.Take(effects.Count - 1).All(gate => gate is InterveningIfGate) ? last : null;

    internal static StackEntry? EntryFor(MatchState state, DecisionRequest question)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Kind: StackItemKind.TriggeredAbility, Countered: false }
            && entry.Controller == question.Player && entry.Resolution.Controller == question.Player
            && state.TryGetPlayer(question.Player, out var player) && !player.HasLost
            && entry.Resolution.Id.Value > 0 && question.AbilityId == KeyFor(entry.Resolution)
            && entry.Resolution.SuspendedDecision == question.Id
            && entry.Resolution.Ability is TriggeredAbility triggered && Of(triggered) is not null ? entry : null;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest question, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(question, answer);
        if (!shape.Success) return shape;
        if (EntryFor(state, question) is not { } waiting || Of(waiting.Resolution.Ability) is not { } effect
            || question.Kind != DecisionKind.ChooseOne || question.Prompt != Prompt(effect)
            || question.MinSelections != 1 || question.MaxSelections != 1 || question.RequiresOrdering
            || question.MoveToZone is not null || question.TapOnArrival || !question.Options.SequenceEqual(Options(effect)))
            return DecisionValidation.Fail("The resolving optional trigger is no longer waiting for this answer.");
        return DecisionValidation.Ok;
    }
}
