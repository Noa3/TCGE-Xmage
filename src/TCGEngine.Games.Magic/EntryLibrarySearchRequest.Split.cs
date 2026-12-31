// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class EntryLibrarySearchRequest
{
    internal const string SplitSelectionPrompt = "Choose up to two basic land cards from your library to reveal, put one onto the battlefield tapped and the other into your hand for this spell.";
    internal const string PlacementPrompt = "Choose one of the revealed basic land cards to put onto the battlefield tapped and put the other into your hand for this spell.";
    private static string PlacementKey(AbilityInstanceId resolution, IReadOnlyList<CardInstanceId> cards) =>
        Prefix + "place:" + resolution.Value.ToString(CultureInfo.InvariantCulture) + ":" + string.Join(":", cards.Select(card => card.Value.ToString(CultureInfo.InvariantCulture)));
    internal static bool IsPlacing(DecisionRequest question) => question.AbilityId?.StartsWith(Prefix + "place:", StringComparison.Ordinal) == true;
    internal static CardInstanceId[]? SelectedForPlacement(string? key, AbilityInstanceId resolution)
    {
        var prefix = Prefix + "place:" + resolution.Value.ToString(CultureInfo.InvariantCulture) + ":";
        if (key?.StartsWith(prefix, StringComparison.Ordinal) != true) return null;
        var fields = key[prefix.Length..].Split(':');
        if (fields.Length != 2 || !long.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first)
            || !long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var second)
            || first <= 0 || second <= 0 || first == second) return null;
        CardInstanceId[] selected = [new(first), new(second)];
        return key == PlacementKey(resolution, selected) ? selected : null;
    }
    private static DecisionOption[]? PlacementOptions(MatchState state, PlayerId player, EntryLibrarySearchEffect effect, CardInstanceId[]? selected)
    {
        if (!effect.SplitToHand || selected is not { Length: 2 }) return null;
        var library = ZoneId.Of(ZoneKind.Library, player);
        var statsContext = effect.ReadLibraryStatsContext(state, player);
        foreach (var id in selected)
            if (state.Cards.TryGet(id) is not { } card || card.Owner != player || card.Zone != library
                || state.Zone(library).Order.Count(candidate => candidate == id) != 1 || !effect.Accepts(state.Cards.GetDefinition(id), statsContext)) return null;
        return selected.Select(id => new DecisionOption("card:" + id.Value, state.Cards.GetDefinition(id).Name, id)).ToArray();
    }
    private static void Reveal(MatchState state, PlayerId player, CardInstanceId id, IEffectRuntime runtime)
    {
        var definition = state.Cards.GetDefinition(id);
        var stats = MagicRules.CharacteristicBase(state, state.Cards.Get(id), definition)
            ?? (definition.Stats.Power, definition.Stats.Toughness);
        runtime.Log($"{player} reveals {definition.Name} [{id}; {CardManaCost.FromDefinition(definition)}; "
            + $"{string.Join(" ", definition.Types)}; {stats.Power}/{stats.Toughness}; {definition.OracleText}].");
    }
    private static bool FinishSplitSearch(MatchState state, DecisionRequest question, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var entry = EntryFor(state, question)!; var effect = (EntryLibrarySearchEffect)AnnouncedXProgram.Of(entry.Resolution)[0];
        if (IsPlacing(question))
        {
            var selected = SelectedForPlacement(question.AbilityId, entry.Resolution.Id)!;
            var battlefield = question.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
            runtime.MoveCard(battlefield, ZoneId.Battlefield);
            runtime.MoveCard(selected.Single(id => id != battlefield), ZoneId.Of(ZoneKind.Hand, question.Player));
            return true;
        }
        var found = answer.SelectedOptionIds.Select(id => question.Options.Single(option => option.Id == id).Card!.Value).ToArray();
        foreach (var id in found) Reveal(state, question.Player, id, runtime);
        if (found.Length < 2)
        {
            // Both official card rulings require the sole found land to enter tapped, never Hand.
            foreach (var id in found) runtime.MoveCard(id, ZoneId.Battlefield);
            return true;
        }
        var placement = new DecisionRequest(runtime.NewDecisionId(), question.Player, DecisionKind.ChooseCard,
            PlacementPrompt, PlacementOptions(state, question.Player, effect, found)!, 1, 1, PlacementKey(entry.Resolution.Id, found))
            { MoveToZone = ZoneId.Battlefield, TapOnArrival = true };
        // The two captured physical IDs live in this resolution-bound continuation key and exact options.
        // They are not inferred again from the library after restore; no general recursive executor is needed.
        entry.Resolution.SuspendForDecision(placement.Id); runtime.CreateDecision(placement);
        return false;
    }
}
