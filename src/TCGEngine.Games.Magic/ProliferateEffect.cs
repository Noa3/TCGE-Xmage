// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Proliferate (CR 701.27) as the whole program of a trigger or an activation, or as a spell's closing instruction
/// (Drown in Ichor): its controller chooses any number of permanents and/or players with counters, then each chosen
/// one gets another counter of each kind already there. The resolution waits on the stack (suspended) until the
/// choice; nothing may follow it in the program (the answer completes the resolution).
/// </summary>
internal sealed class ProliferateEffect : EffectComponent
{
    public override string Id => "proliferate";
    public override string Describe() => "proliferate";

    public override void Resolve(EffectContext context)
    {
        var options = ProliferateChoice.Options(context.State);
        context.Log($"{context.Controller} proliferates.");
        // "Whenever you proliferate" (PlayerActionTriggers): the instruction is performed, whatever is chosen (CR 701.27a).
        context.Runtime.ReportPlayerAction(context.Controller, "proliferate");
        if (options.Length == 0) return;
        var question = new DecisionRequest(context.Runtime.NewDecisionId(), context.Controller, DecisionKind.ChooseCard,
            ProliferateChoice.Prompt, options, 0, options.Length, ProliferateChoice.KeyFor(context.Resolution));
        context.Resolution.SuspendForDecision(question.Id);
        context.Runtime.CreateDecision(question);
    }
}

internal static class ProliferateChoice
{
    internal const string Prefix = "magic.proliferate:";
    internal const string Prompt = "Proliferate: choose any number of permanents and/or players with counters.";

    internal static string KeyFor(AbilityResolution resolution) => $"{Prefix}{resolution.Id.Value}";
    internal static bool IsChoice(DecisionRequest question) => question.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static DecisionOption[] Options(MatchState state) =>
    [
        .. state.Battlefields.Where(card => card.Counters.Any(counter => counter.Amount > 0)).OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value}",
                $"{state.Cards.GetDefinition(card.Id).Name} ({string.Join(", ", card.Counters.Where(counter => counter.Amount > 0)
                    .GroupBy(counter => counter.Type).Select(kind => $"{kind.Sum(counter => counter.Amount)} {kind.Key}"))})", card.Id)),
        .. state.Players.Where(player => !player.HasLost && player.Resources[MagicCounters.Poison] > 0)
            .Select(player => new DecisionOption($"player:{player.Id.Value}", $"{player.DisplayName} ({player.Resources[MagicCounters.Poison]} poison)")),
    ];

    internal static StackEntry? EntryFor(MatchState state, DecisionRequest question)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Kind: StackItemKind.TriggeredAbility or StackItemKind.ActivatedAbility or StackItemKind.Spell, Countered: false }
            && entry.Controller == question.Player && entry.Resolution.Controller == question.Player
            && state.TryGetPlayer(question.Player, out var player) && !player.HasLost
            && entry.Resolution.Id.Value > 0 && question.AbilityId == KeyFor(entry.Resolution)
            && entry.Resolution.SuspendedDecision == question.Id
            && NestedProgram.Find<ProliferateEffect>(entry.Resolution.Ability.Effects) is not null ? entry : null;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest question, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(question, answer);
        if (!shape.Success) return shape;
        return EntryFor(state, question) is not null && question.Kind == DecisionKind.ChooseCard && question.Prompt == Prompt
            && question.MinSelections == 0 && question.MaxSelections == question.Options.Count && !question.RequiresOrdering
            && question.MoveToZone is null && !question.TapOnArrival && question.Options.SequenceEqual(Options(state))
            && answer.SelectedOptionIds.Distinct(StringComparer.Ordinal).Count() == answer.SelectedOptionIds.Count
            ? DecisionValidation.Ok
            : DecisionValidation.Fail("The resolving proliferate is no longer waiting for this answer.");
    }
}
