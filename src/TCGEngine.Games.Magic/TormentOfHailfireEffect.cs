// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Repeat the following process X times. Each opponent loses 3 life unless they
/// sacrifice a nonland permanent or discards a card." (Torment of Hailfire): one routed
/// question per opponent per repetition, in turn order; the entry waits on the stack
/// between answers (MagicRules.ApplyTormentOfHailfire), progress carried by the question
/// key itself.</summary>
internal sealed class TormentOfHailfireEffect : EffectComponent
{
    public override string Id => "magic:torment-of-hailfire-repeat";
    public override string Describe() =>
        "repeat the following process X times: each opponent loses 3 life unless they sacrifice a nonland permanent or discard a card";

    public override void Resolve(EffectContext context)
    {
        var x = new AnnouncedXValue().Amount(context.State, context.Resolution);
        var opponents = TormentOfHailfire.OpponentsInOrder(context.State, context.Controller);
        if (x <= 0 || opponents.Count == 0) return;
        TormentOfHailfire.Ask(context.State, context.Runtime, context.Resolution.Id, 0, opponents[0]);
    }
}

internal static class TormentOfHailfire
{
    internal const string Prefix = "magic.torment-of-hailfire:";
    internal const string LoseId = "lose-3-life";
    internal const string Prompt = "Sacrifice a nonland permanent or discard a card, or lose 3 life?";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static string KeyFor(AbilityInstanceId resolution, int iteration, PlayerId player) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:{iteration}:{player.Value}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static IReadOnlyList<PlayerId> OpponentsInOrder(MatchState state, PlayerId controller)
    {
        var order = state.TurnOrder.ToArray();
        var start = Array.IndexOf(order, state.ActivePlayer);
        if (start < 0) start = 0;
        var result = new List<PlayerId>();
        for (var offset = 0; offset < order.Length; offset++)
        {
            var player = order[(start + offset) % order.Length];
            if (player != controller && !state.Player(player).HasLost) result.Add(player);
        }
        return result;
    }

    internal static DecisionOption[] OptionsFor(MatchState state, PlayerId player)
    {
        var options = new List<DecisionOption>();
        foreach (var card in state.Battlefields.Where(c => c.Controller == player
                     && !MagicRules.HasCurrentType(state, c.Id, MagicCardTypes.Land)))
            options.Add(new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                "Sacrifice " + state.Cards.GetDefinition(card.Id).Name, card.Id));
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order)
            options.Add(new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                "Discard " + state.Cards.GetDefinition(id).Name, id));
        options.Add(new DecisionOption(LoseId, "Lose 3 life"));
        return options.ToArray();
    }

    internal static void Ask(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, int iteration, PlayerId player) =>
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            Prompt, OptionsFor(state, player), 1, 1, KeyFor(resolution, iteration, player)));
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyTormentOfHailfire(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That sacrifice-or-discard choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(TormentOfHailfire.Prefix.Length).Split(':');
        if (key.Length != 3
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var iteration)
            || !int.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId
            || request.AbilityId != TormentOfHailfire.KeyFor(entry.Resolution.Id, iteration, new PlayerId(seat))
            || request.Player != new PlayerId(seat)
            || iteration < 0)
            return DecisionValidation.Fail(unavailable);
        var x = new AnnouncedXValue().Amount(state, entry.Resolution);
        if (iteration >= x) return DecisionValidation.Fail(unavailable);
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != TormentOfHailfire.Prompt
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(TormentOfHailfire.OptionsFor(state, request.Player)))
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (answer.SelectedOptionIds is [TormentOfHailfire.LoseId])
        {
            runtime.LoseLife(request.Player, 3);
            runtime.Log($"{request.Player} loses 3 life.");
        }
        else
        {
            var chosen = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
            if (state.Cards.TryGet(chosen) is not { } held) return DecisionValidation.Fail(unavailable);
            if (held.Zone.Kind == ZoneKind.Battlefield)
            {
                runtime.SacrificePermanentsTogether([chosen]);
                runtime.Log($"{request.Player} sacrifices {state.Cards.GetDefinition(chosen).Name}.");
            }
            else
            {
                runtime.MoveCard(chosen, ZoneId.Of(ZoneKind.Graveyard, request.Player));
                runtime.Log($"{request.Player} discards {state.Cards.GetDefinition(chosen).Name}.");
                // Library of Leng: a discarded card may go on top of the library instead.
                OfferLibraryOfLengPutBack(state, request, answer, runtime);
            }
        }
        var opponents = TormentOfHailfire.OpponentsInOrder(state, entry.Controller);
        var seatIndex = -1;
        for (var i = 0; i < opponents.Count; i++)
            if (opponents[i] == request.Player) { seatIndex = i; break; }
        var nextIteration = iteration;
        PlayerId? next = null;
        if (seatIndex >= 0 && seatIndex + 1 < opponents.Count)
            next = opponents[seatIndex + 1];
        else if (iteration + 1 < x && opponents.Count > 0)
        {
            nextIteration = iteration + 1;
            next = opponents[0];
        }
        if (next is { } nextPlayer)
        {
            TormentOfHailfire.Ask(state, runtime, entry.Resolution.Id, nextIteration, nextPlayer);
            return DecisionValidation.Ok;
        }
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is TormentOfHailfireEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
