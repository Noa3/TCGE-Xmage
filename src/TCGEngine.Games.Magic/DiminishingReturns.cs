// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each player shuffles their hand and graveyard into their library. You exile the top ten
/// cards of your library. Then each player draws up to seven cards." (Diminishing Returns):
/// the shuffle-in and the exile happen on resolution; the draw choices are sequential in turn
/// order (a sequential dispatcher process, the Veteran Explorer pattern) — each player picks
/// how many cards (0 to seven, capped by their library) to draw.
/// </summary>
internal sealed class DiminishingReturnsEffect : EffectComponent
{
    public override string Id => "magic:diminishing-returns-process";
    public override string Describe() =>
        "each player shuffles their hand and graveyard into their library; exile the top ten cards of your library; each player draws up to seven cards";

    public override void Resolve(EffectContext context)
    {
        var state = context.State;
        foreach (var player in state.Players.Select(player => player.Id).ToArray())
        {
            var cards = state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
                .Concat(state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order).ToArray();
            foreach (var card in cards)
                context.Runtime.MoveCard(card, ZoneId.Of(ZoneKind.Library, state.Cards.Get(card).Owner));
            context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, player));
            context.Log($"{player} shuffles their hand and graveyard into their library.");
        }
        var top = state.Zone(ZoneId.Of(ZoneKind.Library, context.Controller)).Order.Take(10).ToArray();
        foreach (var card in top)
            context.Runtime.MoveCard(card, ZoneId.Of(ZoneKind.Exile, state.Cards.Get(card).Owner));
        context.Log($"{context.Controller} exiles the top ten cards of their library.");

        var order = DiminishingReturnsProcess.PlayerOrder(state, context.Controller);
        DiminishingReturnsProcess.AskNext(state, context.Runtime, context.Resolution.Id, order, 0);
    }
}

internal static class DiminishingReturnsProcess
{
    internal const string Prefix = "magic.diminishing-returns:";
    internal const string PromptText = "Draw up to seven cards: choose how many to draw.";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static IReadOnlyList<PlayerId> PlayerOrder(MatchState state, PlayerId first)
    {
        var seats = state.Players.Where(player => !player.HasLost).Select(player => player.Id).ToArray();
        var start = Array.IndexOf(seats, first);
        if (start < 0) return seats;
        return [.. seats.Skip(start), .. seats.Take(start)];
    }

    internal static DecisionOption[] NumberOptions(MatchState state, PlayerId player)
    {
        var maximum = Math.Min(7, state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Count);
        return Enumerable.Range(0, maximum + 1)
            .Select(n => new DecisionOption(n.ToString(CultureInfo.InvariantCulture),
                n.ToString(CultureInfo.InvariantCulture))).ToArray();
    }

    internal static void AskNext(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        IReadOnlyList<PlayerId> order, int seat)
    {
        if (seat >= order.Count) return;
        var player = order[seat];
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            PromptText, NumberOptions(state, player), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{seat}")));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyDiminishingReturns(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Diminishing Returns choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(DiminishingReturnsProcess.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId)
            return DecisionValidation.Fail(unavailable);
        var order = DiminishingReturnsProcess.PlayerOrder(state, entry.Controller);
        if (seat < 0 || seat >= order.Count || request.Player != order[seat])
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        if (request.Kind != DecisionKind.ChooseOne
            || request.Prompt != DiminishingReturnsProcess.PromptText
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(DiminishingReturnsProcess.NumberOptions(state, request.Player))
            || !int.TryParse(answer.SelectedOptionIds[0], NumberStyles.None, CultureInfo.InvariantCulture, out var chosen)
            || chosen < 0)
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (chosen > 0)
        {
            runtime.DrawCard(request.Player, chosen);
            runtime.Log(FormattableString.Invariant($"{request.Player} draws {chosen} cards."));
        }

        if (seat + 1 < order.Count)
        {
            DiminishingReturnsProcess.AskNext(state, runtime, entry.Resolution.Id, order, seat + 1);
            return DecisionValidation.Ok;
        }
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is DiminishingReturnsEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
