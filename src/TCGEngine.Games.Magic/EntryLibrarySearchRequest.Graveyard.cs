// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class EntryLibrarySearchRequest
{
    internal const string ArtifactGraveyardSelectionPrompt = "Choose up to three artifact cards from your library to put into your graveyard for this triggered ability.";
    internal const string ArtifactGraveyardOrderPrompt = "Order the chosen artifact cards for your graveyard, top first.";
    private const string GraveyardOrderPrefix = Prefix + "graveyard-order:";

    internal static bool IsGraveyardOrdering(DecisionRequest question) =>
        question.AbilityId?.StartsWith(GraveyardOrderPrefix, StringComparison.Ordinal) == true;

    private static string GraveyardOrderKey(AbilityInstanceId resolution, IReadOnlyList<CardInstanceId> ids) =>
        GraveyardOrderPrefix + resolution.Value.ToString(CultureInfo.InvariantCulture) + ":"
        + string.Join(":", ids.Select(id => id.Value.ToString(CultureInfo.InvariantCulture)));

    internal static CardInstanceId[]? SelectedForGraveyardOrder(string? key, AbilityInstanceId resolution)
    {
        var prefix = GraveyardOrderPrefix + resolution.Value.ToString(CultureInfo.InvariantCulture) + ":";
        if (key?.StartsWith(prefix, StringComparison.Ordinal) != true) return null;
        var fields = key[prefix.Length..].Split(':');
        if (fields.Length is < 2 or > 3) return null;
        var ids = new CardInstanceId[fields.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            if (!long.TryParse(fields[i], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0) return null;
            ids[i] = new CardInstanceId(id);
        }
        return ids.Distinct().Count() == ids.Length && key == GraveyardOrderKey(resolution, ids) ? ids : null;
    }

    private static DecisionOption[]? GraveyardOrderOptions(MatchState state, PlayerId player, DisciplesOfGixSearchEffect effect,
        CardInstanceId[] ids)
    {
        var library = ZoneId.Of(ZoneKind.Library, player);
        var options = new DecisionOption[ids.Length];
        for (var i = 0; i < ids.Length; i++)
        {
            var id = ids[i];
            if (state.Cards.TryGet(id) is not { IsToken: false } card || card.Owner != player || card.Zone != library
                || state.Zone(library).Order.Count(item => item == id) != 1) return null;
            var definition = state.Cards.GetDefinition(id);
            if (!effect.Accepts(definition, null)) return null;
            options[i] = new DecisionOption("card:" + id.Value, definition.Name, id);
        }
        return options;
    }

    private static DecisionValidation ValidateGraveyardOrder(MatchState state, StackEntry entry, DecisionRequest question,
        DisciplesOfGixSearchEffect effect) => question.Kind == DecisionKind.OrderCards && question.Prompt == ArtifactGraveyardOrderPrompt
        && question.RequiresOrdering && question.MoveToZone is null && !question.TapOnArrival
        && SelectedForGraveyardOrder(question.AbilityId, entry.Resolution.Id) is { } ids
        && question.MinSelections == ids.Length && question.MaxSelections == ids.Length
        && GraveyardOrderOptions(state, question.Player, effect, ids) is { } options && options.SequenceEqual(question.Options)
        ? DecisionValidation.Ok : DecisionValidation.Fail("The selected artifacts no longer match the graveyard order question.");

    private static bool FinishArtifactGraveyardSearch(MatchState state, StackEntry entry, DecisionRequest question,
        CardInstanceId[] selected, DisciplesOfGixSearchEffect effect, IEffectRuntime runtime)
    {
        if (!IsGraveyardOrdering(question) && selected.Length > 1)
        {
            // Ask for CR 404.3 order while all choices are still private, then move the group once.
            var order = new DecisionRequest(runtime.NewDecisionId(), question.Player, DecisionKind.OrderCards,
                ArtifactGraveyardOrderPrompt, GraveyardOrderOptions(state, question.Player, effect, selected)!,
                selected.Length, selected.Length, GraveyardOrderKey(entry.Resolution.Id, selected)) { RequiresOrdering = true };
            entry.Resolution.SuspendForDecision(order.Id);
            runtime.CreateDecision(order);
            return false;
        }
        runtime.MoveLibraryCardsToGraveyardTogether(question.Player, selected);
        runtime.Shuffle(ZoneId.Of(ZoneKind.Library, question.Player));
        return true;
    }
}
