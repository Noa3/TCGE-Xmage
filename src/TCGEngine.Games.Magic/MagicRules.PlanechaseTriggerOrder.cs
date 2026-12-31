// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// CR 603.3b with planar abilities: the planar abilities a player controls go on the stack together with that player's
/// other triggered abilities, in the order the player chooses, each player in APNAP order.
/// </summary>
/// <remarks>
/// <para>
/// A planar ability waits in its controller's delayed list (<see cref="PlanechaseRules.Waiting"/>), every other
/// triggered ability in the module's queue (<c>_waitingTriggers</c>). When a player controls two or more triggered
/// abilities and at least one of them is planar, one question puts all of them in order (the prompt and the meaning of
/// the answer are those of the module's own trigger-order question: first = bottom of the stack). The chosen place of a
/// planar ability is kept in its waiting entry (<c>order:&lt;n&gt;</c>), that of another ability on the module's
/// waiting trigger, so the order survives a snapshot. A player whose triggers are all non-planar is asked by the
/// module's own question, exactly as before.
/// </para>
/// <para>
/// With shared team turns the members of the active team still order their own triggers one player after the other
/// (the module's APNAP walk); CR 805.7 lets the team interleave them, which the module does not offer for any trigger.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>Decision key of the question that orders planar abilities among the player's other triggers.</summary>
    private const string PlanarOrderQuestion = PlanechaseRules.AbilityPrefix + "order";

    /// <summary>Detail prefix of a waiting planar ability whose place in its controller's batch was chosen.</summary>
    private const string PlanarOrderDetail = "order:";

    private static bool IsPlanarOrderQuestion(DecisionRequest request) => request.AbilityId == PlanarOrderQuestion;

    /// <summary>The chosen place of a waiting planar ability in its controller's batch, or null before the choice.</summary>
    private static int? PlanarPlacement(DelayedEffect waiting) =>
        waiting.Detail.StartsWith(PlanarOrderDetail, StringComparison.Ordinal)
        && int.TryParse(waiting.Detail[PlanarOrderDetail.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var place)
            ? place : null;

    /// <summary>
    /// The waiting planar abilities of a player in their delayed list, each with its index there and its option id in an
    /// order question (ability, source and which of several identical entries).
    /// </summary>
    private static IReadOnlyList<(int Index, DelayedEffect Waiting, string OptionId)> WaitingPlanarOf(PlayerState player)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<(int, DelayedEffect, string)>();
        for (var index = 0; index < player.Delayed.Count; index++)
        {
            var waiting = player.Delayed[index];
            if (!IsWaitingPlanarTrigger(waiting)) continue;
            var key = waiting.Kind + "@" + waiting.Amount.ToString(CultureInfo.InvariantCulture);
            var occurrence = seen.GetValueOrDefault(key);
            seen[key] = occurrence + 1;
            result.Add((index, waiting, "planar:" + key + "#" + occurrence.ToString(CultureInfo.InvariantCulture)));
        }
        return result;
    }

    /// <summary>
    /// The waiting planar ability of this player that is put on the stack next: the lowest chosen place, or the first
    /// one while no place was chosen (a batch of one).
    /// </summary>
    private static DelayedEffect? NextWaitingPlanarTrigger(PlayerState player)
    {
        DelayedEffect? next = null;
        foreach (var waiting in player.Delayed.Where(IsWaitingPlanarTrigger))
            if (next is null || PlanarPlacement(waiting) is { } place && (PlanarPlacement(next.Value) is not { } best || place < best))
                next = waiting;
        return next;
    }

    /// <summary>
    /// <see cref="PlacePendingTriggers"/> in a Planechase game: every player's planar and other triggered abilities,
    /// player by player in APNAP order (CR 603.3b).
    /// </summary>
    private bool PlaceTriggersWithPlanar(MatchState state, IEffectRuntime runtime)
    {
        // The module's batch placement prunes before it looks at open questions; so does this one.
        PruneOncePerTurnTriggers(state);
        RemoveStalePlanarOrderQuestions(state);
        if (state.PendingDecisions.Count != 0 || state.Phase == nameof(MagicPhase.Untap)) return false;

        var placed = false;
        // A planar ability whose controller left, or whose ability is unknown, never goes on the stack (CR 800.4a).
        foreach (var player in state.Players)
            foreach (var waiting in player.Delayed.Where(IsWaitingPlanarTrigger).ToArray())
                if (player.HasLost || PlanechaseRules.Find(waiting.Kind) is null)
                {
                    player.Delayed.Remove(waiting);
                    placed = true;
                }

        if (_waitingTriggers.Any(pending => !IsSupportedAutomaticTrigger(state, pending)
            || !state.TryGetPlayer(pending.Controller, out var controller) || controller.HasLost
            || !state.TurnOrder.Contains(pending.Controller)))
            // The module's other triggers wait for a path it does not run automatically; the planar ones go on the stack.
            return PlacePlanarTriggers(state, runtime) || placed;

        // APNAP: the active player first, then the others in turn order (CR 101.4).
        foreach (var player in state.TurnOrder.SkipWhile(seat => seat != state.ActivePlayer)
                     .Concat(state.TurnOrder.TakeWhile(seat => seat != state.ActivePlayer)).Select(state.Player).ToArray())
        {
            var planar = WaitingPlanarOf(player);
            var others = _waitingTriggers.Where(pending => pending.Controller == player.Id).ToArray();
            if (planar.Count == 0 && others.Length == 0) continue;
            if (planar.Count == 0)
            {
                // No planar ability: the module's own batch placement, its own order question included.
                if (PlaceModuleBatch(state, runtime, player.Id, others)) return true;
                placed = true;
                continue;
            }

            var ordered = planar.All(item => PlanarPlacement(item.Waiting) is not null) && others.All(pending => pending.PlacementOrder.HasValue);
            if (planar.Count + others.Length > 1 && !ordered)
            {
                runtime.CreateDecision(PlanarOrderQuestionFor(state, player, runtime.NewDecisionId())!);
                return true;
            }

            // CR 603.3b: the chosen order from the bottom of the stack up, planar and other abilities alike.
            var batch = planar.Select(item => (Place: PlanarPlacement(item.Waiting) ?? 0, Planar: (DelayedEffect?)item.Waiting, Other: (TriggerEngine.Pending?)null))
                .Concat(others.Select(pending => (Place: pending.PlacementOrder ?? 0, Planar: (DelayedEffect?)null, Other: (TriggerEngine.Pending?)pending)))
                .OrderBy(item => item.Place).ToArray();
            foreach (var item in batch)
            {
                if (item.Planar is { } waiting)
                {
                    if (PlaceOnePlanarTrigger(state, runtime, player, waiting)) return true;
                }
                else if (PlaceOneModuleTrigger(state, runtime, item.Other!)) return true;
                placed = true;
            }
        }
        return placed;
    }

    /// <summary>
    /// Puts one waiting planar ability on the stack, asking for its target first (CR 603.3d); true when a question is
    /// open and placement waits for the answer.
    /// </summary>
    private bool PlaceOnePlanarTrigger(MatchState state, IEffectRuntime runtime, PlayerState player, DelayedEffect waiting)
    {
        var ability = PlanechaseRules.Find(waiting.Kind)!;
        var question = PlanarTargetQuestion(state, player.Id, ability, default);
        // "up to one target" with nothing to choose: the ability is put on the stack with no target.
        if (question is { Options: [{ Id: NoTargetOption }] })
        {
            player.Delayed.Remove(waiting);
            PushPlanarAbility(state, runtime, player.Id, ability, new CardInstanceId(waiting.Amount), [], []);
            return false;
        }
        if (question is { Options.Count: > 0 })
        {
            runtime.CreateDecision(PlanarTargetQuestion(state, player.Id, ability, runtime.NewDecisionId())!);
            return true;
        }
        player.Delayed.Remove(waiting);
        // CR 603.3d: a triggered ability with no legal target is removed from the stack.
        if (question is not null)
        {
            runtime.Log($"The ability of {ability.Name} has no legal target and is removed.");
            return false;
        }
        PushPlanarAbility(state, runtime, player.Id, ability, new CardInstanceId(waiting.Amount), [], []);
        return false;
    }

    /// <summary>One of the module's waiting triggers, placed as its own batch placement places it; true when a target question is open.</summary>
    private bool PlaceOneModuleTrigger(MatchState state, IEffectRuntime runtime, TriggerEngine.Pending pending)
    {
        if (TargetedEntryPrograms.IsTargeted(pending.Ability))
        {
            var options = EntryTargetOptions(state, pending);
            // CR 603.3d: no legal required target means this trigger cannot be stacked.
            if (options.Length == 0) { _waitingTriggers.Remove(pending); return false; }
            // "up to one target" with nothing to choose: the trigger is put on the stack with no target.
            if (options is [{ Id: NoTargetOption }]) { PlaceEntryTrigger(state, runtime, pending, []); return false; }
            CreateEntryReturnTargetDecision(runtime, pending, options);
            return true;
        }
        PlaceEntryTrigger(state, runtime, pending);
        return false;
    }

    /// <summary>
    /// A player's batch without planar abilities, as the module places it (<see cref="PlaceSupportedEntryTriggers"/>):
    /// the trigger-order question for two or more, then each in order; true when a question is open.
    /// </summary>
    private bool PlaceModuleBatch(MatchState state, IEffectRuntime runtime, PlayerId player, TriggerEngine.Pending[] batch)
    {
        if (batch.Length > 1 && !batch.All(pending => pending.PlacementOrder.HasValue))
        {
            runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.OrderCards,
                TriggerOrderPrompt(batch), batch.Select(pending =>
                    new DecisionOption(pending.Id, pending.Ability.Name, pending.Source)).ToArray(),
                batch.Length, batch.Length, EntryTriggerOrderAbility) { RequiresOrdering = true });
            return true;
        }
        foreach (var pending in batch.OrderBy(pending => pending.PlacementOrder ?? 0))
            if (PlaceOneModuleTrigger(state, runtime, pending)) return true;
        return false;
    }

    /// <summary>
    /// The question that orders a player's planar abilities among their other triggered abilities (CR 603.3b), or null
    /// when the player has fewer than two or no planar one. Options: the module's waiting triggers by their id, the
    /// planar abilities by <see cref="WaitingPlanarOf"/>.
    /// </summary>
    private DecisionRequest? PlanarOrderQuestionFor(MatchState state, PlayerState player, DecisionId id)
    {
        var planar = WaitingPlanarOf(player);
        var others = _waitingTriggers.Where(pending => pending.Controller == player.Id).ToArray();
        if (planar.Count == 0 || planar.Count + others.Length < 2) return null;
        var options = planar.Select(item => PlanechaseRules.Find(item.Waiting.Kind) is { } ability
                ? new DecisionOption(item.OptionId, ability.Name, item.Waiting.Amount == 0 ? null : new CardInstanceId(item.Waiting.Amount))
                : null)
            .Concat(others.Select(pending => new DecisionOption(pending.Id, pending.Ability.Name, pending.Source)))
            .ToArray();
        if (options.Any(option => option is null)) return null;
        return new DecisionRequest(id, player.Id, DecisionKind.OrderCards, BeginningStepTriggerOrderPrompt, options!,
            options.Length, options.Length, PlanarOrderQuestion) { RequiresOrdering = true };
    }

    private DecisionValidation ValidatePlanarOrder(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        if (!state.TryGetPlayer(request.Player, out var player) || player.HasLost) return DecisionValidation.Fail("The chooser has left the game.");
        var expected = PlanarOrderQuestionFor(state, player, request.Id);
        return expected is not null && expected.Prompt == request.Prompt && expected.Kind == request.Kind && request.RequiresOrdering
            && request.MinSelections == expected.MinSelections && request.MaxSelections == expected.MaxSelections
            && request.MoveToZone is null && !request.TapOnArrival && expected.Options.SequenceEqual(request.Options)
            && answer.SelectedOptionIds.Distinct(StringComparer.Ordinal).Count() == expected.Options.Count
            ? DecisionValidation.Ok : DecisionValidation.Fail("The trigger order is no longer available.");
    }

    /// <summary>Keeps the chosen order: the first option goes on the stack first, so it resolves last.</summary>
    private DecisionValidation ApplyPlanarOrder(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var result = ValidatePlanarOrder(state, request, answer);
        if (!result.Success) return result;
        var player = state.Player(request.Player);
        var planar = WaitingPlanarOf(player);
        for (var place = 0; place < answer.SelectedOptionIds.Count; place++)
        {
            var id = answer.SelectedOptionIds[place];
            var match = planar.Where(item => item.OptionId == id).ToArray();
            if (match is [var item])
            {
                // In place: the option ids of the other planar entries depend on their positions only.
                player.Delayed[item.Index] = item.Waiting with { Detail = PlanarOrderDetail + place.ToString(CultureInfo.InvariantCulture) };
                continue;
            }
            var pending = _waitingTriggers.Single(waiting => waiting.Id == id);
            _waitingTriggers[_waitingTriggers.IndexOf(pending)] = pending with { PlacementOrder = place };
        }
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }

    /// <summary>
    /// An order question whose batch changed since it was asked (a player left the game, CR 800.4a) can no longer be
    /// answered; it is taken back, and placement asks again for the batch as it is now.
    /// </summary>
    private void RemoveStalePlanarOrderQuestions(MatchState state)
    {
        foreach (var question in state.PendingDecisions.Where(IsPlanarOrderQuestion).ToArray())
        {
            var expected = state.TryGetPlayer(question.Player, out var player) && !player.HasLost
                ? PlanarOrderQuestionFor(state, player, question.Id) : null;
            if (expected is null || !expected.Options.SequenceEqual(question.Options))
                state.RemovePendingDecision(question.Id);
        }
    }
}
