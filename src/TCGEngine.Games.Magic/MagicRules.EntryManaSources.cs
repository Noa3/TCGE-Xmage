// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // CR 800.4a: the physical card leaves with its owner, but a survivor's ability stays.
    private const string DepartedEntryManaPrefix = "magic.departed-fixed-entry-mana:";
    private readonly Dictionary<string, long> _departedEntryManaSources = new(StringComparer.Ordinal);

    private static string FixedEntryManaSourceKey(long source, string definition, PlayerId controller) =>
        FormattableString.Invariant($"{DepartedEntryManaPrefix}{source}:{controller.Value}:{definition}");

    private static IEnumerable<(CardInstanceId Source, PlayerId Controller, ICardAbility Ability)> StackedEntryManaCandidates(MatchState state) =>
        state.Stack.Where(entry => entry.Kind == StackItemKind.TriggeredAbility
                || entry.Kind == StackItemKind.ActivatedAbility && (AetherSpellbombRecipe.Source(entry.Resolution.Ability) is not null
                    || IndependentActivatedSearchSource(entry.Resolution.Ability) is not null || VoyagerStaffRecipe.IsProgram(entry.Resolution.Ability)))
            .Select(entry => (entry.SourceCard, entry.Controller, entry.Resolution.Ability));

    private IEnumerable<(CardInstanceId Source, PlayerId Controller, ICardAbility Ability)> EntryManaCandidates(MatchState state) =>
        StackedEntryManaCandidates(state).Concat(_waitingTriggers.Select(entry =>
            (entry.Source, entry.Controller, (ICardAbility)entry.Ability)));

    private void RecordDepartedEntryManaSource(MatchState state, CardInstance card)
    {
        foreach (var (source, controller, ability) in EntryManaCandidates(state))
            if (source == card.Id && DepartedEntrySource(ability) == card.DefinitionId
                && (controller != card.Owner || (EachOpponentDiscardEntryRecipe.Source(ability) is not null
                    || HowlingMineRecipe.IsTrigger(ability) || AetherSpellbombRecipe.IsBounce(ability)
                    || OtherworldlyJourneyRecipe.TriggerSource(ability) is not null)
                    && state.Stack.Any(entry => entry.SourceCard == source && entry.Resolution.Ability == ability
                        && entry.Resolution.SuspendedDecision is not null)))
                _departedEntryManaSources[FixedEntryManaSourceKey(source.Value, card.DefinitionId, controller)] = (long)card.Owner.Value + 1;
    }

    private void SweepDepartedEntryManaSources(MatchState state)
    {
        if (_departedEntryManaSources.Count == 0) return;
        var active = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (source, controller, ability) in EntryManaCandidates(state))
            if (DepartedEntrySource(ability) is { } definition)
                active.Add(FixedEntryManaSourceKey(source.Value, definition, controller));
        foreach (var key in _departedEntryManaSources.Keys.Where(key => !active.Contains(key)).ToArray())
            _departedEntryManaSources.Remove(key);
    }

    private void CaptureDepartedEntryManaSources(MatchState state, IDictionary<string, long> counters)
    {
        SweepDepartedEntryManaSources(state);
        foreach (var (key, owner) in _departedEntryManaSources) counters[key] = owner;
    }

    private void RestoreDepartedEntryManaSources(IReadOnlyDictionary<string, long> counters)
    {
        _departedEntryManaSources.Clear();
        foreach (var (key, owner) in counters)
            if (key.StartsWith(DepartedEntryManaPrefix, StringComparison.Ordinal)) _departedEntryManaSources.Add(key, owner);
    }

    private static string? DepartedEntrySource(ICardAbility ability) =>
        BlackViseRecipe.IsTrigger(ability) ? BlackViseRecipe.TriggerSource(ability)
        : VoyagerStaffRecipe.IsProgram(ability) ? VoyagerStaffRecipe.Printing
        : IndependentSearchSource(ability) ?? FixedEntryManaRecipe.Source(ability) ?? EachOpponentDiscardEntryRecipe.Source(ability)
            ?? OtherworldlyJourneyRecipe.TriggerSource(ability)
        ?? (EntrySeekRecipe.IsTrigger(ability) ? EntrySeekRecipe.Printing : null)
        ?? AngelicGuardianRecipe.TriggerSource(ability)
        ?? LandControllerDamageSource(ability)
        ?? EachPlayerUpkeep.Source(ability)
        ?? HowlingMineRecipe.Source(ability)
        ?? AlphaLuckyCharmRecipe.TriggerSource(ability)
        ?? SoulNetRecipe.TriggerSource(ability)
        ?? VerduranEnchantressRecipe.TriggerSource(ability)
        ?? SolemnSimulacrumRecipe.DeathSource(ability)
        ?? FixedSelfDeathDrawRecipe.Source(ability)
        ?? EntryLifeDrawRecipe.Source(ability)
        ?? AetherSpellbombRecipe.Source(ability)
        ?? AnimateDeadRecipe.DepartedReprintSource(ability)
        ?? BoundOptionalEntrySearchSource(ability);

    private static string? BoundOptionalEntrySearchSource(ICardAbility? ability) =>
        EntryLibrarySearchRecipe.GuardSource(ability) ?? SolemnSimulacrumRecipe.SearchSource(ability);

    private bool HasDepartedBoundOptionalEntrySearchSource(MatchState state, DecisionRequest request) =>
        EntryLibrarySearchRequest.EntryFor(state, request) is { } entry
        && state.Cards.TryGet(entry.SourceCard) is null
        && BoundOptionalEntrySearchSource(entry.Resolution.Ability) is { } id
        && _pool.Find(id) is { } definition && EntryLibrarySearchRequest.SupportsSource(definition, entry.Resolution.Ability)
        && _departedEntryManaSources.TryGetValue(FixedEntryManaSourceKey(entry.SourceCard.Value, id, entry.Controller), out var owner)
        && state.Players.Any(player => player.HasLost && player.Id != entry.Controller && (long)player.Id.Value + 1 == owner);

    private static string? IndependentActivatedSearchSource(ICardAbility ability) =>
        MyrIncubatorRecipe.IsProgram(ability) ? MyrIncubatorRecipe.Printing : OriqLoremageRecipe.Source(ability);

    private static string? IndependentSearchSource(ICardAbility ability) =>
        IndependentTriggeredSearchSource(ability) ?? IndependentActivatedSearchSource(ability);

    private static string? IndependentTriggeredSearchSource(ICardAbility? ability) =>
        VileEntomberRecipe.Source(ability) ?? DisciplesOfGixRecipe.Source(ability);

    private bool HasDepartedSearchSource(MatchState state, StackEntry entry) =>
        IndependentSearchSource(entry.Resolution.Ability) is { } definition && state.Cards.TryGet(entry.SourceCard) is null
        && DepartedEntryOwner(state, entry.SourceCard, definition, entry.Controller) is not null;

    private PlayerId? DepartedEntryOwner(MatchState state, CardInstanceId source, string definition, PlayerId controller) =>
        _departedEntryManaSources.TryGetValue(FixedEntryManaSourceKey(source.Value, definition, controller), out var owner)
            ? state.Players.FirstOrDefault(player => player.Id != controller && (long)player.Id.Value + 1 == owner && player.HasLost)?.Id
            : null;

    private static bool HasSavedEntryDeparture(MatchSnapshot.SnapshotState state, long source, string definition, PlayerId controller,
        bool resolving = false) =>
        state.Cards.All(card => card.Id != source)
        && state.ModuleCounters.TryGetValue(FixedEntryManaSourceKey(source, definition, controller), out var owner)
        && state.Players.Any(player => (resolving || player.Id != controller.Value) && (long)player.Id + 1 == owner && player.HasLost);
}
