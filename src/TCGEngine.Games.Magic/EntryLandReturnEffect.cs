// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The choice is made during resolution; no land is a target of this trigger.</summary>
internal sealed class EntryLandReturnEffect : EffectComponent
{
    public override string Id => "entry-return-controlled-land";
    public override string Describe() => "return a land you control to its owner's hand";

    public override void Resolve(EffectContext context)
    {
        var options = EntryLandReturnChoice.Options(context.State, context.Controller);
        if (options.Length == 0) return;
        var question = new DecisionRequest(context.Runtime.NewDecisionId(), context.Controller,
            DecisionKind.ChooseCard, EntryLandReturnChoice.Prompt, options, 1, 1,
            EntryLandReturnChoice.KeyFor(context.Resolution));
        context.Resolution.SuspendForDecision(question.Id);
        context.Runtime.CreateDecision(question);
    }
}

internal static class EntryLandReturnChoice
{
    internal const string Prefix = "magic.entry-return-controlled-land:";
    internal const string Prompt = "Choose a land you control to return to its owner's hand.";
    internal static string KeyFor(AbilityResolution resolution) => $"{Prefix}{resolution.Id.Value}";
    internal static bool IsChoice(DecisionRequest question) => question.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    // The detached snapshot projection has the same card characteristics, but no populated zones.
    // Order the public physical choices by ID so the live and projected options have identical order.
    internal static DecisionOption[] Options(MatchState state, PlayerId chooser) => state.Cards.All()
        .Where(card => card.Controller == chooser && MagicRules.IsCurrentLand(state, card))
        .OrderBy(card => card.Id.Value)
        .Select(card => new DecisionOption($"land:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal static StackEntry? EntryFor(MatchState state, DecisionRequest question)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Kind: StackItemKind.TriggeredAbility, Countered: false }
            && entry.Controller == question.Player && entry.Resolution.Controller == question.Player
            && state.TryGetPlayer(question.Player, out var player) && !player.HasLost
            && entry.Resolution.Source == entry.SourceCard && entry.Resolution.Id.Value > 0
            && question.AbilityId == KeyFor(entry.Resolution) && entry.Resolution.SuspendedDecision == question.Id
            && entry.Resolution.Ability is TriggeredAbility ability
            && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0 && entry.Resolution.PlayerTargets.Count == 0
            && state.Cards.TryGet(entry.SourceCard) is { } source
            && EntryBounceManaLandRecipe.Supports(state.Cards.GetDefinition(source.Id), ability) ? entry : null;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest question, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(question, answer);
        if (!shape.Success) return shape;
        if (EntryFor(state, question) is null || question.Kind != DecisionKind.ChooseCard || question.Prompt != Prompt
            || question.MinSelections != 1 || question.MaxSelections != 1 || question.RequiresOrdering
            || question.MoveToZone is not null || question.TapOnArrival || question.Options.Count == 0
            || !question.Options.SequenceEqual(Options(state, question.Player)))
            return DecisionValidation.Fail("The resolving land-return choice is no longer valid.");
        return DecisionValidation.Ok;
    }
}
