// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Hunted Wumpus enters the battlefield, each other player may put a
/// creature card from their hand onto the battlefield." (Hunted Wumpus):
/// each other player in turn order from the controller is asked whether to
/// put one of their hand's creature cards onto the battlefield (or decline);
/// a sequential dispatcher process with progress in the question keys.
/// </summary>
internal static class HuntedWumpusTriggers
{
    internal static string TextFor(string name) =>
        $"When {name} enters the battlefield, each other player may put a creature card from their hand onto the battlefield.";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index) =>
        text.Trim() == TextFor(card.Name)
            ? new TriggeredAbility($"{card.Id}:event{index}", $"{card.Name} enters", TriggerType.OnEnterBattlefield,
                [], [], [new HuntedWumpusEffect()], text.Trim(), [])
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
            NeedsOnBattlefield: true, Step.Length: 0, Effects: [HuntedWumpusEffect] }
        && ability.Text == TextFor(definition.Name);
}

internal sealed class HuntedWumpusEffect : EffectComponent
{
    public override string Id => "magic:hunted-wumpus-process";
    public override string Describe() =>
        "each other player may put a creature card from their hand onto the battlefield";

    public override void Resolve(EffectContext context)
    {
        var order = Wumpus.PlayerOrder(context.State, context.Controller);
        for (var seat = 0; seat < order.Count; seat++)
        {
            if (Wumpus.AskNext(context.State, context.Runtime, context.Resolution.Id, order, seat)) return;
        }
        context.Log("No other player puts a creature card onto the battlefield.");
    }
}

internal static class Wumpus
{
    internal const string Prefix = "magic.hunted-wumpus:";
    internal const string PromptText = "Put a creature card from your hand onto the battlefield?";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    /// <summary>Seat order of the other players, starting after the controller (each other player).</summary>
    internal static IReadOnlyList<PlayerId> PlayerOrder(MatchState state, PlayerId first)
    {
        var seats = state.Players.Select(player => player.Id).ToArray();
        var start = Array.IndexOf(seats, first);
        if (start < 0) return seats;
        return [.. seats.Skip(start + 1), .. seats.Take(start)];
    }

    internal static DecisionOption[] Options(MatchState state, PlayerId player)
    {
        var options = state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
            .Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature))
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToList();
        options.Add(new DecisionOption(DecisionOptions.Decline, "Decline"));
        return options.ToArray();
    }

    /// <summary>Asks this seat its may-put question; false when they hold no creature card.</summary>
    internal static bool AskNext(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        IReadOnlyList<PlayerId> order, int seat)
    {
        var player = order[seat];
        var options = Options(state, player);
        if (options.Length <= 1) return false;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            PromptText, options, 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{seat}")));
        return true;
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyHuntedWumpus(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Hunted Wumpus choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(Wumpus.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId)
            return DecisionValidation.Fail(unavailable);
        var order = Wumpus.PlayerOrder(state, entry.Controller);
        if (seat < 0 || seat >= order.Count || request.Player != order[seat] || request.Player == entry.Controller)
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var expected = Wumpus.Options(state, request.Player);
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != Wumpus.PromptText
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var selected = answer.SelectedOptionIds[0];
        if (selected != DecisionOptions.Decline)
        {
            var chosen = request.Options.Single(option => option.Id == selected).Card!.Value;
            runtime.MoveCard(chosen, ZoneId.Battlefield);
            runtime.Log(FormattableString.Invariant($"{request.Player} puts {state.Cards.GetDefinition(chosen).Name} onto the battlefield."));
        }
        else
        {
            runtime.Log(FormattableString.Invariant($"{request.Player} declines to put a creature card onto the battlefield."));
        }
        for (var next = seat + 1; next < order.Count; next++)
        {
            if (Wumpus.AskNext(state, runtime, entry.Resolution.Id, order, next))
                return DecisionValidation.Ok;
        }
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is HuntedWumpusEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
