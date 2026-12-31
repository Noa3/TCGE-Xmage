// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each player sacrifices four lands. Wildfire deals 4 damage to each
/// creature." (Wildfire): players choose their four lands in turn order
/// starting with the caster (each choice is final before the next player is
/// asked — a sequential deviation from the simultaneous choice), then every
/// creature takes 4 damage. A player with fewer than four lands sacrifices
/// all of them.
/// </summary>
internal sealed class WildfireEffect : EffectComponent
{
    public override string Id => "magic:wildfire-process";
    public override string Describe() =>
        "each player sacrifices four lands; deals 4 damage to each creature";

    public override void Resolve(EffectContext context)
    {
        var order = Wildfire.PlayerOrder(context.State, context.Controller);
        for (var seat = 0; seat < order.Count; seat++)
        {
            if (Wildfire.Wanted(context.State, order[seat]) == 0) continue;
            Wildfire.Ask(context.State, context.Runtime, context.Resolution.Id, order[seat], seat);
            return;
        }
        Wildfire.DealDamage(context.State, context.Runtime, context.Resolution.Source, context.Controller);
    }
}

internal static class Wildfire
{
    internal const string Prefix = "magic.wildfire:";
    internal const string PromptText = "Sacrifice four lands.";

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
            .Where(card => card.Controller == player && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal static int Wanted(MatchState state, PlayerId player) =>
        Math.Min(4, Options(state, player).Length);

    internal static void Ask(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId player, int seat)
    {
        var wanted = Wanted(state, player);
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseCard,
            PromptText, Options(state, player), wanted, wanted,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{seat}")));
    }

    internal static void DealDamage(MatchState state, IEffectRuntime runtime, CardInstanceId source, PlayerId controller)
    {
        var creatures = state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        foreach (var creature in creatures)
            MagicRules.DealSourceDamageToPermanent(state, runtime, source, creature, 4, "Wildfire");
        runtime.Log(FormattableString.Invariant($"Wildfire deals 4 damage to each creature ({creatures.Length} creature(s))."));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyWildfire(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Wildfire choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(Wildfire.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId)
            return DecisionValidation.Fail(unavailable);
        var order = Wildfire.PlayerOrder(state, entry.Controller);
        if (seat < 0 || seat >= order.Count || request.Player != order[seat])
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var expected = Wildfire.Options(state, request.Player);
        var wanted = Wildfire.Wanted(state, request.Player);
        if (request.Kind != DecisionKind.ChooseCard || request.Prompt != Wildfire.PromptText
            || request.MinSelections != wanted || request.MaxSelections != wanted || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var chosen = request.Options.Where(option => answer.SelectedOptionIds.Contains(option.Id))
            .Select(option => option.Card!.Value).ToArray();
        runtime.SacrificePermanentsTogether(chosen);
        runtime.Log(FormattableString.Invariant($"{request.Player} sacrifices {chosen.Length} land(s) to Wildfire."));
        for (var next = seat + 1; next < order.Count; next++)
        {
            if (Wildfire.Wanted(state, order[next]) == 0) continue;
            Wildfire.Ask(state, runtime, entry.Resolution.Id, order[next], next);
            return DecisionValidation.Ok;
        }
        Wildfire.DealDamage(state, runtime, entry.SourceCard, entry.Controller);
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is WildfireEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
