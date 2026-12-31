// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each player secretly chooses a number 0 or greater, then all players reveal those numbers
/// simultaneously and determine the highest and lowest numbers revealed this way. Wheel of
/// Misfortune deals damage equal to the highest number to each player who chose that number.
/// Each player who didn't choose the lowest number discards their hand, then draws seven
/// cards." (Wheel of Misfortune): a sequential dispatcher process — each player in turn order
/// picks a number (the official secret simultaneous choice is a sequential deviation), then
/// the reveal, damage, discards and draws happen. Numbers run 0..40 (the menu bound the
/// engine's other open-ended choices use).
/// </summary>
internal sealed class WheelOfMisfortuneEffect : EffectComponent
{
    public override string Id => "magic:wheel-of-misfortune-process";
    public override string Describe() =>
        "each player secretly chooses a number; the highest chooser takes that much damage; non-lowest choosers discard and draw seven";

    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Wheel of Misfortune is driven by the Magic rules module.");
}

internal static class WheelOfMisfortune
{
    internal const string Prefix = "magic.wheel-of-misfortune:";
    internal const string Prompt = "Choose a number 0 or greater:";
    internal const int MaxNumber = 40;
    internal const string Text = "Each player secretly chooses a number 0 or greater, then all players reveal those numbers simultaneously and determine the highest and lowest numbers revealed this way. Wheel of Misfortune deals damage equal to the highest number to each player who chose that number. Each player who didn't choose the lowest number discards their hand, then draws seven cards.";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static DecisionOption[] NumberOptions() =>
        Enumerable.Range(0, MaxNumber + 1)
            .Select(n => new DecisionOption(n.ToString(CultureInfo.InvariantCulture),
                n.ToString(CultureInfo.InvariantCulture))).ToArray();

    internal static IReadOnlyList<PlayerId> PlayerOrder(MatchState state, PlayerId first)
    {
        var seats = state.Players.Where(player => !player.HasLost).Select(player => player.Id).ToArray();
        var start = Array.IndexOf(seats, first);
        if (start < 0) return seats;
        return [.. seats.Skip(start), .. seats.Take(start)];
    }

    internal static bool AskNext(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        IReadOnlyList<PlayerId> order, int seat, IReadOnlyList<int> picks)
    {
        if (seat >= order.Count) return false;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), order[seat], DecisionKind.ChooseOne,
            Prompt, NumberOptions(), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{seat}:{string.Join(",", picks)}")));
        return true;
    }
}

public sealed partial class MagicRules
{
    private void StartWheelOfMisfortune(EffectContext context)
    {
        var order = WheelOfMisfortune.PlayerOrder(context.State, context.Controller);
        WheelOfMisfortune.AskNext(context.State, context.Runtime, context.Resolution.Id, order, 0, []);
    }

    private DecisionValidation ApplyWheelOfMisfortune(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Wheel of Misfortune choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(WheelOfMisfortune.Prefix.Length).Split(':');
        if (key.Length != 3
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId)
            return DecisionValidation.Fail(unavailable);
        var order = WheelOfMisfortune.PlayerOrder(state, entry.Controller);
        if (seat < 0 || seat >= order.Count || request.Player != order[seat])
            return DecisionValidation.Fail(unavailable);
        var picks = new List<int>();
        if (key[2].Length > 0)
        {
            foreach (var part in key[2].Split(','))
            {
                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var pick))
                    return DecisionValidation.Fail(unavailable);
                picks.Add(pick);
            }
        }
        if (picks.Count != seat) return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != WheelOfMisfortune.Prompt
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(WheelOfMisfortune.NumberOptions())
            || !int.TryParse(answer.SelectedOptionIds[0], NumberStyles.None, CultureInfo.InvariantCulture, out var chosen)
            || chosen is < 0 or > WheelOfMisfortune.MaxNumber)
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        picks.Add(chosen);

        if (WheelOfMisfortune.AskNext(state, runtime, entry.Resolution.Id, order, seat + 1, picks))
            return DecisionValidation.Ok;

        // Reveal: highest burns its choosers for that much; non-lowest choosers discard and draw seven.
        runtime.Log(FormattableString.Invariant(
            $"Revealed numbers: {string.Join(", ", order.Zip(picks, (player, pick) => FormattableString.Invariant($"{player} chose {pick}")))}."));
        var highest = picks.Max();
        var lowest = picks.Min();
        foreach (var (player, pick) in order.Zip(picks))
        {
            if (pick == highest && highest > 0 && state.TryGetPlayer(player, out var damaged) && !damaged.HasLost)
                runtime.DealDamageToPlayer(new PlayerDamage(entry.Resolution.Source, entry.Controller, player, highest));
        }
        foreach (var (player, pick) in order.Zip(picks))
        {
            if (pick == lowest || !state.TryGetPlayer(player, out var discarder) || discarder.HasLost) continue;
            var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray();
            if (hand.Length > 0) runtime.DiscardCardsTogether(hand);
            runtime.DrawCard(player, 7);
            runtime.Log(FormattableString.Invariant($"{player} discards their hand and draws seven cards."));
        }

        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is WheelOfMisfortuneEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
