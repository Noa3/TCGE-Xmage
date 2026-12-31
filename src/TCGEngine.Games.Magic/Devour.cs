// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Devour N (CR 702.82a): "As this enters, you may sacrifice any number of creatures. This creature enters with N times that
/// many +1/+1 counters on it." The controller answers as the permanent arrives (the timing of <see cref="EntryCounterChoice"/>):
/// any number of their other creatures, sacrificed together, then the counters.
/// </summary>
internal static partial class Devour
{
    internal const string Prefix = "magic.devour:";
    internal const string DevouredKind = "magic.devoured";

    [GeneratedRegex(@"\ADevour (?<n>\d+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static int? Read(string line) =>
        Line().Match(line.Trim()) is { Success: true } match && int.TryParse(match.Groups["n"].Value, CultureInfo.InvariantCulture, out var n) && n > 0
            ? n : null;

    internal static int? Of(CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Creature)
            ? definition.OracleText.Split('$').Select(Read).FirstOrDefault(n => n is not null) : null;

    internal static bool IsDevouredFlyingTrampleLine(string name, string line) =>
        line.Trim().Equals($"{name} has flying and trample if it devoured a creature.", StringComparison.Ordinal);

    internal static bool GrantsDevouredFlyingTrample(MatchState state, CardInstance card)
    {
        var def = state.Cards.GetDefinition(card.Id);
        return card.HasTurnBound(DevouredKind)
            && def.OracleText.Split('$').Any(line => IsDevouredFlyingTrampleLine(def.Name, line));
    }

    internal static bool IsQuestion(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string KeyFor(CardInstanceId card) => Prefix + card.Value.ToString(CultureInfo.InvariantCulture);

    private static string Prompt(string name, int n) =>
        FormattableString.Invariant($"{name} is entering: sacrifice any number of other creatures (devour {n}).");

    private static CardInstanceId[] Candidates(MatchState state, CardInstance source) =>
        state.Zone(ZoneId.Battlefield).Order
            .Where(id => id != source.Id && state.Cards.TryGet(id) is { } other && other.Controller == source.Controller
                && MagicRules.HasCurrentType(state, other.Id, MagicCardTypes.Creature))
            .ToArray();

    private static DecisionOption[] Options(MatchState state, CardInstanceId[] candidates) =>
        candidates.Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
            state.Cards.Get(id).IsFaceDown ? "a face-down creature" : state.Cards.GetDefinition(id).Name, id)).ToArray();

    /// <summary>Called for every arrival on the battlefield.</summary>
    internal static void Offer(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (from.Kind == ZoneKind.Battlefield || to.Kind != ZoneKind.Battlefield
            || state.Cards.TryGet(id) is not { IsFaceDown: false } card) return;
        var definition = state.Cards.GetDefinition(id);
        if (Of(definition) is not { } n) return;
        var candidates = Candidates(state, card);
        if (candidates.Length == 0) return;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Controller, DecisionKind.ChooseCard,
            Prompt(definition.Name, n), Options(state, candidates), minSelections: 0, maxSelections: candidates.Length, abilityId: KeyFor(id)));
    }

    private static CardInstance? CardFor(MatchState state, DecisionRequest request, out int n)
    {
        n = 0;
        if (!IsQuestion(request) || !long.TryParse(request.AbilityId![Prefix.Length..], CultureInfo.InvariantCulture, out var raw)
            || state.Cards.TryGet(new CardInstanceId(raw)) is not { IsFaceDown: false, Zone.Kind: ZoneKind.Battlefield } card
            || card.Controller != request.Player || Of(state.Cards.GetDefinition(card.Id)) is not { } printed) return null;
        n = printed;
        return card;
    }

    /// <summary>
    /// The question is judged by its own shape, not by comparing its list with the table: creatures that arrive together (a mass
    /// blink) are asked about one after another, and an earlier answer or arrival changes who could be devoured. A list that had
    /// to stay equal refused every answer, "devour nothing" included, and the match stood still. An answer still names only
    /// offered cards (DecisionValidator); a creature that has left or changed sides meanwhile is simply not sacrificed, and a
    /// devour creature that has left devours nothing.
    /// </summary>
    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        if (!IsQuestion(request) || request.Player != PlayerOf(state, request) && PlayerOf(state, request) is not null
            || request.Kind != DecisionKind.ChooseCard || request.MinSelections != 0 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival || request.Options.Count == 0
            || request.Options.Any(option => option.Card is null) || request.MaxSelections != request.Options.Count
            || !request.Prompt.Contains(" is entering: sacrifice any number of other creatures (devour ", StringComparison.Ordinal))
            return DecisionValidation.Fail("That devour choice is no longer available.");
        return DecisionValidation.Ok;
    }

    private static PlayerId? PlayerOf(MatchState state, DecisionRequest request) =>
        long.TryParse(request.AbilityId![Prefix.Length..], CultureInfo.InvariantCulture, out var raw)
        && state.Cards.TryGet(new CardInstanceId(raw)) is { } card ? card.Controller : null;

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        if (CardFor(state, request, out var n) is not { } card)
        {
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            return DecisionValidation.Ok;
        }
        var legal = Candidates(state, card);
        var devoured = request.Options.Where(option => answer.SelectedOptionIds.Contains(option.Id)).Select(option => option.Card!.Value)
            .Where(legal.Contains).ToArray();
        if (devoured.Length > 0)
        {
            Sacrifices.Together(runtime, devoured);
            // An arrival question of a creature devoured before it was answered has nobody left to ask about: it is closed.
            ArrivalQuestions.CloseFor(state, devoured.Where(id => state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield }));
            runtime.AddCounter(card.Id, MagicCounters.PlusOnePlusOne, checked(n * devoured.Length));
            if (!card.HasTurnBound(DevouredKind))
                card.TurnBound.Add(new TurnBoundEffect(DevouredKind, null, null));
        }
        runtime.Log($"{state.Cards.GetDefinition(card.Id).Name} devours {devoured.Length} creature(s).");
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}

/// <summary>The questions asked as a permanent arrives (MagicRules.CommanderReturns' Offer calls), keyed "prefix:card id".</summary>
internal static class ArrivalQuestions
{
    private static readonly string[] Prefixes =
    [
        AsEntersLifePayment.Prefix, AsEntersReveal.Prefix, AsEntersColorChoice.Prefix, AsEntersBasicLandTypeChoice.Prefix, AsEntersCreatureTypeChoice.Prefix,
        PrimalClayForms.Prefix, EntryCounterChoice.Prefix, Devour.Prefix, Soulbond.Prefix,
    ];

    /// <summary>Removes the open arrival questions about these cards (they left the battlefield before they were answered).</summary>
    internal static void CloseFor(MatchState state, IEnumerable<CardInstanceId> cards)
    {
        var gone = cards.Select(id => id.Value.ToString(CultureInfo.InvariantCulture)).ToHashSet(StringComparer.Ordinal);
        if (gone.Count == 0) return;
        foreach (var request in state.PendingDecisions.ToArray())
            if (request.AbilityId is { } key && Prefixes.FirstOrDefault(prefix => key.StartsWith(prefix, StringComparison.Ordinal)) is { } found
                && gone.Contains(key[found.Length..]))
                state.RemovePendingDecision(request.Id);
    }
}
