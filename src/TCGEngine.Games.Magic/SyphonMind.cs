// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each other player discards a card. You draw a card for each card discarded this way." (Syphon Mind):
/// each other player chooses a card and discards it (a one-card hand discards without a question, like the
/// sacrifice edicts), each discarded card is tagged with this resolution, and when the last answer lands
/// its controller draws that many cards. Discards land as they are answered rather than being sealed and
/// revealed together (the EachPlayerSacrificeEffect pattern; CR 101.4 sealing is the known deviation).
/// </summary>
internal sealed class SyphonMindEffect : EffectComponent
{
    internal const string Prefix = "magic.syphon-discard:";
    internal const string DiscardedPrefix = "magic.syphon-discarded:";
    internal const string Prompt = "Choose a card to discard.";

    public override string Id => "each-other-player-discard-draw";
    public override string Describe() => "each other player discards a card; you draw a card for each card discarded this way";

    internal static string KeyFor(AbilityInstanceId resolution, PlayerId controller) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:{controller.Value}");

    internal static bool IsQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static string DiscardTag(AbilityInstanceId resolution, PlayerId controller) =>
        FormattableString.Invariant($"{DiscardedPrefix}{resolution.Value}:{controller.Value}");

    /// <summary>The other players who must discard, in seat order from the active player.</summary>
    internal static IEnumerable<PlayerId> Discarders(MatchState state, PlayerId controller)
    {
        var order = state.TurnOrder.ToList();
        var start = order.IndexOf(state.ActivePlayer);
        if (start > 0) order = [.. order.Skip(start), .. order.Take(start)];
        foreach (var player in order)
        {
            if (player == controller || !state.TryGetPlayer(player, out var seat) || seat.HasLost) continue;
            if (state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Count > 0) yield return player;
        }
    }

    private static DecisionOption[] HandOptions(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToArray();

    internal static int CountDiscarded(MatchState state, AbilityInstanceId resolution, PlayerId controller)
    {
        var tag = DiscardTag(resolution, controller);
        var count = 0;
        foreach (var player in state.TurnOrder)
            count += state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order
                .Count(id => state.Cards.TryGet(id) is { } card && card.Tags.Contains(tag));
        return count;
    }

    private static void DiscardTagged(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId controller, CardInstanceId card)
    {
        if (state.Cards.TryGet(card) is { } instance) instance.Tags.Add(DiscardTag(resolution, controller));
        runtime.DiscardCardsTogether([card]);
    }

    public override void Resolve(EffectContext context)
    {
        var resolution = context.Resolution.Id;
        var asked = false;
        foreach (var player in Discarders(context.State, context.Controller).ToArray())
        {
            var hand = context.State.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray();
            if (hand.Length == 1) { DiscardTagged(context.State, context.Runtime, resolution, context.Controller, hand[0]); continue; }
            asked = true;
            context.Runtime.CreateDecision(new DecisionRequest(context.Runtime.NewDecisionId(), player, DecisionKind.ChooseCard,
                Prompt, HandOptions(context.State, player), 1, 1, KeyFor(resolution, context.Controller)));
        }
        if (!asked) DrawDiscarded(context.State, context.Runtime, resolution, context.Controller);
        context.Log("Each other player discards a card.");
    }

    internal static void DrawDiscarded(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId controller)
    {
        var count = CountDiscarded(state, resolution, controller);
        if (count > 0)
        {
            runtime.DrawCard(controller, count);
            runtime.Log($"{controller} draws {count} card(s) for the cards discarded this way.");
        }
    }

    private static bool TryParseKey(string? abilityId, out AbilityInstanceId resolution, out PlayerId controller)
    {
        resolution = default;
        controller = default;
        if (abilityId is null || !abilityId.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        var parts = abilityId[Prefix.Length..].Split(':');
        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var res)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            && (resolution = new AbilityInstanceId(res)).Value == res
            && (controller = new PlayerId(seat)).Value == seat;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        if (!TryParseKey(request.AbilityId, out _, out var controller)
            || request.Player == controller || request.Kind != DecisionKind.ChooseCard
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Prompt != Prompt
            || !Discarders(state, controller).Contains(request.Player)
            || !request.Options.SequenceEqual(HandOptions(state, request.Player)))
            return DecisionValidation.Fail("That discard choice is no longer available.");
        return DecisionValidation.Ok;
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        TryParseKey(request.AbilityId, out var resolution, out var controller);
        var card = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
        DiscardTagged(state, runtime, resolution, controller, card);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        // The answer being applied is still pending; when no sibling question remains, draw.
        var key = KeyFor(resolution, controller);
        if (!state.PendingDecisions.Any(question => question.Id != request.Id && question.AbilityId == key))
            DrawDiscarded(state, runtime, resolution, controller);
        return DecisionValidation.Ok;
    }
}
