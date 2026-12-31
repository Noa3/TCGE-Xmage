// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Each player discards a card" (Geier Reach Sanitarium, after each player draws):
/// every living player is asked in turn order, all questions opened at once; the resolution
/// resumes after the last answer (MagicRules.ApplyEachPlayerDiscard). Progress is derived
/// from the pending decisions themselves, so a snapshot restore needs no extra state.</summary>
public sealed class EachPlayerDiscardEffect(int count = 1) : EffectComponent
{
    public int Count { get; } = count >= 1 ? count : throw new ArgumentOutOfRangeException(nameof(count));
    public override string Id => $"each-player-discard:{Count}";
    public override string Describe() => Count == 1 ? "each player discards a card" : $"each player discards {Count} cards";

    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        foreach (var player in EachPlayerDiscard.SeatOrder(ctx.State))
        {
            if (ctx.State.Player(player).HasLost) continue;
            var hand = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order;
            if (hand.Count == 0) continue;
            var discardCount = Math.Min(Count, hand.Count);
            var options = hand.Select(id => new DecisionOption(
                id.Value.ToString(CultureInfo.InvariantCulture),
                ctx.State.Cards.GetDefinition(id).Name, id)).ToArray();
            ctx.Runtime.CreateDecision(new DecisionRequest(
                ctx.Runtime.NewDecisionId(), player, DecisionKind.ChooseCard,
                "Choose a card to discard.", options, discardCount, discardCount,
                EachPlayerDiscard.KeyFor(ctx.Resolution.Id, player))
            {
                MoveToZone = ZoneId.Of(ZoneKind.Graveyard, player),
            });
        }
    }
}

internal static class EachPlayerDiscard
{
    internal const string Prefix = "magic.each-player-discard:";
    internal const string Prompt = "Choose a card to discard.";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static string KeyFor(AbilityInstanceId resolution, PlayerId player) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:{player.Value}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static IEnumerable<PlayerId> SeatOrder(MatchState state)
    {
        var order = state.TurnOrder.ToArray();
        var start = Array.IndexOf(order, state.ActivePlayer);
        if (start < 0) start = 0;
        for (var offset = 0; offset < order.Length; offset++)
            yield return order[(start + offset) % order.Length];
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyEachPlayerDiscard(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That discard choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(EachPlayerDiscard.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId
            || request.AbilityId != EachPlayerDiscard.KeyFor(entry.Resolution.Id, new PlayerId(seat))
            || request.Player != new PlayerId(seat))
            return DecisionValidation.Fail(unavailable);
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is EachPlayerDiscardEffect) { index = i; break; }
        if (index < 0) return DecisionValidation.Fail(unavailable);
        var handOptions = state.Zone(ZoneId.Of(ZoneKind.Hand, request.Player)).Order
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToArray();
        if (request.Kind != DecisionKind.ChooseCard || request.MinSelections < 1
            || request.MinSelections != request.MaxSelections || request.RequiresOrdering
            || request.MoveToZone != ZoneId.Of(ZoneKind.Graveyard, request.Player) || request.TapOnArrival
            || request.Prompt != EachPlayerDiscard.Prompt
            || !request.Options.SequenceEqual(handOptions))
            return DecisionValidation.Fail(unavailable);
        var validation = DiscardRequest.Validate(state, request, answer);
        if (!validation.Success) return validation;
        foreach (var optionId in answer.SelectedOptionIds)
        {
            var id = request.Options.Single(option => option.Id == optionId).Card!.Value;
            runtime.MoveCard(id, ZoneId.Of(ZoneKind.Graveyard, request.Player));
        }
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        // Library of Leng: each discarded card may go on top of the library instead.
        OfferLibraryOfLengPutBack(state, request, answer, runtime);
        if (state.PendingDecisions.Any(question => question.AbilityId?.StartsWith(
                EachPlayerDiscard.KeyPrefix(entry.Resolution.Id), StringComparison.Ordinal) == true))
            return DecisionValidation.Ok;
        state.PopStack();
        var remaining = program.Skip(index + 1).ToArray();
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
