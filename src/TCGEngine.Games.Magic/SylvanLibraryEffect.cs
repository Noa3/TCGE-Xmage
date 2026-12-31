// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "At the beginning of your draw step, you may draw two additional cards. If you do,
/// choose two cards in your hand drawn this turn. For each of those cards, pay 4 life or
/// put the card on top of your library." (Sylvan Library): a sequential dispatcher
/// process — may-draw question, choose-two question, then one pay-or-top question per
/// chosen card — with progress carried by the question keys. Cards drawn this turn are
/// stamped in MagicRules.OnCardDrawn (the same phase gate as the drawn-count mirror).
/// </summary>
internal sealed class SylvanLibraryEffect : EffectComponent
{
    public override string Id => "magic:sylvan-library-process";
    public override string Describe() =>
        "you may draw two additional cards; if you do, choose two cards drawn this turn and for each pay 4 life or put it on top of your library";

    public override void Resolve(EffectContext context)
    {
        SylvanLibrary.AskMayDraw(context.State, context.Runtime, context.Resolution.Id);
    }
}

internal static class SylvanLibrary
{
    internal const string Prefix = "magic.sylvan-library:";
    internal const string DrawnKindPrefix = "magic.drawn-this-turn:";
    internal const string YesId = "yes";
    internal const string NoId = "no";
    internal const string PayId = "pay-4-life";
    internal const string TopId = "put-on-top";

    internal static string DrawnKind(int turn) => FormattableString.Invariant($"{DrawnKindPrefix}{turn}");

    internal static bool WasDrawnThisTurn(MatchState state, CardInstance card) =>
        card.TurnBound.Any(effect => effect.Kind == DrawnKind(state.TurnNumber));

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static void AskMayDraw(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution) =>
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), state.ActivePlayer, DecisionKind.ChooseOne,
            "Draw two additional cards?",
            [new DecisionOption(YesId, "Draw two additional cards"),
             new DecisionOption(NoId, "Do not draw")],
            1, 1, FormattableString.Invariant($"{Prefix}{resolution.Value}:0:0:0")));

    internal static void AskChooseTwo(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution)
    {
        var player = state.ActivePlayer;
        var options = state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
            .Where(id => state.Cards.TryGet(id) is { } card && WasDrawnThisTurn(state, card))
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToArray();
        var count = Math.Min(2, options.Length);
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseCard,
            "Choose two cards drawn this turn.", options, count, count,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:1:0:0")));
    }

    internal static DecisionOption[] PayOrTopOptions(MatchState state, PlayerId player, CardInstanceId card)
    {
        var options = new List<DecisionOption>();
        if (state.Player(player).Life >= 4)
            options.Add(new DecisionOption(PayId, "Pay 4 life (keep in hand)"));
        options.Add(new DecisionOption(TopId, "Put on top of your library"));
        return options.ToArray();
    }

    internal static void AskPayOrTop(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        int phase, CardInstanceId card, CardInstanceId other)
    {
        var player = state.ActivePlayer;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            FormattableString.Invariant($"For {state.Cards.GetDefinition(card).Name}: pay 4 life or put it on top of your library?"),
            PayOrTopOptions(state, player, card), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{phase}:{card.Value}:{other.Value}")));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplySylvanLibrary(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Sylvan Library choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(SylvanLibrary.Prefix.Length).Split(':');
        if (key.Length != 4
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var phase)
            || !long.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var first)
            || !long.TryParse(key[3], NumberStyles.None, CultureInfo.InvariantCulture, out var second)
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
                if (program[i] is SylvanLibraryEffect) { index = i; break; }
            var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
            if (remaining.Length > 0)
                ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            else
                CompleteResolution(state, entry, runtime);
        }

        switch (phase)
        {
            case 0:
            {
                if (request.Kind != DecisionKind.ChooseOne || request.Prompt != "Draw two additional cards?"
                    || request.Options.Count != 2 || request.Options[0].Id != SylvanLibrary.YesId
                    || request.Options[1].Id != SylvanLibrary.NoId
                    || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
                    || request.MoveToZone is not null || request.TapOnArrival)
                    return DecisionValidation.Fail(unavailable);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                if (answer.SelectedOptionIds is [SylvanLibrary.NoId]) { Complete(); return DecisionValidation.Ok; }
                runtime.DrawCard(request.Player, 2);
                SylvanLibrary.AskChooseTwo(state, runtime, entry.Resolution.Id);
                return DecisionValidation.Ok;
            }
            case 1:
            {
                var drawn = state.Zone(ZoneId.Of(ZoneKind.Hand, request.Player)).Order
                    .Where(id => state.Cards.TryGet(id) is { } card && SylvanLibrary.WasDrawnThisTurn(state, card))
                    .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                        state.Cards.GetDefinition(id).Name, id)).ToArray();
                var count = Math.Min(2, drawn.Length);
                if (request.Kind != DecisionKind.ChooseCard || request.Prompt != "Choose two cards drawn this turn."
                    || request.MinSelections != count || request.MaxSelections != count || request.RequiresOrdering
                    || request.MoveToZone is not null || request.TapOnArrival
                    || !request.Options.SequenceEqual(drawn))
                    return DecisionValidation.Fail(unavailable);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                if (count == 0) { Complete(); return DecisionValidation.Ok; }
                var chosen = answer.SelectedOptionIds
                    .Select(id => request.Options.Single(option => option.Id == id).Card!.Value).ToArray();
                SylvanLibrary.AskPayOrTop(state, runtime, entry.Resolution.Id, 2, chosen[0],
                    chosen.Length > 1 ? chosen[1] : default);
                return DecisionValidation.Ok;
            }
            case 2:
            case 3:
            {
                var card = new CardInstanceId(first);
                var other = new CardInstanceId(second);
                if (request.Kind != DecisionKind.ChooseOne
                    || request.Prompt != FormattableString.Invariant($"For {state.Cards.GetDefinition(card).Name}: pay 4 life or put it on top of your library?")
                    || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
                    || request.MoveToZone is not null || request.TapOnArrival
                    || !request.Options.SequenceEqual(SylvanLibrary.PayOrTopOptions(state, request.Player, card))
                    || state.Cards.TryGet(card) is not { } held || held.Zone != ZoneId.Of(ZoneKind.Hand, request.Player))
                    return DecisionValidation.Fail(unavailable);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                if (answer.SelectedOptionIds is [SylvanLibrary.PayId])
                {
                    runtime.LoseLife(request.Player, 4);
                    runtime.Log(FormattableString.Invariant($"{request.Player} pays 4 life to keep {state.Cards.GetDefinition(card).Name}."));
                }
                else
                {
                    runtime.MoveCardToLibraryTop(card, request.Player);
                    runtime.Log(FormattableString.Invariant($"{state.Cards.GetDefinition(card).Name} is put on top of the library."));
                }
                if (phase == 2 && other.IsValid)
                    SylvanLibrary.AskPayOrTop(state, runtime, entry.Resolution.Id, 3, other, default);
                else
                    Complete();
                return DecisionValidation.Ok;
            }
            default:
                return DecisionValidation.Fail(unavailable);
        }
    }
}
