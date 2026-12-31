// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private DecisionValidation ValidateEntryLibrarySearch(MatchState state, DecisionRequest request, DecisionAnswer answer) =>
        EntryLibrarySearchRequest.Validate(state, request, answer,
            state.Stack.LastOrDefault() is { } top && HasDepartedSearchSource(state, top)
            || HasDepartedBoundOptionalEntrySearchSource(state, request));

    private DecisionValidation ApplyEntryLibrarySearch(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateEntryLibrarySearch(state, request, answer);
        if (!validation.Success) return validation;
        var entry = EntryLibrarySearchRequest.EntryFor(state, request)!;
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var committed = EntryLibrarySearchRequest.IsSelecting(request) || EntryLibrarySearchRequest.IsPlacing(request)
            || EntryLibrarySearchRequest.IsGraveyardOrdering(request);
        if (!committed && answer.SelectedOptionIds[0] == "yes")
        {
            EntryLibrarySearchRequest.BeginSelection(state, entry, runtime, request.Player);
            return DecisionValidation.Ok;
        }
        var loremageCard = OriqLoremageRecipe.Source(entry.Resolution.Ability) is not null && answer.SelectedOptionIds is [var selected]
            ? request.Options.Single(option => option.Id == selected).Card : null;
        if (committed && !EntryLibrarySearchRequest.FinishSearch(state, request, answer, runtime)) return DecisionValidation.Ok;
        if (loremageCard is { } card && state.Cards.GetDefinition(card) is { } found
            && (found.HasType(MagicCardTypes.Instant) || found.HasType(MagicCardTypes.Sorcery))
            && _counterSources.TryGetValue(CounterSourceStackKey(entry.Resolution.Id), out var binding)
            && binding.Source == entry.SourceCard.Value && binding.LastKnown is null
            && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Battlefield } source
            && IncarnationOf(source.Id) == binding.Incarnation)
            runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, 1);
        state.PopStack();
        if (ManipulateFateRecipe.IsProgram(entry.Resolution.Ability))
        {
            // The exile and shuffle are complete; only the ordinary single draw can now pause.
            ExecuteResolutionEffects([entry.Resolution.Ability.Effects[1]], new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            return DecisionValidation.Ok;
        }
        // Instructions printed after the search ("... then discard a card at random", Cool but Rude level 3) run once it has
        // completed; an intervening-if gate before it (Land Tax) is done like the search itself.
        ContinueAfter<EntryLibrarySearchEffect>(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private void ContinueAfter<T>(MatchState state, StackEntry entry, IEffectRuntime runtime) where T : class, IEffect =>
        ContinueWith(state, entry, NestedProgram.After(AnnouncedXProgram.Of(entry.Resolution),
            NestedProgram.Find<T>(AnnouncedXProgram.Of(entry.Resolution))!), runtime);

    /// <summary>Performs the instructions left of a program that has left the stack to be answered, or completes it.</summary>
    private void ContinueWith(MatchState state, StackEntry entry, IReadOnlyList<IEffect> rest, IEffectRuntime runtime)
    {
        // ExecuteResolutionEffects completes the resolution itself, or parks it for a later question.
        if (rest.Count > 0)
            ExecuteResolutionEffects(rest, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
    }
}
