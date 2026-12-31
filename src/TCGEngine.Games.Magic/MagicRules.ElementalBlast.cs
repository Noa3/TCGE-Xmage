// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private IEnumerable<LegalAction> GetElementalBlastActions(MatchState state, PlayerId player, CardInstanceId source,
        CardDefinition card, ElementalBlastRecipe.Printing printing)
    {
        if (!printing.Accept(_pool, card)) yield break;
        foreach (var mode in printing.Modes)
        foreach (var target in EnumerateTargetCombinations(state, mode.Ability.Targets, Teams, source))
        {
            var cast = new PlayCardAction
            {
                Player = player, Card = source, ChosenModes = [mode.Choice],
                Targets = target.Cards, StackTargets = target.Stack,
            };
            if (Validate(state, cast).Accepted)
                yield return new LegalAction(cast, $"{card.Name}: {mode.Label}", card.Name);
        }
    }

    private bool TryValidateElementalBlastSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        foreach (var entry in state.Stack)
        {
            var program = ParseCardAbility(entry.AbilityJson);
            var source = state.Cards.FirstOrDefault(card => card.Id == entry.SourceCard);
            var printing = ElementalBlastRecipe.ForAbilityId(program?.Id) ?? ElementalBlastRecipe.ForCardId(source?.DefinitionId);
            if (printing is null) continue;
            if (printing.ModeOf(program?.Id) is { } mode && entry.Kind == StackItemKind.Spell && entry.Id > 0 && entry.Ability > 0
                && source is { Zone.Kind: ZoneKind.Stack, IsFaceDown: false, IsToken: false }
                && HasSavedEntrySource(state, entry.SourceCard, printing.Id)
                && state.Zones.Where(zone => zone.Kind == ZoneKind.Stack && zone.Owner is null && zone.Slot == 0).ToArray() is [var pile]
                && pile.Order.Count(id => id == entry.SourceCard) == 1
                && entry.Description == mode.StackDescription && ValidBlastAnnouncement(state, entry, mode)) continue;

            error = $"The Magic snapshot contains an invalid {printing.Name} announcement or target lock.";
            return false;
        }
        return true;
    }

    private static bool ValidBlastAnnouncement(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry,
        ElementalBlastRecipe.Mode mode)
    {
        try
        {
            var resolution = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            if (resolution is not { ChosenModes: [var choice], PlayerTargets.Count: 0, SuspendedDecisionId: null }
                || choice != mode.Choice || resolution.Id.Value != entry.Ability || resolution.Source.Value != entry.SourceCard
                || resolution.Controller != entry.Controller || !mode.HasTargetShape(resolution.Targets, resolution.StackTargets)) return false;

            // Verify the binding structure, not whether the target is still legal. A declined or
            // removed target may remain recorded until this spell actually resolves (CR 608.2b).
            var id = new AbilityInstanceId(entry.Ability);
            return state.ModuleCounters.ContainsKey(AuraTargetLockKey(id, 0)) == (resolution.Targets.Count == 1)
                && !state.ModuleCounters.ContainsKey(AuraTargetLockKey(id, 1))
                && (resolution.StackTargets.Count == 0 || resolution.StackTargets[0].Value != entry.Id);
        }
        catch (JsonException) { return false; }
    }
}
