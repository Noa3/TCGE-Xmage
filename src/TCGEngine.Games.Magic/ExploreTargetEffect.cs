// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A single targeted Explore (CR 701.44). Its target was checked before instruction execution.</summary>
internal sealed class ExploreTargetEffect : EffectComponent
{
    public override string Id => "explore-target";
    public override string Describe() => "target creature you control explores";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } explorer) return;
        Explore(ctx, explorer, explorer.Controller, ExploreChoice.Key(ctx.Resolution.Id));
    }

    internal static void Explore(EffectContext ctx, CardInstance? explorer, PlayerId player, string key)
    {
        if (!ctx.State.TryGetPlayer(player, out var chooser) || chooser.HasLost) return;
        var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, player));
        if (library.Order.Count == 0)
        {
            if (explorer is not null) ctx.Runtime.AddCounter(explorer.Id, MagicCounters.PlusOnePlusOne, 1);
            return;
        }

        var top = library.Order[0];
        var definition = ctx.State.Cards.GetDefinition(top);
        // The reveal is public, unlike the otherwise similar surveil choice.
        ctx.Runtime.Log($"{player} reveals {definition.Name} while exploring.");
        if (definition.HasType(MagicCardTypes.Land))
        {
            ctx.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Hand, player));
            return;
        }

        if (explorer is not null) ctx.Runtime.AddCounter(explorer.Id, MagicCounters.PlusOnePlusOne, 1);
        var question = new DecisionRequest(ctx.Runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            ExploreChoice.Prompt(definition.Name), ExploreChoice.Options(top), abilityId: key);
        ctx.Resolution.SuspendForDecision(question.Id);
        ctx.Runtime.CreateDecision(question);
    }
}

internal static class ExploreChoice
{
    private const string Prefix = "magic.explore:";
    private const string PromptPrefix = "Explore: ";
    internal static string Key(AbilityInstanceId id) => Prefix + id.Value;
    internal static string EntryKey(AbilityInstanceId id, PlayerId chooser) => FormattableString.Invariant($"{Prefix}{id.Value}:{chooser.Value}");
    internal static bool IsProgram(ICardAbility? ability) => MapTokenRecipe.IsActivation(ability) || EntryExploreRecipe.Source(ability) is not null;
    internal static string Prompt(string cardName) => PromptPrefix + cardName;
    internal static bool IsChoice(string? key, string? prompt) => key?.StartsWith(Prefix, StringComparison.Ordinal) == true
        || prompt?.StartsWith(PromptPrefix, StringComparison.Ordinal) == true;
    internal static DecisionOption[] Options(CardInstanceId top) =>
        [new("top", "Keep on top", top), new("graveyard", "Put into graveyard", top)];

    internal static StackEntry? EntryFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is not null && IsContinuation(entry, request) ? entry : null;
    }

    internal static bool IsContinuation(StackEntry entry, DecisionRequest request) => !entry.Countered
        && entry.Resolution.SuspendedDecision == request.Id && request.Kind == DecisionKind.ChooseOne
        && (entry.Kind == StackItemKind.ActivatedAbility && MapTokenRecipe.IsActivation(entry.Resolution.Ability)
                && request.Player == entry.Controller && request.AbilityId == Key(entry.Resolution.Id)
            || entry.Kind == StackItemKind.TriggeredAbility && EntryExploreRecipe.Source(entry.Resolution.Ability) is not null
                && request.AbilityId == EntryKey(entry.Resolution.Id, request.Player));

    internal static bool OffersCurrentTop(MatchState state, DecisionRequest request, CardInstanceId card)
    {
        if (EntryFor(state, request) is null || request.Kind != DecisionKind.ChooseOne || request.MinSelections != 1
            || request.MaxSelections != 1 || request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival)
            return false;
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, request.Player));
        if (library.Order.Count == 0 || library.Order[0] != card || state.Cards.TryGet(card) is not { IsToken: false } top
            || top.Zone != library.Id || top.Owner != request.Player) return false;
        var definition = state.Cards.GetDefinition(card);
        return !definition.HasType(MagicCardTypes.Land) && request.Prompt == Prompt(definition.Name)
            && request.Options.SequenceEqual(Options(card));
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var result = DecisionValidator.Validate(request, answer);
        if (!result.Success) return result;
        return request.Options.FirstOrDefault()?.Card is { } top && OffersCurrentTop(state, request, top)
            ? DecisionValidation.Ok : DecisionValidation.Fail("The revealed Explore card is no longer available.");
    }
}
