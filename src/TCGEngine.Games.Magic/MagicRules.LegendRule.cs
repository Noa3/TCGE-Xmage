// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    public const string LegendRuleAbility = "magic.legend-rule";
    public const string LegendRulePrompt = "Choose the legendary permanent to keep. Put the others with the same name into their owners' graveyards.";
    private const string LegendKeepPrefix = "magic.legend.keep:";
    private readonly HashSet<CardInstanceId> _legendKeeps = new();

    private sealed record LegendGroup(PlayerId Controller, CardInstanceId[] Cards);

    private static LegendGroup[] LegendGroups(MatchState state)
    {
        var order = state.TurnOrder.SkipWhile(player => player != state.ActivePlayer)
            .Concat(state.TurnOrder.TakeWhile(player => player != state.ActivePlayer)).ToArray();
        return state.Cards.All()
            .Where(card => card.Zone.Kind == ZoneKind.Battlefield && !card.IsFaceDown
                && !card.Tags.Contains(TokenCopy.NotLegendaryTag)
                && !state.Player(card.Controller).HasLost
                && state.Cards.GetDefinition(card.Id).HasType("Legendary"))
            .GroupBy(card => (card.Controller, state.Cards.GetDefinition(card.Id).Name))
            .Where(group => group.Count() > 1)
            .OrderBy(group => Array.IndexOf(order, group.Key.Controller))
            .ThenBy(group => group.Key.Name, StringComparer.Ordinal)
            .Select(group => new LegendGroup(group.Key.Controller,
                group.Select(card => card.Id).OrderBy(id => id.Value).ToArray())).ToArray();
    }

    private LegendGroup? LegendQuestionGroup(MatchState state, DecisionRequest request)
    {
        if (request.AbilityId != LegendRuleAbility || request.Kind != DecisionKind.ChooseCard
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival)
            return null;
        // Earlier APNAP choices are remembered, but no permanent moves until everyone has chosen.
        var next = LegendGroups(state).FirstOrDefault(group => !group.Cards.Any(_legendKeeps.Contains));
        if (next is null || next.Controller != request.Player || request.Options.Count != next.Cards.Length)
            return null;
        for (var index = 0; index < next.Cards.Length; index++)
        {
            var option = request.Options[index];
            if (!option.Enabled || option.Card != next.Cards[index]
                || option.Id != LegendOption(next.Cards[index])) return null;
        }
        return next;
    }

    private static string LegendOption(CardInstanceId card) =>
        FormattableString.Invariant($"magic.legend.keep:{card.Value}");

    private void ReconcileLegendQuestions(MatchState state)
    {
        var groups = LegendGroups(state);
        _legendKeeps.RemoveWhere(id => !groups.Any(group => group.Cards.Contains(id)));
        foreach (var group in groups.Where(group => group.Cards.Count(_legendKeeps.Contains) > 1))
            _legendKeeps.ExceptWith(group.Cards);
        // Concession can remove an owner and invalidate a pending conflict. Never fabricate an answer.
        foreach (var request in state.PendingDecisions.Where(request => request.AbilityId == LegendRuleAbility).ToArray())
            if (LegendQuestionGroup(state, request) is null) state.RemovePendingDecision(request.Id);
    }

    private bool PrepareLegendChoices(MatchState state, IEffectRuntime runtime,
        out CardInstanceId[] departures)
    {
        var groups = LegendGroups(state);
        var next = groups.FirstOrDefault(group => !group.Cards.Any(_legendKeeps.Contains));
        departures = Array.Empty<CardInstanceId>();
        if (next is not null)
        {
            runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), next.Controller,
                DecisionKind.ChooseCard, LegendRulePrompt,
                next.Cards.Select(id => new DecisionOption(LegendOption(id),
                    $"{state.Cards.GetDefinition(id).Name} ({id.Value})", id)).ToArray(),
                abilityId: LegendRuleAbility));
            return true;
        }
        // Freeze every group's departures before this SBA round changes characteristics or zones.
        departures = groups.SelectMany(group => group.Cards.Where(id => !_legendKeeps.Contains(id))).ToArray();
        _legendKeeps.Clear();
        return false;
    }

    private DecisionValidation ValidateLegendAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        if (LegendQuestionGroup(state, request) is not { } group || answer.SelectedOptionIds.Count != 1
            || !group.Cards.Any(id => LegendOption(id) == answer.SelectedOptionIds[0]))
            return DecisionValidation.Fail("That legend-rule choice is no longer available.");
        return DecisionValidation.Ok;
    }

    private DecisionValidation ApplyLegendAnswer(MatchState state, DecisionRequest request,
        DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateLegendAnswer(state, request, answer);
        if (!validation.Success) return validation;
        var kept = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
        _legendKeeps.Add(kept);
        // The next player is entitled to know earlier public choices (CR 101.4b).
        runtime.Log($"Player {request.Player.Value} keeps permanent {kept.Value} under the legend rule.");
        return DecisionValidation.Ok;
    }

    private static void ApplyLegendDepartures(MatchState state, IEffectRuntime runtime,
        IEnumerable<CardInstanceId> departures, ICollection<string> applied)
    {
        foreach (var id in departures)
        {
            if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) continue;
            // CR 704.5j: neither destruction nor sacrifice; Indestructible cannot prevent this.
            runtime.MoveCard(id, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
            applied.Add("A legendary permanent was put into its owner's graveyard (legend rule).");
        }
    }

    private void CaptureLegendCounters(IDictionary<string, long> counters)
    {
        foreach (var id in _legendKeeps.OrderBy(id => id.Value)) counters[LegendOption(id)] = 1;
    }

    private static bool TryReadLegendCounters(IReadOnlyDictionary<string, long> counters,
        out HashSet<CardInstanceId> keeps, out string? error)
    {
        keeps = new(); error = null;
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(LegendKeepPrefix, StringComparison.Ordinal)) continue;
            if (value != 1 || !long.TryParse(key[LegendKeepPrefix.Length..], NumberStyles.None,
                CultureInfo.InvariantCulture, out var id) || id <= 0 || key != LegendOption(new CardInstanceId(id)))
            { error = "The snapshot contains an invalid legend-rule choice counter."; return false; }
            keeps.Add(new CardInstanceId(id));
        }
        return true;
    }

    private void RestoreLegendCounters(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadLegendCounters(counters, out var keeps, out var error))
            throw new ArgumentException(error, nameof(counters));
        _legendKeeps.Clear(); _legendKeeps.UnionWith(keeps);
    }
}
