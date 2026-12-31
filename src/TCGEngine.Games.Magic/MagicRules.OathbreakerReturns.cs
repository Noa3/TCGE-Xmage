// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The Oathbreaker's own return rule (rules page 906.10, the official page): "If your Oathbreaker would be put into your
/// library, hand, graveyard, or exile from anywhere, you may return it to your command zone instead."
/// </summary>
/// <remarks>
/// <para>
/// <b>A replacement, asked before the move where the engine moves it.</b> The state-based actions that put a permanent
/// into a graveyard - zero loyalty (CR 704.5i), the legend rule (704.5j), lethal damage or zero toughness of an animated
/// Oathbreaker (704.5f-g) - are computed for the whole round before anything moves. In an Oathbreaker match the round
/// stops there when it would move an Oathbreaker whose owner has not chosen yet: the owner is asked "command zone instead
/// of graveyard?", and the round runs again with the answer, all before anyone gets priority. The answer is bound to the
/// card's current zone object and consumed by the move (<see cref="ReplaceOathbreakerDestination"/>); a "no" leaves no
/// second question after the card arrives.
/// </para>
/// <para>
/// <b>Moves by effects keep the Commander machinery.</b> A hand or library move by one of the programs the module asks
/// CR 903.9b's question for is asked before the move as well (MagicRules.CommanderHandReturns.cs). Any other move into a
/// graveyard or exile is answered after the card arrived, by the question CR 903.9a asks for a commander - worded for the
/// Oathbreaker. That is the one place this engine plays 906.10 later than the page: what watches a card being put into a
/// graveyard or exile, or returns it within the same effect, could tell the two apart. REPORT.md lists that gap.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    private const string OathbreakerReplacementPrefix = "magic.oathbreaker.replace:";
    private const string OathbreakerReplacementOption = "magic.oathbreaker.command-zone";
    private const string OathbreakerAnswerCounterPrefix = "magic.oathbreaker.answer:";

    /// <summary>The owner's answers to 906.10 asked before a state-based move, by card: the move they were given for and the choice.</summary>
    private readonly Dictionary<CardInstanceId, (long Version, bool CommandZone)> _oathbreakerAnswers = new();

    private static bool IsOathbreakerReplacementQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(OathbreakerReplacementPrefix, StringComparison.Ordinal) == true;

    private static string OathbreakerReplacementKey(CardInstanceId card, long version) =>
        FormattableString.Invariant($"{OathbreakerReplacementPrefix}{card.Value}:{version}");

    /// <summary>The zone-move version an Oathbreaker's answer is bound to (it changes with every move of the card).</summary>
    private long OathbreakerVersion(CardInstanceId card) => _commanderReturnMoves.GetValueOrDefault(card);

    /// <summary>
    /// SBA hook, before a round moves anything: the Oathbreakers this round would put into a graveyard. Asks the owner of
    /// the first one without an answer and returns true, so the round waits for it (CR 704.3 runs the round afterwards
    /// with every answer in hand); false when nothing needs asking.
    /// </summary>
    private bool AskOathbreakerReplacements(MatchState state, IEffectRuntime runtime, IEnumerable<CardInstanceId> departing,
        IReadOnlyCollection<CardInstanceId> legendDepartures)
    {
        if (!IsOathbreakerMatch || Commander is not { } commander) return false;
        foreach (var id in departing.Distinct().OrderBy(id => id.Value))
        {
            if (!commander.IsDesignatedCommander(id) || state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card
                || state.Player(card.Owner).HasLost)
                continue;
            if (_oathbreakerAnswers.TryGetValue(id, out var answer) && answer.Version == OathbreakerVersion(id))
                continue;
            // The legend rule's choices were already made for this round; keep them for the round that follows the answer.
            KeepLegendChoices(state, legendDepartures);
            runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Owner, DecisionKind.YesNo,
                "Put your Oathbreaker into the command zone instead of your graveyard?",
                new[]
                {
                    new DecisionOption(OathbreakerReplacementOption, "Put into the command zone instead", id),
                    new DecisionOption(DecisionOptions.Decline, "Put into your graveyard", id),
                },
                abilityId: OathbreakerReplacementKey(id, OathbreakerVersion(id))));
            return true;
        }
        return false;
    }

    /// <summary>The cards a state-based round is about to put into a graveyard, as the round captured them.</summary>
    private static IEnumerable<CardInstanceId> RoundGraveyardDepartures(CreatureRound round, IEnumerable<CardInstance> zeroLoyalty,
        IEnumerable<CardInstanceId> legendDepartures) =>
        round.Destructions.Where(intent => !intent.Regenerate && intent.Totem is null).Select(intent => intent.Fact.Card.Id)
            .Concat(round.Zero.Select(fact => fact.Card.Id))
            .Concat(zeroLoyalty.Select(card => card.Id))
            .Concat(legendDepartures);

    /// <summary>Puts back the legend-rule choices this round consumed, so asking about an Oathbreaker does not ask them twice.</summary>
    private void KeepLegendChoices(MatchState state, IReadOnlyCollection<CardInstanceId> legendDepartures)
    {
        if (legendDepartures.Count == 0) return;
        foreach (var group in LegendGroups(state))
            if (group.Cards.Any(legendDepartures.Contains))
                _legendKeeps.UnionWith(group.Cards.Where(id => !legendDepartures.Contains(id)));
    }

    private DecisionValidation ValidateOathbreakerReplacement(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (!TryReadOathbreakerReplacement(request, out var card, out var version)
            || state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Battlefield } oathbreaker || oathbreaker.Owner != request.Player
            || Commander?.IsDesignatedCommander(card) != true || OathbreakerVersion(card) != version
            || request.Kind != DecisionKind.YesNo || request.Options.Count != 2
            || !request.Options.Select(option => option.Id).SequenceEqual(new[] { OathbreakerReplacementOption, DecisionOptions.Decline }))
            return DecisionValidation.Fail("This Oathbreaker choice is no longer bound to its card.");
        return DecisionValidation.Ok;
    }

    private DecisionValidation ApplyOathbreakerReplacement(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateOathbreakerReplacement(state, request, answer);
        if (!validation.Success) return validation;
        TryReadOathbreakerReplacement(request, out var card, out var version);
        _oathbreakerAnswers[card] = (version, answer.SelectedOptionIds[0] == OathbreakerReplacementOption);
        // The engine takes the question off and runs the state-based actions again, now with the answer.
        if (answer.SelectedOptionIds[0] == OathbreakerReplacementOption)
            runtime.Log($"Player {request.Player.Value} puts their Oathbreaker into the command zone instead of their graveyard.");
        else
            runtime.Log($"Player {request.Player.Value} lets their Oathbreaker go to their graveyard.");
        return DecisionValidation.Ok;
    }

    private static bool TryReadOathbreakerReplacement(DecisionRequest request, out CardInstanceId card, out long version)
    {
        card = default; version = 0;
        if (!IsOathbreakerReplacementQuestion(request)) return false;
        var parts = request.AbilityId![OathbreakerReplacementPrefix.Length..].Split(':');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out version) || version < 0
            || request.AbilityId != OathbreakerReplacementKey(new CardInstanceId(id), version))
            return false;
        card = new CardInstanceId(id);
        return true;
    }

    /// <summary>
    /// ReplaceDestination hook: an Oathbreaker that a state-based action moves from the battlefield to a graveyard goes
    /// where its owner chose before the round (906.10). The answer is consumed; a "no" also spares the card the
    /// after-the-move question (<see cref="SkipsOathbreakerArrivalQuestion"/>).
    /// </summary>
    private ZoneId ReplaceOathbreakerDestination(MatchState state, CardInstanceId card, ZoneId from, ZoneId to)
    {
        if (!IsOathbreakerMatch || from.Kind != ZoneKind.Battlefield || to.Kind != ZoneKind.Graveyard
            || !_oathbreakerAnswers.TryGetValue(card, out var answer) || answer.Version != OathbreakerVersion(card)
            || state.Cards.TryGet(card) is not { } oathbreaker)
            return to;
        _oathbreakerAnswers.Remove(card);
        if (answer.CommandZone)
            return ZoneId.Of(ZoneKind.CommandZone, oathbreaker.Owner);
        _oathbreakerDeclinedArrivals.Add(card);
        return to;
    }

    private readonly HashSet<CardInstanceId> _oathbreakerDeclinedArrivals = new();

    /// <summary>
    /// Arrival hook (MagicRules.CommanderReturns.cs): an Oathbreaker its owner already chose to put into the graveyard is
    /// not asked again after it arrives there - 906.10 is a replacement, answered once. The mark is consumed by the
    /// card's next arrival wherever another replacement sent it, so it never outlives that move.
    /// </summary>
    private bool SkipsOathbreakerArrivalQuestion(CardInstanceId card, ZoneId to) =>
        (_oathbreakerDeclinedArrivals.Remove(card) && to.Kind == ZoneKind.Graveyard) | SkipsOathbreakerExileArrivalQuestion(card, to);

    /// <summary>
    /// The question CR 903.9a asks for a commander, as an Oathbreaker match asks it after a move no question preceded:
    /// the same options and binding, the Oathbreaker's own words.
    /// </summary>
    private static DecisionRequest OathbreakerReturnQuestion(IEffectRuntime runtime, CardInstance card, string abilityId) =>
        new(runtime.NewDecisionId(), card.Owner, DecisionKind.YesNo,
            "Put your Oathbreaker into the command zone?",
            new[] { new DecisionOption(CommanderReturnOption, "Return to command zone", card.Id),
                new DecisionOption(DecisionOptions.Decline, "Keep in the current zone", card.Id) },
            abilityId: abilityId);

    /// <summary>Drops answers and questions whose card has left the battlefield or whose owner has left the game.</summary>
    private void ReconcileOathbreakerReplacements(MatchState state)
    {
        if (_oathbreakerAnswers.Count == 0 && !state.PendingDecisions.Any(IsOathbreakerReplacementQuestion)) return;
        foreach (var card in _oathbreakerAnswers.Keys.ToArray())
            if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Battlefield } || OathbreakerVersion(card) != _oathbreakerAnswers[card].Version)
                _oathbreakerAnswers.Remove(card);
        foreach (var request in state.PendingDecisions.Where(IsOathbreakerReplacementQuestion).ToArray())
            if (!TryReadOathbreakerReplacement(request, out var card, out var version)
                || state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Battlefield } oathbreaker
                || state.Player(oathbreaker.Owner).HasLost || OathbreakerVersion(card) != version)
                state.RemovePendingDecision(request.Id);
    }

    /// <summary>Snapshot hook: the answers waiting for their round and the declined arrivals, only while there are any.</summary>
    private void CaptureOathbreakerReturnCounters(IDictionary<string, long> counters)
    {
        foreach (var (card, answer) in _oathbreakerAnswers.OrderBy(pair => pair.Key.Value))
            counters[FormattableString.Invariant($"{OathbreakerAnswerCounterPrefix}{card.Value}:{answer.Version}")] = answer.CommandZone ? 1 : 2;
        foreach (var card in _oathbreakerDeclinedArrivals.OrderBy(id => id.Value))
            counters[FormattableString.Invariant($"{OathbreakerAnswerCounterPrefix}{card.Value}:declined")] = 3;
    }

    private static bool TryReadOathbreakerReturnCounters(IReadOnlyDictionary<string, long> counters,
        out Dictionary<CardInstanceId, (long Version, bool CommandZone)> answers, out HashSet<CardInstanceId> declined, out string? error)
    {
        answers = new(); declined = new(); error = null;
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(OathbreakerAnswerCounterPrefix, StringComparison.Ordinal)) continue;
            var parts = key[OathbreakerAnswerCounterPrefix.Length..].Split(':');
            if (parts.Length == 2 && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
            {
                var card = new CardInstanceId(id);
                if (parts[1] == "declined" && value == 3) { declined.Add(card); continue; }
                if (long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) && value is 1 or 2
                    && key == FormattableString.Invariant($"{OathbreakerAnswerCounterPrefix}{id}:{version}"))
                { answers[card] = (version, value == 1); continue; }
            }
            error = "The snapshot contains an invalid Oathbreaker answer counter.";
            return false;
        }
        return true;
    }

    private void RestoreOathbreakerReturnCounters(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadOathbreakerReturnCounters(counters, out var answers, out var declined, out var error))
            throw new ArgumentException(error, nameof(counters));
        _oathbreakerAnswers.Clear();
        foreach (var (card, answer) in answers) _oathbreakerAnswers[card] = answer;
        _oathbreakerDeclinedArrivals.Clear();
        _oathbreakerDeclinedArrivals.UnionWith(declined);
    }

    /// <summary>Setup hook: a new match starts without answers.</summary>
    private void ResetOathbreakerReturns()
    {
        _oathbreakerAnswers.Clear();
        _oathbreakerDeclinedArrivals.Clear();
    }
}
