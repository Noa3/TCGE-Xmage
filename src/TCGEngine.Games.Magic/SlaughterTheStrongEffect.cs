// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each player chooses any number of creatures they control with total
/// power 4 or less, then sacrifices all other creatures they control."
/// (Slaughter the Strong; Destined Confrontation): players choose in turn
/// order starting with the caster (each choice final before the next player
/// is asked — a sequential deviation from the simultaneous choice), the
/// chosen creatures stay, and everything else they control is sacrificed.
/// </summary>
internal sealed class SlaughterTheStrongEffect : EffectComponent
{
    public override string Id => "magic:slaughter-the-strong-process";
    public override string Describe() =>
        "each player chooses creatures with total power 4 or less to keep, then sacrifices all other creatures they control";

    public override void Resolve(EffectContext context)
    {
        var order = Slaughter.PlayerOrder(context.State, context.Controller);
        for (var seat = 0; seat < order.Count; seat++)
        {
            if (Slaughter.Options(context.State, order[seat]).Length == 0) continue;
            Slaughter.Ask(context.State, context.Runtime, context.Resolution.Id, order[seat], seat);
            return;
        }
        context.Log("No player controls any creatures.");
    }
}

internal static class Slaughter
{
    internal const string Prefix = "magic.slaughter-the-strong:";
    internal const string PromptText = "Choose creatures with total power 4 or less to keep.";
    internal const int PowerLimit = 4;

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

    internal static DecisionOption[] Options(MatchState state, PlayerId player) =>
        state.Battlefields
            .Where(card => card.Controller == player && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal static void Ask(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId player, int seat)
    {
        var options = Options(state, player);
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseCard,
            PromptText, options, 0, options.Length,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{seat}")));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplySlaughterTheStrong(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(Slaughter.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId)
            return DecisionValidation.Fail(unavailable);
        var order = Slaughter.PlayerOrder(state, entry.Controller);
        if (seat < 0 || seat >= order.Count || request.Player != order[seat])
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var expected = Slaughter.Options(state, request.Player);
        var kept = request.Options.Where(option => answer.SelectedOptionIds.Contains(option.Id))
            .Select(option => option.Card!.Value).ToArray();
        var totalPower = kept.Sum(id => PowerOf(state, state.Cards.Get(id)));
        if (request.Kind != DecisionKind.ChooseCard || request.Prompt != Slaughter.PromptText
            || request.MinSelections != 0 || request.MaxSelections != expected.Length || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected) || totalPower > Slaughter.PowerLimit)
            return DecisionValidation.Fail(totalPower > Slaughter.PowerLimit
                ? "The chosen creatures have total power more than 4." : unavailable);

        void Complete()
        {
            state.PopStack();
            var program = entry.Resolution.Ability.Effects;
            var index = -1;
            for (var i = 0; i < program.Count; i++)
                if (program[i] is SlaughterTheStrongEffect) { index = i; break; }
            var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
            if (remaining.Length > 0)
                ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            else
                CompleteResolution(state, entry, runtime);
        }

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var victims = expected.Select(option => option.Card!.Value)
            .Where(id => !kept.Contains(id)).ToArray();
        if (victims.Length > 0)
            runtime.SacrificePermanentsTogether(victims);
        runtime.Log(FormattableString.Invariant($"{request.Player} keeps creatures of total power {totalPower} and sacrifices {victims.Length} creature(s)."));
        for (var next = seat + 1; next < order.Count; next++)
        {
            if (Slaughter.Options(state, order[next]).Length == 0) continue;
            Slaughter.Ask(state, runtime, entry.Resolution.Id, order[next], next);
            return DecisionValidation.Ok;
        }
        Complete();
        return DecisionValidation.Ok;
    }
}
