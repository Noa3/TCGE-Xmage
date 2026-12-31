// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each player puts a creature card from their graveyard onto the
/// battlefield." (Exhume): in a paper game the choices are simultaneous; here
/// players choose in turn order starting with the caster (each choice is
/// final before the next player is asked, and creatures chosen earlier are
/// already on the battlefield — the order the simultaneous choice hides).
/// A sequential dispatcher process with progress in the question keys.
/// </summary>
internal sealed class ExhumeEffect : EffectComponent
{
    public override string Id => "magic:exhume-process";
    public override string Describe() =>
        "each player puts a creature card from their graveyard onto the battlefield";

    public override void Resolve(EffectContext context)
    {
        var order = Exhume.PlayerOrder(context.State, context.Controller);
        for (var seat = 0; seat < order.Count; seat++)
        {
            if (Exhume.Options(context.State, order[seat]).Length == 0) continue;
            Exhume.Ask(context.State, context.Runtime, context.Resolution.Id, order[seat], seat);
            return;
        }
        context.Log("No player has a creature card in their graveyard.");
    }
}

internal static class Exhume
{
    internal const string Prefix = "magic.exhume:";
    internal const string PromptText = "Put a creature card from your graveyard onto the battlefield.";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    /// <summary>Seat order starting with the caster (the simultaneous choice's turn order).</summary>
    internal static IReadOnlyList<PlayerId> PlayerOrder(MatchState state, PlayerId first)
    {
        var seats = state.Players.Select(player => player.Id).ToArray();
        var start = Array.IndexOf(seats, first);
        if (start < 0) return seats;
        return [.. seats.Skip(start), .. seats.Take(start)];
    }

    internal static DecisionOption[] Options(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order
            .Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature))
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToArray();

    internal static void Ask(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId player, int seat)
    {
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            PromptText, Options(state, player), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{seat}")));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyExhume(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Exhume choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(Exhume.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId)
            return DecisionValidation.Fail(unavailable);
        var order = Exhume.PlayerOrder(state, entry.Controller);
        if (seat < 0 || seat >= order.Count || request.Player != order[seat])
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var expected = Exhume.Options(state, request.Player);
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != Exhume.PromptText
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        void Complete()
        {
            state.PopStack();
            var program = entry.Resolution.Ability.Effects;
            var index = -1;
            for (var i = 0; i < program.Count; i++)
                if (program[i] is ExhumeEffect) { index = i; break; }
            var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
            if (remaining.Length > 0)
                ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            else
                CompleteResolution(state, entry, runtime);
        }

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var chosen = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
        runtime.MoveCard(chosen, ZoneId.Battlefield);
        runtime.Log(FormattableString.Invariant($"{state.Cards.GetDefinition(chosen).Name} is put onto the battlefield."));
        for (var next = seat + 1; next < order.Count; next++)
        {
            if (Exhume.Options(state, order[next]).Length == 0) continue;
            Exhume.Ask(state, runtime, entry.Resolution.Id, order[next], next);
            return DecisionValidation.Ok;
        }
        Complete();
        return DecisionValidation.Ok;
    }
}
