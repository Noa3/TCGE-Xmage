// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EntryLibrarySearchDecisionCounter = "magic.entry-library-search.question";
    private const string EntryLibrarySearchRecipientCounter = "magic.entry-library-search.recipient";
    private const string ManipulateFateDrawQuestionCounter = "magic.manipulate-fate.draw-question";
    private bool TryValidateEntryLibrarySearchSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        state.ModuleCounters.TryGetValue(EntryLibrarySearchDecisionCounter, out var bound);
        state.ModuleCounters.TryGetValue(EntryLibrarySearchRecipientCounter, out var recipient);
        if (bound < 0 || recipient < 0) return InvalidEntryLibrarySearchSnapshot(out error);
        try
        {
            var top = state.Stack.LastOrDefault();
            foreach (var saved in state.Stack)
            {
                var ability = ParseCardAbility(saved.AbilityJson);
                if (RegisteredEntryLibrarySearchSource(ability) is not { } definition) continue;
                var instruction = EntryLibrarySearchRequest.Instruction(ability);
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                var lander = LanderTokenRecipe.SourceDefinitionId(ability) is not null;
                var omen = OmenEnchantmentRecipe.SearchEntrySource(ability) is not null;
                var boundSource = BoundOptionalEntrySearchSource(ability) is not null;
                var independentSearch = IndependentSearchSource(ability!) is not null;
                if (plain is null || plain.Id.Value <= 0 || plain.Id.Value != saved.Ability
                    || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || saved.Kind != (instruction?.SourceKind ?? (ability is TriggeredAbility ? StackItemKind.TriggeredAbility : StackItemKind.Spell))
                    || plain.Targets is null || plain.Targets.Count != (instruction is { ExileTargetController: true } ? 1 : 0)
                    || plain.StackTargets is not { Count: 0 } || plain.PlayerTargets is not { Count: 0 }
                    || plain.SuspendedDecisionId is not null && !ReferenceEquals(saved, top)
                    || (lander ? !HasValidSavedLanderSource(state, saved, definition) || plain.ChosenModes is not { Count: 0 }
                        : omen ? !HasValidSavedOmenSearchSource(state, saved.SourceCard, definition.Id) || plain.ChosenModes is not { Count: 0 }
                        : boundSource ? !HasValidSavedBoundOptionalEntrySearchSource(state, saved.SourceCard, definition.Id, saved.Controller)
                            || plain.ChosenModes is not { Count: 0 }
                        : independentSearch ? !HasValidSavedIndependentSearchSource(state, saved.SourceCard, saved.Controller, definition.Id)
                            || plain.ChosenModes is not { Count: 0 }
                        : state.Cards.Count(card => card.Id == saved.SourceCard && card.DefinitionId == definition.Id) != 1)
                    || (instruction is EntryLibrarySearchEffect { ForSpell: true, AtomicLibraryPlacementIndex: not null } or PrivateTopTutorSearchEffect or ThreeCardLibraryExileEffect)
                    && (plain.ChosenModes is not { Count: 0 }
                        || state.Cards.Where(card => card.Id == saved.SourceCard).Take(2).ToArray() is not [{ IsToken: false, IsFaceDown: false } source]
                        || !SavedPhysicalSpellPlacementMatches(state, source))
                    || ability is TriggeredAbility trigger && !EntryLibrarySearchRecipe.Supports(definition, trigger)
                        && !NamedLibrarySearch.SupportsTrigger(definition, trigger) && !PrintedProgram.IsOf(definition, trigger)
                    || instruction is not null && !EntryLibrarySearchRequest.SupportsSource(definition, ability!))
                    return InvalidEntryLibrarySearchSnapshot(out error);
            }
            if (!TryReadEntryTriggerCounters(state.ModuleCounters, out _, out var waiting, out _))
                return InvalidEntryLibrarySearchSnapshot(out error);
            foreach (var pending in waiting.Where(item => item.Ability.Effects is [EntryLibrarySearchEffect]))
            {
                if (IndependentTriggeredSearchSource(pending.Ability) is { } independentId)
                {
                    if (_pool.Find(independentId) is not { } independent || !EntryLibrarySearchRecipe.Supports(independent, pending.Ability)
                        || !HasValidSavedIndependentSearchSource(state, pending.Source.Value, pending.Controller, independentId))
                        return InvalidEntryLibrarySearchSnapshot(out error);
                    continue;
                }
                if (OmenEnchantmentRecipe.SearchEntrySource(pending.Ability) is { } omenId)
                {
                    if (_pool.Find(omenId) is not { } omen || !OmenEnchantmentRecipe.SupportsSearchEntry(omen, pending.Ability)
                        || !HasValidSavedOmenSearchSource(state, pending.Source.Value, omenId))
                        return InvalidEntryLibrarySearchSnapshot(out error);
                    continue;
                }
                if (BoundOptionalEntrySearchSource(pending.Ability) is { } sourceId)
                {
                    if (_pool.Find(sourceId) is not { } source || !EntryLibrarySearchRecipe.Supports(source, pending.Ability)
                        || !HasValidSavedBoundOptionalEntrySearchSource(state, pending.Source.Value, sourceId, pending.Controller))
                        return InvalidEntryLibrarySearchSnapshot(out error);
                    continue;
                }
                var cards = state.Cards.Where(card => card.Id == pending.Source.Value).ToArray();
                if (cards.Length != 1 || _pool.Find(cards[0].DefinitionId) is not { } definition
                    || !EntryLibrarySearchRecipe.Supports(definition, pending.Ability)
                        && !NamedLibrarySearch.SupportsTrigger(definition, pending.Ability))
                    return InvalidEntryLibrarySearchSnapshot(out error);
            }
            var questions = state.PendingDecisions.Where(question => question.Id == bound && bound > 0
                || question.AbilityId?.StartsWith(EntryLibrarySearchRequest.Prefix, StringComparison.Ordinal) == true
                || EntryLibrarySearchEffect.HasSelectionPrompt(question.Prompt)
                || question.Prompt == EntryLibrarySearchRequest.ExiledControllerOptionalPrompt
                || (question.Prompt.StartsWith("Search your library for ", StringComparison.Ordinal)
                    || question.Prompt.StartsWith("Search your library and/or graveyard for ", StringComparison.Ordinal))
                    && question.Prompt.EndsWith(" for this triggered ability?", StringComparison.Ordinal)
                || question.Prompt.StartsWith("Choose up to one ", StringComparison.Ordinal)
                    && question.Prompt.EndsWith(" card from your library for this triggered ability.", StringComparison.Ordinal)).ToArray();
            var topAbility = top is null ? null : ParseCardAbility(top.AbilityJson);
            var effect = EntryLibrarySearchRequest.Instruction(topAbility);
            var resolution = effect is null ? null : ResolutionSerializer.DeserializeResolution(top!.ResolutionJson, JsonSerializerOptions.Default);
            var fateDraw = state.ModuleCounters.GetValueOrDefault(ManipulateFateDrawQuestionCounter);
            if (fateDraw != 0 || effect is ManipulateFateSearchEffect && questions.Length == 0
                && (resolution?.SuspendedDecisionId is not null || state.PendingDecisions.Any(q =>
                    q.AbilityId?.StartsWith(CommanderDrawReplacementPrefix, StringComparison.Ordinal) == true)))
            {
                if (questions.Length == 0 && bound == 0 && recipient == 0 && effect is ManipulateFateSearchEffect
                    && top is { Countered: false } && resolution is not null && resolution.SuspendedDecisionId == fateDraw
                    && ValidManipulateFateDrawSnapshot(state, top, topAbility!, resolution, fateDraw)) return true;
                error = "The Magic snapshot contains an invalid Manipulate Fate draw continuation.";
                return false;
            }
            if (questions.Length == 0)
                return bound == 0 && recipient == 0 && (resolution?.SuspendedDecisionId is not { } openQuestion
                        // Another question of the same program is open; the reader that asked it checks it.
                        || state.PendingDecisions.Any(question => question.Id == openQuestion)) || InvalidEntryLibrarySearchSnapshot(out error);
            // A held selection (MagicRules.OathbreakerZoneMoves.cs) waits behind its owner's command zone question, which
            // TryValidateHeldQuestionSnapshot binds to this open question.
            if (questions.Length != 1 || state.PendingDecisions.Count(pending =>
                    pending.AbilityId?.StartsWith(OathbreakerHeldMovePrefix, StringComparison.Ordinal) != true) != 1
                || effect is null || resolution is null
                || top is not { Countered: false }
                || top.Kind != effect.SourceKind)
                return InvalidEntryLibrarySearchSnapshot(out error);
            var question = questions[0];
            PlayerId? capturedRecipient = effect.ExileTargetController ? question.Player : null;
            var selecting = question.AbilityId == EntryLibrarySearchRequest.Key(resolution.Id, true, capturedRecipient);
            var placementCards = effect.SplitToHand ? EntryLibrarySearchRequest.SelectedForPlacement(question.AbilityId, resolution.Id) : null;
            var orderCards = effect is DisciplesOfGixSearchEffect ? EntryLibrarySearchRequest.SelectedForGraveyardOrder(question.AbilityId, resolution.Id) : null;
            var placing = placementCards is not null;
            var ordering = orderCards is not null;
            if (question.Id <= 0 || bound != question.Id || resolution.SuspendedDecisionId != question.Id
                || top.Controller != resolution.Controller
                || (effect.ExileTargetController ? recipient != (long)question.Player.Value + 1
                    : recipient != 0 || top.Controller != question.Player)
                || !state.Players.Any(player => player.Id == question.Player.Value && !player.HasLost)
                || question.OptionsJson is null || question.RequiresOrdering != ordering
                || question.MoveToZone != EntryLibrarySearchRequest.Destination(effect, question.Player, selecting, placing)
                || question.TapOnArrival != ((placing || selecting && !effect.SplitToHand) && effect.TapOnArrival))
                return InvalidEntryLibrarySearchSnapshot(out error);
            var options = JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson);
            if (options is null) return InvalidEntryLibrarySearchSnapshot(out error);
            if (question.AbilityId == EntryLibrarySearchRequest.Key(resolution.Id, false, capturedRecipient))
                return effect.OptionalSearch && question.Kind == DecisionKind.ChooseOne.ToString() && question.Prompt == EntryLibrarySearchRequest.OptionalPrompt(effect)
                    && question.MinSelections == 1 && question.MaxSelections == 1 && options.SequenceEqual(EntryLibrarySearchRequest.OptionalOptions)
                    || InvalidEntryLibrarySearchSnapshot(out error);
            if (ordering ? question.Kind != DecisionKind.OrderCards.ToString() || question.Prompt != EntryLibrarySearchRequest.ArtifactGraveyardOrderPrompt
                : question.Kind != DecisionKind.ChooseCard.ToString()
                    || (placing ? question.Prompt != EntryLibrarySearchRequest.PlacementPrompt || question.MinSelections != 1
                        : !selecting || question.Prompt != EntryLibrarySearchRequest.SelectionPrompt(effect)))
                return InvalidEntryLibrarySearchSnapshot(out error);
            var zones = state.Zones.Where(zone => zone.Kind == ZoneKind.Library && zone.Owner == question.Player && zone.Slot == 0).ToArray();
            var graveyardZones = state.Zones.Where(zone => effect.IncludeGraveyard
                && zone.Kind == ZoneKind.Graveyard && zone.Owner == question.Player && zone.Slot == 0).ToArray();
            if (zones.Length != 1 || effect.IncludeGraveyard && graveyardZones.Length != 1)
                return InvalidEntryLibrarySearchSnapshot(out error);
            var checkPhysicalCards = effect.ExilesSelection || effect is OriqLoremageSearchEffect or VileEntomberSearchEffect or DisciplesOfGixSearchEffect;
            if (checkPhysicalCards
                && (zones[0].Order.Distinct().Count() != zones[0].Order.Count
                    || state.Zones.Count(zone => zone.Kind == (effect.ExilesSelection ? ZoneKind.Exile : ZoneKind.Graveyard)
                        && zone.Owner == question.Player && zone.Slot == 0) != 1))
                return InvalidEntryLibrarySearchSnapshot(out error);
            LibraryCreatureStatsContext? statsContext = effect.UsesLiveLibraryStats
                ? new(CountSavedControlledSwamps(state, question.Player), state.Cards.Count(card =>
                    card.Zone == ZoneId.Battlefield && PlagueRatsRecipe.Counts(_pool.Find(card.DefinitionId), card.IsFaceDown)),
                    new(() => CountSavedWarlordCreatures(state, question.Player)))
                : null;
            var expected = new List<DecisionOption>();
            var capturedCards = placementCards ?? orderCards;
            var searchedLibrary = ZoneId.Of(ZoneKind.Library, question.Player);
            var searchedGraveyard = ZoneId.Of(ZoneKind.Graveyard, question.Player);
            var optionIds = capturedCards?.Select(card => card.Value)
                ?? (effect.IncludeGraveyard ? zones[0].Order.Concat(graveyardZones[0].Order) : zones[0].Order);
            foreach (var id in optionIds)
            {
                var cards = state.Cards.Where(card => card.Id == id).ToArray();
                var inExpectedZone = cards is [{ } card] && (card.Zone == searchedLibrary
                    || effect.IncludeGraveyard && card.Zone == searchedGraveyard);
                if (cards.Length != 1 || cards[0].Owner != question.Player || !inExpectedZone
                    || _pool.Find(cards[0].DefinitionId) is not { } definition
                    || checkPhysicalCards
                        && (cards[0].IsToken || state.Zones.Any(zone => !ReferenceEquals(zone, zones[0]) && zone.Order.Contains(id)))
                    || capturedCards is not null && !zones[0].Order.Contains(id))
                    return InvalidEntryLibrarySearchSnapshot(out error);
                var enabled = effect.Accepts(definition, statsContext);
                if (capturedCards is not null && !enabled) return InvalidEntryLibrarySearchSnapshot(out error);
                expected.Add(new DecisionOption("card:" + id, definition.Name, new CardInstanceId(id), Enabled: enabled));
            }
            return (effect is not PrivateTopTutorSearchEffect || expected.Count > 0) && options.SequenceEqual(expected)
                && question.MinSelections == (ordering ? orderCards!.Length : placing ? 1 : effect.MinimumCards(expected.Count(option => option.Enabled)))
                && question.MaxSelections == (ordering ? orderCards!.Length : placing ? 1 : Math.Min(effect.MaximumCards, expected.Count(option => option.Enabled)))
                || InvalidEntryLibrarySearchSnapshot(out error);
        }
        catch (JsonException) { return InvalidEntryLibrarySearchSnapshot(out error); }
    }
    private int CountSavedWarlordCreatures(MatchSnapshot.SnapshotState saved, PlayerId owner)
    {
        // Reuse the live current-type and subtype readers. Only an exact Warlord in the
        // searched library needs this projection; the context computes it once at most.
        var projected = new MatchState();
        foreach (var player in saved.Players)
            projected.RegisterPlayer(new PlayerId(player.Id), player.DisplayName, player.StartingLife).HasLost = player.HasLost;
        foreach (var card in saved.Cards.Where(card => card.Zone == ZoneId.Battlefield))
        {
            if ((_pool.Find(card.DefinitionId) ?? _pool.RuntimeTokenDefinitionOf(card.DefinitionId)) is not { } definition)
                continue;
            projected.Cards.RegisterDefinition(definition);
            var current = projected.Cards.Add(new(new(card.Id), definition.Id, card.Zone, card.Owner, card.Controller)
                { IsFaceDown = card.IsFaceDown });
            current.TurnBound.AddRange(card.TurnBound.Select(effect => effect.ToEffect()));
        }
        return KeldonWarlordRecipe.Count(projected, owner);
    }

    private CardDefinition? RegisteredEntryLibrarySearchSource(ICardAbility? ability)
    {
        if (BoundOptionalEntrySearchSource(ability) is { } sourceId)
            return _pool.Find(sourceId);
        if (OmenEnchantmentRecipe.SearchEntrySource(ability) is { } omenId)
            return _pool.Find(omenId);
        if (LanderTokenRecipe.SourceDefinitionId(ability) is { } landerId)
            return _pool.RuntimeTokenDefinitionOf(landerId);
        if (IndependentTriggeredSearchSource(ability) is { } independentId)
            return _pool.Find(independentId);
        var suffix = ability switch
        {
            TriggeredAbility when ability.Id == LibrarySearchDestinationRecipe.ClericTriggerId => ":trigger0",
            TriggeredAbility => ":event0",
            ActivatedAbility { Effects: [FabledPassageSearchEffect] } => FabledPassageRecipe.SearchSuffix,
            ActivatedAbility { Effects: [EntryLibrarySearchEffect { ForActivation: true, Subject: var subject }] }
                when PanoramaLandRecipe.IsSearchSubject(subject) => PanoramaLandRecipe.SearchSuffix,
            ActivatedAbility { Effects: [EntryLibrarySearchEffect { ForActivation: true, Subject: var subject }] }
                when LifePaymentFetchLandRecipe.IsSearchSubject(subject) => LifePaymentFetchLandRecipe.SearchSuffix,
            ActivatedAbility { Effects: [EntryLibrarySearchEffect { ForActivation: true, Subject: var subject }] }
                when MirageFetchLandRecipe.IsSearchSubject(subject) => MirageFetchLandRecipe.SearchSuffix,
            ActivatedAbility { Effects: [EntryLibrarySearchEffect { ForActivation: true, Subject: "basic land", MaximumCards: 2 }] }
                when ability.Id.EndsWith(BlightedWoodlandRecipe.SearchSuffix, StringComparison.Ordinal) => BlightedWoodlandRecipe.SearchSuffix,
            ActivatedAbility { Effects: [EntryLibrarySearchEffect { ForActivation: true, Subject: "basic land", MaximumCards: 1 }] }
                when ability.Id.EndsWith(GenericBasicFetchLandRecipe.SearchSuffix, StringComparison.Ordinal) => GenericBasicFetchLandRecipe.SearchSuffix,
            ActivatedAbility { Effects: [EntryLibrarySearchEffect { ForActivation: true }] } => ":ability",
            ActivatedAbility => ":spell",
            _ => null,
        };
        if (suffix is null || ability is null || !ability.Id.EndsWith(suffix, StringComparison.Ordinal)) return null;
        var id = ability.Id[..^suffix.Length]; var definition = _pool.Find(id);
        return definition?.Id == id && (EntryLibrarySearchRecipe.Knows(definition.Name, definition.SetCode) || LandSearchSpellRecipe.Knows(definition.Name)
            || LandSearchActivationRecipe.Knows(definition.Name) || HandTutorSpellRecipe.Knows(definition.Name)
            || TopTutorSpellRecipe.Knows(definition.Name) || PathToExileRecipe.Knows(definition.Name)
            || PrivateTopTutorRecipe.Matches(definition)
            || LibrarySearchDestinationRecipe.IsEntomb(definition) || ability.Id == LibrarySearchDestinationRecipe.ClericTriggerId
            || LongTermPlansRecipe.Knows(definition.Name) || ForesightRecipe.Knows(definition.Name) || ManipulateFateRecipe.Knows(definition.Name)
            || definition.Id == MyrIncubatorRecipe.Printing || definition.Name == OriqLoremageRecipe.Name
            || PanoramaLandRecipe.Knows(definition.Name) || definition.Name == BlightedWoodlandRecipe.Name
            || GenericBasicFetchLandRecipe.Knows(definition.Name) || MirageFetchLandRecipe.Knows(definition.Name)
            || LifePaymentFetchLandRecipe.Knows(definition.Name)
            || definition.Name is FabledPassageRecipe.Name or EscapeTunnelRecipe.Name
            || NamedLibrarySearch.Supports(definition, ability)) ? definition : null;
    }
    private static bool HasValidSavedBoundOptionalEntrySearchSource(MatchSnapshot.SnapshotState state, long sourceId,
        string definitionId, PlayerId controller) => sourceId > 0 && sourceId < state.NextCardId
        && (HasSavedEntrySource(state, sourceId, definitionId) || HasSavedEntryDeparture(state, sourceId, definitionId, controller));

    private static bool HasValidSavedOmenSearchSource(MatchSnapshot.SnapshotState state, long sourceId, string definitionId)
    {
        if (sourceId <= 0 || sourceId >= state.NextCardId) return false;
        var sources = state.Cards.Where(card => card.Id == sourceId).Take(2).ToArray();
        return sources is [var source] && source.DefinitionId == definitionId
            || sources.Length == 0 && state.Players.Any(player => player.HasLost);
    }
    private static bool HasValidSavedLanderSource(MatchSnapshot.SnapshotState state,
        MatchSnapshot.SnapshotStackEntry saved, CardDefinition definition)
    {
        if (saved.SourceCard <= 0 || saved.SourceCard >= state.NextCardId) return false;
        var sources = state.Cards.Where(card => card.Id == saved.SourceCard).ToArray();
        return sources is [] || sources is [var source] && source.IsToken && source.DefinitionId == definition.Id
            && source.Zone == ZoneId.Of(ZoneKind.Graveyard, source.Owner);
    }

    private static bool HasValidSavedIndependentSearchSource(MatchSnapshot.SnapshotState state, long source, PlayerId controller, string definition)
    {
        if (source <= 0 || source >= state.NextCardId || !state.TurnOrder.Contains(controller.Value)
            || !state.Players.Any(player => player.Id == controller.Value && !player.HasLost)) return false;
        // The ability is independent of later moves. If its card left with a foreign owner,
        // require the recorded departure of that particular source rather than any lost seat.
        var zones = state.Zones.Where(zone => zone.Order.Contains(source)).ToArray();
        return state.Cards.Where(card => card.Id == source).Take(2).ToArray() switch
        {
            [{ IsToken: false } card] => card.DefinitionId == definition && zones is [var zone]
                && zone.Kind == card.Zone.Kind && zone.Owner == card.Zone.Owner && zone.Slot == card.Zone.Slot
                && zone.Order.Count(id => id == source) == 1,
            [] => zones.Length == 0 && HasSavedEntryDeparture(state, source, definition, controller),
            _ => false,
        };
    }

    private static bool InvalidEntryLibrarySearchSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an invalid entry-library-search binding.";
        return false;
    }
}
