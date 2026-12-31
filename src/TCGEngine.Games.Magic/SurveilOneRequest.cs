// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Binds a single private look to its registered resolving program.</summary>
internal static class SurveilOneRequest
{
    internal const string KeyPrefix = "magic.surveil-one:";
    internal const string EntryPromptPrefix = "Surveil 1 for this triggered ability: ";
    internal const string ActivationPromptPrefix = "Surveil 1 for this activated ability: ";
    public static string KeyFor(AbilityResolution resolution) => KeyPrefix + resolution.Id.Value;
    public static bool IsSurveil(DecisionRequest request) => request.AbilityId?.StartsWith(KeyPrefix, StringComparison.Ordinal) == true;
    internal static string Prompt(string cardName, SurveilOneOrigin origin) => (origin switch
    {
        SurveilOneOrigin.EntryTrigger => EntryPromptPrefix,
        SurveilOneOrigin.Activation => ActivationPromptPrefix,
        _ => "Surveil 1: "
    }) + cardName;
    internal static DecisionOption[] Options(CardInstanceId top) =>
        [new("top", "Keep on top", top), new("graveyard", "Put into graveyard", top)];

    internal static string? TerminalSourceSuffix(StackItemKind kind, ICardAbility ability) => kind switch
    {
        StackItemKind.TriggeredAbility when SurveilLandRecipe.IsEntryProgram(ability) => SurveilLandRecipe.TriggerSuffix,
        StackItemKind.TriggeredAbility when EntrySurveilOneCreatureRecipe.Source(ability) is not null => EntrySurveilOneCreatureRecipe.TriggerSuffix,
        StackItemKind.ActivatedAbility when ActivatedSurveilLandRecipe.IsSurveilActivation(ability) => ActivatedSurveilLandRecipe.SurveilSuffix,
        _ => null
    };

    internal static bool MatchesTerminalSource(StackItemKind kind, CardDefinition definition, ICardAbility ability) => kind switch
    {
        StackItemKind.TriggeredAbility => SurveilLandRecipe.Supports(definition, ability) || EntrySurveilOneCreatureRecipe.Supports(definition, ability),
        StackItemKind.ActivatedAbility => ActivatedSurveilLandRecipe.MatchesSource(definition, ability),
        _ => false
    };

    public static StackEntry? EntryFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        if (entry is not { Countered: false } || entry.Controller != request.Player || request.AbilityId != KeyFor(entry.Resolution)
            || !state.TryGetPlayer(request.Player, out var player) || player.HasLost || entry.Resolution.Targets.Count != 0
            || entry.Resolution.StackTargets.Count != 0) return null;
        var ability = entry.Resolution.Ability;
        if (entry.Kind == StackItemKind.Spell)
            return ability.Effects is [SurveilOneEffect { Origin: SurveilOneOrigin.Spell }, DrawCardsEffect { Count: 1, Who: null }]
                && ability.Targets.Count == 0 && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } ? entry : null;
        if (TerminalSourceSuffix(entry.Kind, ability) is null
            || entry.Resolution.Controller != request.Player || entry.Resolution.Source != entry.SourceCard
            || entry.Resolution.SuspendedDecision != request.Id || entry.Resolution.PlayerTargets.Count != 0
            || entry.Resolution.ChosenModes.Count != 0) return null;
        // A paid activation or collected trigger can outlast its physical source.
        return state.Cards.TryGet(entry.SourceCard) is not { } card
            || MatchesTerminalSource(entry.Kind, state.Cards.GetDefinition(card.Id), ability) ? entry : null;
    }

    public static bool OffersCurrentTop(MatchState state, DecisionRequest request, CardInstanceId card)
    {
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, request.Player));
        return EntryFor(state, request) is { } entry
            && request.Kind == DecisionKind.ChooseOne && request.MinSelections == 1 && request.MaxSelections == 1
            && !request.RequiresOrdering && request.MoveToZone is null && !request.TapOnArrival
            && request.Options is [{ Id: "top", Enabled: true }, { Id: "graveyard", Enabled: true }]
            && request.Options.All(option => option.Card == card && option.Amount == 0 && option.Group is null)
            && library.Order.Count > 0 && library.Order[0] == card
            && state.Cards.TryGet(card) is { } instance && instance.Owner == request.Player && instance.Zone == library.Id
            && (entry.Kind == StackItemKind.Spell || !instance.IsToken
                && entry.Resolution.Ability.Effects is [SurveilOneEffect effect]
                && request.Prompt == Prompt(state.Cards.GetDefinition(card).Name, effect.Origin)
                && request.Options.SequenceEqual(Options(card)));
    }

    public static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        return IsSurveil(request) && request.Options.FirstOrDefault()?.Card is { } top && OffersCurrentTop(state, request, top)
            ? DecisionValidation.Ok : DecisionValidation.Fail("The resolving surveil choice or its top card is no longer available.");
    }

    public static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        if (answer.SelectedOptionIds[0] == "graveyard")
            runtime.MoveCard(request.Options[0].Card!.Value, ZoneId.Of(ZoneKind.Graveyard, request.Player));
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
