// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each player searches their library for a basic land card, puts it onto the battlefield,
/// then shuffles their library." (Field of Ruin, after the destruction): players search in
/// turn order starting with the ability's controller, then searched libraries shuffle. A
/// sequential dispatcher process with progress in the question keys (the Veteran Explorer
/// pattern), narrowed to one basic land per player.
/// </summary>
internal sealed class FieldOfRuinEffect : EffectComponent
{
    public override string Id => "magic:field-of-ruin-process";
    public override string Describe() =>
        "each player searches their library for a basic land card and puts it onto the battlefield; searched libraries shuffle";

    public override void Resolve(EffectContext context)
    {
        var order = FieldOfRuinProcess.PlayerOrder(context.State, context.Controller);
        for (var seat = 0; seat < order.Count; seat++)
        {
            if (FieldOfRuinProcess.AskNext(context.State, context.Runtime, context.Resolution.Id, order, seat, 0)) return;
        }
        context.Log("No player searched their library.");
    }
}

internal static class FieldOfRuinProcess
{
    internal const string Prefix = "magic.field-of-ruin:";
    internal const string PromptText = "Search your library for a basic land card and put it onto the battlefield.";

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
            PromptText, options, 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{seat}:{searchedMask}")));
        return true;
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyFieldOfRuin(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Field of Ruin choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(FieldOfRuinProcess.Prefix.Length).Split(':');
        if (key.Length != 3
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || !int.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var searchedMask)
            || entry.Resolution.Id.Value != resolutionId)
            return DecisionValidation.Fail(unavailable);
        var order = FieldOfRuinProcess.PlayerOrder(state, entry.Controller);
        if (seat < 0 || seat >= order.Count || request.Player != order[seat])
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var expected = FieldOfRuinProcess.BasicLandOptions(state, request.Player);
        if (request.Kind != DecisionKind.ChooseCard
            || request.Prompt != FieldOfRuinProcess.PromptText
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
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
            if (FieldOfRuinProcess.AskNext(state, runtime, entry.Resolution.Id, order, next, searchedMask))
                return DecisionValidation.Ok;
        }
        for (var searched = 0; searched < order.Count; searched++)
            if ((searchedMask & (1 << searched)) != 0)
                runtime.Shuffle(ZoneId.Of(ZoneKind.Library, order[searched]));
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is FieldOfRuinEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
