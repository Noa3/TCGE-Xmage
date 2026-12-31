// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Search your library and graveyard for five cards and exile the rest. Put the chosen
/// cards on top of your library in any order. You lose half your life, rounded up."
/// (Doomsday): a sequential dispatcher process — choose five from library and graveyard,
/// exile every other card there, order the five on top, then lose half your life. A
/// commander found among the exiled cards is not asked about (documented deviation; the
/// type is census-listed in CommanderMoveGate and absent from the Oathbreaker gate, so
/// Oathbreaker matches refuse the card).
/// </summary>
internal sealed class DoomsdayEffect : EffectComponent
{
    public override string Id => "magic:doomsday-process";
    public override string Describe() =>
        "search your library and graveyard for five cards, exile the rest, put the chosen cards on top of your library in any order, then lose half your life, rounded up";

    public override void Resolve(EffectContext context)
    {
        if (Doomsday.OptionsFor(context.State, context.Controller).Length == 0)
        {
            EffectExecutor.Execute(new LoseHalfLifeEffect(LoseHalfLifeEffect.You), context);
            return;
        }
        Doomsday.AskChoose(context.State, context.Runtime, context.Resolution.Id, context.Controller);
    }
}

internal static class Doomsday
{
    internal const string Prefix = "magic.doomsday:";
    internal const string ChoosePrompt = "Choose five cards from your library and graveyard:";
    internal const string OrderPrompt = "Put the chosen cards on top of your library in any order (first chosen on top):";

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static DecisionOption[] OptionsFor(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order
            .Concat(state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order)
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name + (state.Cards.Get(id).Zone.Kind == ZoneKind.Graveyard ? " (graveyard)" : ""), id))
            .ToArray();

    internal static void AskChoose(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId player)
    {
        var options = OptionsFor(state, player);
        var count = Math.Min(5, options.Length);
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseCard,
            ChoosePrompt, options, count, count,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:0:-")));
    }

    private static void AskOrder(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        PlayerId player, IReadOnlyList<CardInstanceId> chosen) =>
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseCard,
            OrderPrompt,
            chosen.Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToArray(),
            chosen.Count, chosen.Count,
            FormattableString.Invariant(
                $"{Prefix}{resolution.Value}:1:{string.Join(",", chosen.Select(id => id.Value.ToString(CultureInfo.InvariantCulture)))}"))
        { RequiresOrdering = true });
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyDoomsday(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Doomsday choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var parts = request.AbilityId!.Substring(Doomsday.Prefix.Length).Split(':');
        if (parts.Length != 3
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || entry.Resolution.Id.Value != resolutionId
            || request.Player != entry.Controller)
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        void Complete()
        {
            state.PopStack();
            var program = entry.Resolution.Ability.Effects;
            var index = -1;
            for (var i = 0; i < program.Count; i++)
                if (program[i] is DoomsdayEffect) { index = i; break; }
            var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
            if (remaining.Length > 0)
                ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            else
                CompleteResolution(state, entry, runtime);
        }

        if (parts[1] == "0")
        {
            var options = Doomsday.OptionsFor(state, request.Player);
            var count = Math.Min(5, options.Length);
            if (request.Kind != DecisionKind.ChooseCard || request.Prompt != Doomsday.ChoosePrompt
                || request.MinSelections != count || request.MaxSelections != count || request.RequiresOrdering
                || request.MoveToZone is not null || request.TapOnArrival
                || !request.Options.SequenceEqual(options))
                return DecisionValidation.Fail(unavailable);
            state.RemovePendingDecision(request.Id);
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            var chosen = answer.SelectedOptionIds
                .Select(id => request.Options.Single(option => option.Id == id).Card!.Value).ToHashSet();
            foreach (var id in options.Select(option => option.Card!.Value).Where(id => !chosen.Contains(id)))
                runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, request.Player));
            var ordered = answer.SelectedOptionIds
                .Select(id => request.Options.Single(option => option.Id == id).Card!.Value).ToArray();
            if (ordered.Length > 1)
            {
                var orderId = runtime.NewDecisionId();
                entry.Resolution.SuspendForDecision(orderId);
                runtime.CreateDecision(new DecisionRequest(orderId, request.Player, DecisionKind.ChooseCard,
                    Doomsday.OrderPrompt,
                    ordered.Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                        state.Cards.GetDefinition(id).Name, id)).ToArray(),
                    ordered.Length, ordered.Length,
                    FormattableString.Invariant(
                        $"{Doomsday.Prefix}{entry.Resolution.Id.Value}:1:{string.Join(",", ordered.Select(id => id.Value.ToString(CultureInfo.InvariantCulture)))}"))
                { RequiresOrdering = true });
            }
            else
            {
                foreach (var id in ordered) runtime.MoveCardToLibraryTop(id, request.Player);
                EffectExecutor.Execute(new LoseHalfLifeEffect(LoseHalfLifeEffect.You),
                    new EffectContext(state, entry.Controller, entry.Resolution, runtime));
                Complete();
            }
            return DecisionValidation.Ok;
        }
        if (parts[1] == "1")
        {
            var chosen = parts[2].Split(',').Select(text =>
                long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? new CardInstanceId(value) : default).ToArray();
            if (request.Kind != DecisionKind.ChooseCard || request.Prompt != Doomsday.OrderPrompt
                || !request.RequiresOrdering || request.MinSelections != chosen.Length || request.MaxSelections != chosen.Length
                || request.MoveToZone is not null || request.TapOnArrival
                || chosen.Any(id => !id.IsValid)
                || !request.Options.Select(option => option.Card!.Value).ToHashSet().SetEquals(chosen))
                return DecisionValidation.Fail(unavailable);
            state.RemovePendingDecision(request.Id);
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            var ordered = answer.SelectedOptionIds
                .Select(id => request.Options.Single(option => option.Id == id).Card!.Value).ToArray();
            for (var i = ordered.Length - 1; i >= 0; i--)
                runtime.MoveCardToLibraryTop(ordered[i], request.Player);
            EffectExecutor.Execute(new LoseHalfLifeEffect(LoseHalfLifeEffect.You),
                new EffectContext(state, entry.Controller, entry.Resolution, runtime));
            Complete();
            return DecisionValidation.Ok;
        }
        return DecisionValidation.Fail(unavailable);
    }
}
