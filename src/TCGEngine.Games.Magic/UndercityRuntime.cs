// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // Only set during the synchronous MoveCard. The selected id never lives in a player resource.
    private CardInstanceId _undercityEntering;
    private const string ThroneGrant = "magic.undercity.hexproof:";

    private IReadOnlyList<(string Type, int Amount)> WithThroneCounters(CardInstanceId card, IReadOnlyList<(string Type, int Amount)> printed) =>
        card == _undercityEntering && card.IsValid ? [.. printed, ("+1/+1", 3)] : printed;

    private static void ExpireUndercityGrants(MatchState state, PlayerId incoming)
    {
        var key = ThroneGrant + incoming.Value;
        var goader = UndercityRules.Goader + incoming.Value;
        foreach (var permanent in state.Battlefields)
            permanent.TurnBound.RemoveAll(grant => grant.Kind == key || grant.Kind == Goad.Kind && grant.Keyword == goader);
    }

    private static void RetireUndercityGrants(CardInstance card) =>
        card.TurnBound.RemoveAll(grant => grant.Kind.StartsWith(ThroneGrant, StringComparison.Ordinal)
            || grant.Kind == Goad.Kind && grant.Keyword?.StartsWith(UndercityRules.Goader, StringComparison.Ordinal) == true);

    // Called after SBAs and before giving priority. The ordinary stack allocator and single-target
    // incarnation lock are shared with card abilities; no initiative creature stands in for the dungeon.
    private bool PlaceUndercityRooms(MatchState state, IEffectRuntime runtime)
    {
        if (state.PendingDecisions.Count != 0 || state.Phase == nameof(MagicPhase.Untap)) return false;
        var changed = false;
        foreach (var player in state.Players.Where(p => !p.HasLost))
        {
            foreach (var waiting in player.Delayed.Where(IsDungeonRoom).ToArray())
            {
                var question = UndercityTargetQuestion(state, player, waiting, default);
                if (question is not null && question.Options.Count > 0)
                {
                    runtime.CreateDecision(UndercityTargetQuestion(state, player, waiting, runtime.NewDecisionId())!);
                    return true;
                }
                player.Delayed.Remove(waiting);
                if (question is null) PushUndercityRoom(state, runtime, player, waiting, null);
                changed = true;
            }
        }
        return changed;
    }

    private static bool IsUndercityRoom(DelayedEffect effect) => effect.Kind == UndercityRules.Waiting && effect.Step == UndercityRules.Waiting && effect.Amount is >= 1 and <= 9;

    private static bool IsDungeonRoom(DelayedEffect effect) =>
        IsUndercityRoom(effect)
        || effect.Kind.StartsWith("magic.dungeon.", StringComparison.Ordinal) && effect.Kind.EndsWith(".waiting", StringComparison.Ordinal)
            && effect.Step == effect.Kind && effect.Amount >= 1;

    private static ICardAbility? RoomAbilityOf(DelayedEffect waiting)
    {
        if (IsUndercityRoom(waiting)) return UndercityRules.Abilities[waiting.Amount - 1];
        var id = waiting.Kind["magic.dungeon.".Length..^".waiting".Length];
        foreach (var kind in Enum.GetValues<DungeonRules.DungeonKind>())
            if (DungeonRules.IdOf(kind) == id) return DungeonRules.RoomAbilityOf(kind, waiting.Amount);
        return null;
    }

    private DecisionRequest? UndercityTargetQuestion(MatchState state, PlayerState player, DelayedEffect waiting, DecisionId id)
    {
        if (RoomAbilityOf(waiting) is not { } ability) return null;
        if (ability.Targets.Count == 0) return null;
        var options = ability.Targets[0] is PlayerTargetSpec spec
            ? spec.GetLegalPlayerTargets(state, player.Id, Teams).Select(p => new DecisionOption(EntryPlayerTargetKey(p), state.Player(p).DisplayName, Amount: p.Value)).ToArray()
            : EntryReturnTargetOptions(state, state.Battlefields.Select(c => c.Id).OrderBy(c => c.Value)
                .Where(c => ValidateTargets(state, ability.Targets, [c], [], player.Id, []).Accepted));
        return new(id, player.Id, DecisionKind.ChooseTarget, $"Choose a target for {ability.Name}.", options,
            abilityId: $"{UndercityRules.Target}{waiting.Amount}:{waiting.Detail}");
    }

    private void PushUndercityRoom(MatchState state, IEffectRuntime runtime, PlayerState player, DelayedEffect waiting, DecisionOption? target)
    {
        if (RoomAbilityOf(waiting) is not { } ability) return;
        var resolution = new AbilityResolution(new AbilityInstanceId(_nextAbilityId++), ability, CardInstanceId.None, player.Id,
            target?.Card is { } card ? [card] : [], [waiting.Detail], [], ability.Targets is [PlayerTargetSpec] ? [new PlayerId(target!.Amount)] : []);
        var entry = new StackEntry(new StackItemId(_nextStackId++), resolution.Source, resolution.Id, ability.Name,
            player.Id, resolution, StackItemKind.TriggeredAbility);
        state.PushStack(entry);
        RecordBattlefieldTargetLock(state, resolution, null);
        state.PriorityChainStart = state.PriorityPlayer;
        state.PriorityPassedTwice = false;
        runtime.Emit(new AbilityTriggeredEvent(player.Id, resolution.Id, resolution.Source));
        runtime.Emit(new StackItemPushedEvent(entry.Id, entry.Description));
    }

    private DecisionValidation ValidateUndercityAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        if (!state.TryGetPlayer(request.Player, out var player) || player.HasLost) return DecisionValidation.Fail("The chooser has left the game.");
        DecisionRequest? expected = null;
        if (request.AbilityId?.StartsWith(UndercityRules.Target, StringComparison.Ordinal) == true)
        {
            var waiting = player.Delayed.FirstOrDefault(IsDungeonRoom);
            if (IsDungeonRoom(waiting)) expected = UndercityTargetQuestion(state, player, waiting, request.Id);
        }
        else if (state.Stack.LastOrDefault() is { } entry)
            expected = entry.Resolution.Ability is DungeonRules.DungeonRoomAbility
                && request.AbilityId == DungeonLairEffect.TargetsKey(entry.Resolution)
                ? ExpectedLairTargetsQuestion(state, entry, request)
                : entry.Resolution.Ability.Effects is [DungeonTombEffect]
                ? DungeonRules.ExpectedTombQuestion(state, entry, request)
                : UndercityRules.ExpectedResolutionQuestion(state, entry, request);
        return expected is not null && expected.AbilityId == request.AbilityId && expected.Prompt == request.Prompt
            && request.Kind == expected.Kind && request.MinSelections == 1 && request.MaxSelections == 1
            && !request.RequiresOrdering && request.MoveToZone is null && !request.TapOnArrival && expected.Options.SequenceEqual(request.Options)
            ? DecisionValidation.Ok : DecisionValidation.Fail("The Undercity choice is no longer available.");
    }

    private DecisionValidation ApplyUndercityAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var result = ValidateUndercityAnswer(state, request, answer);
        if (!result.Success) return result;
        var player = state.Player(request.Player);
        var selected = request.Options.Single(option => option.Id == answer.SelectedOptionIds.Single());
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (request.AbilityId!.StartsWith(UndercityRules.Target, StringComparison.Ordinal))
        {
            var waiting = player.Delayed.First(IsDungeonRoom);
            player.Delayed.Remove(waiting);
            PushUndercityRoom(state, runtime, player, waiting, selected);
        }
        else
        {
            var entry = state.Stack.LastOrDefault()!;
            if (entry.Resolution.Ability.Effects is [DungeonTombEffect])
                return ApplyDungeonTombAnswer(state, request, answer, runtime, entry);
            if (entry.Resolution.Ability is DungeonRules.DungeonRoomAbility && entry.Resolution.Ability.Effects is [DungeonLairEffect])
            {
                return ApplyDungeonLairAnswer(state, request, answer, runtime, entry,
                    DungeonLairEffect.TargetsKey(entry.Resolution) == request.AbilityId);
            }
            state.PopStack();
            var completed = UndercityRules.ApplyResolutionChoice(new EffectContext(state, player.Id, entry.Resolution, runtime), selected, id =>
            {
                var card = state.Cards.Get(id);
                card.Controller = player.Id;
                _undercityEntering = id;
                try { runtime.MoveCard(id, ZoneId.Battlefield); }
                finally { _undercityEntering = default; }
                if (card.Zone.Kind == ZoneKind.Battlefield) card.TurnBound.Add(new(ThroneGrant + player.Id.Value, MagicKeywords.Hexproof, null));
            });
            if (completed > 0) OnDungeonCompleted(state, player.Id, runtime);
            CompleteResolution(state, entry, runtime);
        }
        return DecisionValidation.Ok;
    }

    private static bool SuspendUndercityChoice(EffectContext ctx, StackEntry entry)
    {
        if (entry.Resolution.SuspendedDecision is not { } id || ctx.State.FindPendingDecision(id) is not { } question
            || !UndercityRules.IsQuestion(question)) return false;
        ctx.State.PushStack(entry);
        return true;
    }

    private void CheckUndercityState(MatchState state, IEffectRuntime runtime)
    {
        // Concession can change a live target menu before the chooser answers. Re-offer it at
        // placement, never redirect an already announced target or silently pick a survivor.
        foreach (var q in state.PendingDecisions.Where(q => q.AbilityId?.StartsWith(UndercityRules.Target, StringComparison.Ordinal) == true).ToArray())
        {
            var player = state.Player(q.Player);
            var waiting = player.Delayed.FirstOrDefault(IsDungeonRoom);
            if (!IsDungeonRoom(waiting) || UndercityTargetQuestion(state, player, waiting, q.Id) is not { } current
                || !q.Options.SequenceEqual(current.Options)) state.RemovePendingDecision(q.Id);
        }
        foreach (var player in state.Players)
        {
            if (player.HasLost)
            {
                player.Delayed.RemoveAll(IsDungeonRoom);
                foreach (var q in state.PendingDecisions.Where(q => q.Player == player.Id && UndercityRules.IsQuestion(q)).ToArray())
                    state.RemovePendingDecision(q.Id);
                continue;
            }
            if (player.Resources[UndercityRules.RoomKey] == 9)
            {
                var generation = UndercityRules.Generation(player);
                if (!player.Delayed.Any(e => IsUndercityRoom(e) && e.Amount == 9 && e.Detail == generation)
                    && !state.Stack.Any(e => e.Controller == player.Id && e.Resolution.Ability is UndercityRules.RoomAbility { Room: 9 }
                        && e.Resolution.ChosenModes is [var g] && g == generation))
                {
                    UndercityRules.Complete(player, runtime);
                    OnDungeonCompleted(state, player.Id, runtime);
                }
            }
            foreach (var kind in new[] { DungeonRules.DungeonKind.MadMage, DungeonRules.DungeonKind.LostMine, DungeonRules.DungeonKind.Tomb })
            {
                if (DungeonRules.DefinitionOf(kind) is not { } definition) continue;
                var finalRoom = definition.Rooms.Length;
                if (player.Resources[DungeonRules.RoomKeyOf(kind)] != finalRoom) continue;
                var detail = $"{DungeonRules.Generation(player, kind)}:{(int)kind}";
                if (player.Delayed.Any(e => e.Kind == DungeonRules.WaitingKindOf(kind) && e.Amount == finalRoom && e.Detail == detail)
                    || state.Stack.Any(e => e.Controller == player.Id && e.Resolution.Ability is DungeonRules.DungeonRoomAbility { Kind: var stackedKind, Room: var stackedRoom }
                        && stackedKind == kind && stackedRoom == finalRoom && e.Resolution.ChosenModes is [var g] && g == detail))
                    continue;
                var ability = DungeonRules.RoomAbilityOf(kind, finalRoom)!;
                var ctx = new EffectContext(state, player.Id,
                    new AbilityResolution(new AbilityInstanceId(0), ability, CardInstanceId.None, player.Id, []), runtime);
                DungeonRules.Complete(ctx, kind);
                OnDungeonCompleted(state, player.Id, runtime);
            }
        }
    }
}
