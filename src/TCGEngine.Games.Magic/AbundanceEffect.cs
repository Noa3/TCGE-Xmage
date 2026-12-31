// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If you would draw a card, you may instead choose land or nonland and reveal cards
/// from the top of your library until you reveal a card of the chosen kind. Put that
/// card into your hand and put all other cards revealed this way on the bottom of your
/// library in any order." (Abundance): a draw replacement asked per card at the turn
/// draw and at resolving draw effects (the Dredge offer pattern); simultaneous
/// replacement order against Dredge/Island Sanctuary is the engine's fixed precedence
/// (documented deviation), and each-player draws are not intercepted.
/// </summary>
internal static class Abundance
{
    internal const string Line = "If you would draw a card, you may instead choose land or nonland and reveal cards from the top of your library until you reveal a card of the chosen kind. Put that card into your hand and put all other cards revealed this way on the bottom of your library in any order.";
    internal const string Prefix = "magic.abundance:";
    internal const string LandId = "land";
    internal const string NonlandId = "nonland";
    internal const string NormalId = "draw-normally";
    internal const string KindPrompt = "Choose land or nonland to reveal for, or draw normally?";
    internal const string OrderPrompt = "Put the revealed cards on the bottom of your library in any order (first chosen deepest):";

    internal static bool IsLine(string line) => line.Trim() == Line;
    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(IsLine);

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$').Where(field => field.Trim().Length > 0).ToArray() is var fields && fields.Length == 1
        && IsLine(fields[0])
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText
        && pool.GetAbilities(definition).Count == 0;

    internal static bool Prints(MatchState state, CardInstance card) =>
        !card.IsFaceDown && state.Cards.GetDefinition(card.Id).OracleText is var text
        && text.Split('$').Any(IsLine);

    internal static bool ActiveFor(MatchState state, PlayerId player) =>
        state.Battlefields.Any(card => card.Controller == player && Prints(state, card));

    private static string Key(AbilityInstanceId resolution, int phase, int remaining, PlayerId drawer, string extra) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:{phase}:{remaining}:{drawer.Value}:{extra}");

    private static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static DecisionOption[] KindOptions() =>
        [new DecisionOption(LandId, "Land"),
         new DecisionOption(NonlandId, "Nonland"),
         new DecisionOption(NormalId, "Draw normally")];

    private static bool IsLandKind(MatchState state, CardInstanceId id) =>
        MagicRules.HasCurrentType(state, id, MagicCardTypes.Land);

    /// <summary>The revealed prefix and its match: every card from the top down to the first
    /// of the chosen kind (the whole library when none matches).</summary>
    internal static (CardInstanceId[] Revealed, CardInstanceId? Match) Reveal(MatchState state, PlayerId drawer, bool land)
    {
        var order = state.Zone(ZoneId.Of(ZoneKind.Library, drawer)).Order;
        var revealed = new List<CardInstanceId>();
        CardInstanceId? match = null;
        foreach (var id in order)
        {
            revealed.Add(id);
            if (IsLandKind(state, id) == land) { match = id; break; }
        }
        return (revealed.ToArray(), match);
    }

    /// <summary>Offers the replacement for the next card of a resolving draw; true when a question now waits.</summary>
    internal static bool OfferDraw(EffectContext context, StackEntry entry, PlayerId drawer, int remaining)
    {
        if (remaining <= 0 || !ActiveFor(context.State, drawer)) return false;
        if (context.State.Zone(ZoneId.Of(ZoneKind.Library, drawer)).Order.Count == 0) return false;
        var question = new DecisionRequest(context.Runtime.NewDecisionId(), drawer, DecisionKind.ChooseOne,
            KindPrompt, KindOptions(), 1, 1, Key(entry.Resolution.Id, 0, remaining, drawer,
                FormattableString.Invariant($"{context.State.TurnNumber}")));
        context.Resolution.SuspendForDecision(question.Id);
        context.Runtime.CreateDecision(question);
        return true;
    }
}

public sealed partial class MagicRules
{
    private bool OfferAbundanceTurnDraw(MatchState state, IEffectRuntime runtime)
    {
        var player = state.ActivePlayer;
        if (state.Stack.Count != 0 || state.Phase != nameof(MagicPhase.Draw)
            || !state.TryGetPlayer(player, out var seat) || seat.HasLost) return false;
        if (!Abundance.ActiveFor(state, player)) return false;
        if (state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Count == 0) return false;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            Abundance.KindPrompt, Abundance.KindOptions(), 1, 1,
            FormattableString.Invariant($"magic.abundance:0:0:1:{player.Value}:{state.TurnNumber}")));
        return true;
    }

    private DecisionValidation ApplyAbundance(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Abundance choice is no longer available.";
        var parts = request.AbilityId!.Substring(Abundance.Prefix.Length).Split(':');
        if (parts.Length != 5
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var phase)
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var remaining)
            || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || request.Player != new PlayerId(seat))
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        StackEntry? entry = null;
        if (resolutionId > 0)
        {
            entry = state.Stack.LastOrDefault(candidate => candidate.Resolution.Id.Value == resolutionId
                && candidate.Resolution.SuspendedDecision == request.Id);
            if (entry is null) return DecisionValidation.Fail(unavailable);
        }

        void Advance(int remainingAfter)
        {
            if (remainingAfter > 0)
            {
                var context = new EffectContext(state, entry!.Controller, entry.Resolution, runtime);
                _ = Abundance.OfferDraw(context, entry!, request.Player, remainingAfter);
                return;
            }
            if (entry is null) return; // the turn draw is complete
            state.PopStack();
            var program = entry.Resolution.Ability.Effects;
            var drawIndex = -1;
            for (var i = 0; i < program.Count; i++)
                if (program[i] is DrawCardsEffect { Who: null } or DrawTargetPlayerEffect) { drawIndex = i; break; }
            var rest = drawIndex >= 0 ? program.Skip(drawIndex + 1) : Enumerable.Empty<IEffect>();
            if (rest.Any())
                ExecuteResolutionEffects(rest, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            else
                CompleteResolution(state, entry, runtime);
        }

        if (phase == 0)
        {
            if (request.Kind != DecisionKind.ChooseOne || request.Prompt != Abundance.KindPrompt
                || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
                || request.MoveToZone is not null || request.TapOnArrival
                || !request.Options.SequenceEqual(Abundance.KindOptions()))
                return DecisionValidation.Fail(unavailable);
            state.RemovePendingDecision(request.Id);
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            if (answer.SelectedOptionIds is [Abundance.NormalId])
            {
                if (entry is null) DrawForTurn(state, runtime);
                else runtime.DrawCard(request.Player, 1);
                Advance(remaining - 1);
                return DecisionValidation.Ok;
            }
            var land = answer.SelectedOptionIds is [Abundance.LandId];
            var (revealed, match) = Abundance.Reveal(state, request.Player, land);
            var rest = match is { } matched ? revealed.Where(id => id != matched).ToArray() : revealed;
            if (match is { } found)
            {
                runtime.MoveCard(found, ZoneId.Of(ZoneKind.Hand, request.Player));
                runtime.Log(FormattableString.Invariant($"{state.Cards.GetDefinition(found).Name} is put into {request.Player}'s hand."));
            }
            if (rest.Length == 0)
            {
                Advance(remaining - 1);
                return DecisionValidation.Ok;
            }
            if (rest.Length == 1)
            {
                runtime.MoveCard(rest[0], ZoneId.Of(ZoneKind.Library, request.Player));
                Advance(remaining - 1);
                return DecisionValidation.Ok;
            }
            var resolution = entry?.Resolution.Id ?? default;
            var orderId = runtime.NewDecisionId();
            entry?.Resolution.SuspendForDecision(orderId);
            runtime.CreateDecision(new DecisionRequest(orderId, request.Player, DecisionKind.ChooseCard,
                Abundance.OrderPrompt,
                rest.Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                    state.Cards.GetDefinition(id).Name, id)).ToArray(),
                rest.Length, rest.Length,
                FormattableString.Invariant(
                    $"magic.abundance:{resolution.Value}:1:{remaining}:{request.Player.Value}:{string.Join(",", rest.Select(id => id.Value.ToString(CultureInfo.InvariantCulture)))}"))
            { RequiresOrdering = true });
            return DecisionValidation.Ok;
        }
        if (phase == 1)
        {
            var restIds = parts[4].Split(',').Select(text => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : -1L).ToArray();
            var rest = restIds.Select(value => new CardInstanceId(value)).ToArray();
            if (request.Kind != DecisionKind.ChooseCard || request.Prompt != Abundance.OrderPrompt
                || !request.RequiresOrdering || request.MinSelections != rest.Length || request.MaxSelections != rest.Length
                || request.MoveToZone is not null || request.TapOnArrival
                || !request.Options.Select(option => option.Card!.Value).ToHashSet().SetEquals(rest)
                || restIds.Any(value => value <= 0))
                return DecisionValidation.Fail(unavailable);
            state.RemovePendingDecision(request.Id);
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            foreach (var optionId in answer.SelectedOptionIds)
            {
                var id = request.Options.Single(option => option.Id == optionId).Card!.Value;
                runtime.MoveCard(id, ZoneId.Of(ZoneKind.Library, request.Player));
            }
            Advance(remaining - 1);
            return DecisionValidation.Ok;
        }
        return DecisionValidation.Fail(unavailable);
    }
}
