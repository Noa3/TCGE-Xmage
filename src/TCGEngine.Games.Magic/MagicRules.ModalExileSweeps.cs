// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool TryValidateModalExileModes(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        foreach (var entry in state.Stack)
        {
            // Parse resolves the registered template; never trust the saved effect payload.
            var ability = ParseCardAbility(entry.AbilityJson);
            var saved = state.Cards.FirstOrDefault(card => card.Id == entry.SourceCard);
            var definition = saved is null ? null : _pool.Find(saved.DefinitionId);
            var sourceIsModal = definition is not null && ModalExileSweepRecipe.Knows(definition.Name);
            var effect = ability?.Effects is [ModalExileSweepRecipe.ModalExileSweepEffect modal] ? modal : null;
            if (!sourceIsModal && effect is null) continue;

            if (sourceIsModal && effect is not null && entry.Kind == StackItemKind.Spell
                && saved is { Zone.Kind: ZoneKind.Stack, IsFaceDown: false }
                && definition is not null && ReferenceEquals(ModalExileSweepRecipe.AcceptedEffect(_pool, definition), effect)
                && ability!.Id == definition.Id + ":spell" && IsValidCapturedModalExile(entry, effect)) continue;

            error = "The Magic snapshot contains inconsistent announced exile modes.";
            return false;
        }
        return true;
    }

    private static bool IsValidCapturedModalExile(MatchSnapshot.SnapshotStackEntry entry,
        ModalExileSweepRecipe.ModalExileSweepEffect effect)
    {
        try
        {
            var resolution = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            return resolution is { Id.Value: > 0, Source.Value: > 0, Targets.Count: 0, StackTargets.Count: 0,
                    PlayerTargets.Count: 0, SuspendedDecisionId: null }
                && resolution.Id.Value == entry.Ability && resolution.Source.Value == entry.SourceCard
                && resolution.Controller == entry.Controller && effect.Accepts(resolution.ChosenModes);
        }
        catch (JsonException) { return false; }
    }
}
