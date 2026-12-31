// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool TryValidateEntryTokenSources(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        try
        {
            foreach (var saved in state.Stack)
            {
                var ability = ParseCardAbility(saved.AbilityJson);
                if (EntryTokenProgramSource(ability) is not { } definition) continue;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is null || plain.Id.Value <= 0 || plain.Id.Value != saved.Ability
                    || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || saved.Kind != (ability is TriggeredAbility ? StackItemKind.TriggeredAbility : StackItemKind.Spell))
                    return InvalidEntryTokenSource(out error);
                var sources = state.Cards.Where(card => card.Id == saved.SourceCard).ToArray();
                var independent = ability is TriggeredAbility storedTrigger && IsIndependentTokenTrigger(definition, storedTrigger);
                if (!HasValidTokenSource(saved.SourceCard, definition, sources, independent)
                    || !CanRestoreMissingMixedTokenSource(state, definition, sources)
                    || !HasCompleteBattleCryTokenProgram(state, definition, sources)
                    || ability is TriggeredAbility trigger && !SupportsEntryTokenTrigger(definition, trigger)
                    || independent && plain is not { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0,
                        ChosenModes.Count: 0, SuspendedDecisionId: null })
                    return InvalidEntryTokenSource(out error);
            }
            if (!TryReadEntryTriggerCounters(state.ModuleCounters, out _, out var waiting, out _))
                return InvalidEntryTokenSource(out error);
            foreach (var pending in waiting)
            {
                if (EntryTokenProgramSource(pending.Ability) is not { } definition) continue;
                var sources = state.Cards.Where(card => card.Id == pending.Source.Value).ToArray();
                if (!HasValidTokenSource(pending.Source.Value, definition, sources, IsIndependentTokenTrigger(definition, pending.Ability))
                    || !CanRestoreMissingMixedTokenSource(state, definition, sources)
                    || !HasCompleteBattleCryTokenProgram(state, definition, sources)
                    || !SupportsEntryTokenTrigger(definition, pending.Ability))
                    return InvalidEntryTokenSource(out error);
            }
        }
        catch (JsonException) { return InvalidEntryTokenSource(out error); }
        return true;
    }

    private static bool HasValidTokenSource(long id, CardDefinition definition, MatchSnapshot.SnapshotCard[] sources, bool independent) =>
        sources is [var source] && source.DefinitionId == definition.Id
        // A departed owner can lose the original card without removing the surviving player's trigger.
        || independent && sources.Length == 0 && id > 0;

    private static bool IsIndependentTokenTrigger(CardDefinition definition, TriggeredAbility trigger) =>
        FixedDeathTokenRecipe.Supports(definition, trigger) || EntryTokenLandRecipe.IsIndependentUntappedTrigger(definition, trigger)
        || FixedEntryTokenRecipe.IsMixedGroup(definition.Name) && FixedEntryTokenRecipe.Supports(definition, trigger)
        || BattleCryRecipe.SupportsToken(definition, trigger);

    private static bool CanRestoreMissingMixedTokenSource(MatchSnapshot.SnapshotState state, CardDefinition definition,
        MatchSnapshot.SnapshotCard[] sources) => !FixedEntryTokenRecipe.IsMixedGroup(definition.Name)
        || sources.Length != 0 || state.Players.Any(player => player.HasLost);

    private bool HasCompleteBattleCryTokenProgram(MatchSnapshot.SnapshotState state, CardDefinition definition, MatchSnapshot.SnapshotCard[] sources) =>
        !BattleCryRecipe.HasEntryDeathToken(definition.Name) || BattleCryRecipe.Accept(_pool, definition)
            && (sources.Length != 0 || state.Players.Any(player => player.HasLost));

    private CardDefinition? EntryTokenProgramSource(ICardAbility? ability)
    {
        if (BattleCryRecipe.TokenSource(ability) is { } battleCryId)
            return _pool.Find(battleCryId) is { } source && BattleCryRecipe.HasEntryDeathToken(source.Name) ? source : null;
        var suffix = ability switch
        {
            TriggeredAbility trigger when trigger.Id.EndsWith(EntryTokenLandRecipe.TriggerSuffix, StringComparison.Ordinal)
                => EntryTokenLandRecipe.TriggerSuffix,
            TriggeredAbility trigger when trigger.Id.EndsWith(EntryTokenLandRecipe.UntappedTriggerSuffix, StringComparison.Ordinal)
                => EntryTokenLandRecipe.UntappedTriggerSuffix,
            TriggeredAbility => ":event0",
            ActivatedAbility => ":spell",
            _ => null,
        };
        if (suffix is null || ability is null || !ability.Id.EndsWith(suffix, StringComparison.Ordinal)) return null;
        var id = ability.Id[..^suffix.Length];
        var definition = _pool.Find(id);
        // Resolve the registered identity, not the editable physical source's claimed name.
        return definition?.Id == id && (suffix is EntryTokenLandRecipe.TriggerSuffix or EntryTokenLandRecipe.UntappedTriggerSuffix
            ? EntryTokenLandRecipe.Knows(definition.Name) : FixedEntryTokenRecipe.Knows(definition.Name)
                || ability is TriggeredAbility && FixedDeathTokenRecipe.Knows(definition.Name)) ? definition : null;
    }

    private static bool SupportsEntryTokenTrigger(CardDefinition definition, TriggeredAbility trigger) =>
        EntryTokenLandRecipe.Supports(definition, trigger) || FixedEntryTokenRecipe.Supports(definition, trigger)
        || FixedDeathTokenRecipe.Supports(definition, trigger) || BattleCryRecipe.SupportsToken(definition, trigger);

    private static bool InvalidEntryTokenSource(out string? error)
    {
        error = "The Magic snapshot contains an invalid fixed entry-token source binding.";
        return false;
    }
}
