// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Veteran Explorer dies, each player may search their library for up to two basic
/// land cards and put them onto the battlefield. Then each player who searched their library
/// this way shuffles it.": players search in turn order starting with the trigger's
/// controller (each search final before the next player is asked — a sequential deviation
/// from the simultaneous search), then searched libraries shuffle. A sequential dispatcher
/// process with progress in the question keys (the Plaguecrafter pattern).
/// </summary>
internal static class VeteranExplorerTriggers
{
    internal static string TextFor(string name) =>
        $"When {name} dies, each player may search their library for up to two basic land cards and put them onto the battlefield. Then each player who searched their library this way shuffles it.";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index) =>
        text.Trim() == TextFor(card.Name)
            ? new TriggeredAbility($"{card.Id}:event{index}", $"When {card.Name} dies", TriggerType.OnDestroyed,
                [], [], [new VeteranExplorerEffect()], text.Trim(), [new DiesAsItselfCondition()],
                needsOnBattlefield: true, step: "")
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDestroyed, Costs.Count: 0, Targets.Count: 0,
            Conditions: [DiesAsItselfCondition], NeedsOnBattlefield: true, Step.Length: 0, Effects: [VeteranExplorerEffect] }
        && ability.Text == TextFor(definition.Name);
}

internal sealed class VeteranExplorerEffect : EffectComponent
{
    public override string Id => "magic:veteran-explorer-process";
    public override string Describe() =>
        "each player may search their library for up to two basic land cards and put them onto the battlefield; searched libraries shuffle";

    public override void Resolve(EffectContext context)
    {
        var order = VeteranExplorerProcess.PlayerOrder(context.State, context.Controller);
        for (var seat = 0; seat < order.Count; seat++)
        {
            if (VeteranExplorerProcess.AskNext(context.State, context.Runtime, context.Resolution.Id, order, seat, 0)) return;
        }
        context.Log("No player searched their library.");
    }
}

internal static class VeteranExplorerProcess
{
    internal const string Prefix = "magic.veteran-explorer:";
    internal const string PromptText = "Search your library for up to two basic land cards and put them onto the battlefield.";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static IReadOnlyList<PlayerId> PlayerOrder(MatchState state, PlayerId first)
    {
        var seats = state.Players.Select(player => player.Id).ToArray();
        var start = Array.IndexOf(seats, first);
        if (start < 0) return seats;
        return [.. seats.Skip(start), .. seats.Take(start)];
    }

    internal static DecisionOption[] BasicLandOptions(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order
            .Where(id =>
            {
                var definition = state.Cards.GetDefinition(id);
                return definition.HasType(MagicCardTypes.Land) && definition.HasType("Basic");
            })
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)).ToArray();

    /// <summary>Asks this seat its search question; false when their library has no basic land.</summary>
    internal static bool AskNext(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        IReadOnlyList<PlayerId> order, int seat, int searchedMask)
    {
        var player = order[seat];
        var options = BasicLandOptions(state, player);
        if (options.Length == 0) return false;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseCard,
            PromptText, options, 0, Math.Min(2, options.Length),
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{seat}:{searchedMask}")));
        return true;
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyVeteranExplorer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Veteran Explorer choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(VeteranExplorerProcess.Prefix.Length).Split(':');
        if (key.Length != 3
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || !int.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var searchedMask)
            || entry.Resolution.Id.Value != resolutionId)
            return DecisionValidation.Fail(unavailable);
        var order = VeteranExplorerProcess.PlayerOrder(state, entry.Controller);
        if (seat < 0 || seat >= order.Count || request.Player != order[seat])
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var expected = VeteranExplorerProcess.BasicLandOptions(state, request.Player);
        if (request.Kind != DecisionKind.ChooseCard
            || request.Prompt != VeteranExplorerProcess.PromptText
            || request.MinSelections != 0 || request.MaxSelections != Math.Min(2, expected.Length) || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var chosen = answer.SelectedOptionIds
            .Select(id => request.Options.Single(option => option.Id == id).Card!.Value).ToArray();
        foreach (var land in chosen)
        {
            runtime.MoveCard(land, ZoneId.Battlefield);
            runtime.Log(FormattableString.Invariant($"{request.Player} puts {state.Cards.GetDefinition(land).Name} onto the battlefield."));
        }
        if (chosen.Length > 0) searchedMask |= 1 << seat;

        for (var next = seat + 1; next < order.Count; next++)
        {
            if (VeteranExplorerProcess.AskNext(state, runtime, entry.Resolution.Id, order, next, searchedMask))
                return DecisionValidation.Ok;
        }
        for (var searched = 0; searched < order.Count; searched++)
            if ((searchedMask & (1 << searched)) != 0)
                runtime.Shuffle(ZoneId.Of(ZoneKind.Library, order[searched]));
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is VeteranExplorerEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
