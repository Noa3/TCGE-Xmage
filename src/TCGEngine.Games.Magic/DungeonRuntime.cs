// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>
    /// A venture instruction resolving through the loop: the dungeon walk itself, then completion triggers
    /// for any dungeon this venture completed (its own, or Undercity's inside its venture).
    /// </summary>
    private void ResolveVenture(EffectContext ctx, bool forceUndercity)
    {
        var player = ctx.State.Player(ctx.Controller);
        var before = DungeonRules.CompletedTotal(player);
        if (forceUndercity) DungeonRules.VentureUndercity(ctx);
        else DungeonRules.Venture(ctx);
        if (DungeonRules.CompletedTotal(player) > before)
            OnDungeonCompleted(ctx.State, ctx.Controller, ctx.Runtime);
    }

    /// <summary>"Whenever you complete a dungeon, ..." (CR 702.151): collected for the completing player.</summary>
    public void OnDungeonCompleted(MatchState state, PlayerId player, IEffectRuntime runtime)
    {
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnDungeonCompleted,
                     $"{player} completed a dungeon.", controller: player,
                     include: ExactTriggerFallback.SupportsDungeonCompleted))
        {
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }

    /// <summary>
    /// Mad Wizard's Lair answers: first the revealed card (or none), then its targets. The cast itself goes
    /// through the ordinary cast path with the free-cast choice, after this room entry leaves the stack.
    /// </summary>
    private DecisionValidation ApplyDungeonLairAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime, StackEntry entry, bool targetsStep)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var selected = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (!targetsStep)
        {
            if (selected.Id == DecisionOptions.Decline || selected.Card is not { } chosen
                || state.Cards.TryGet(chosen) is not { Zone.Kind: ZoneKind.Hand } card || card.Controller != request.Player
                || card.Owner != request.Player)
            {
                foreach (var option in request.Options)
                    if (option.Card is { } offered && state.Cards.TryGet(offered) is { } offeredCard)
                        DungeonLairEffect.Unoffer(offeredCard);
                state.PopStack();
                CompleteResolution(state, entry, runtime);
                return DecisionValidation.Ok;
            }
            var definition = state.Cards.GetDefinition(chosen);
            var combos = EnumerateTargetCombinations(state, _pool.GetTargetSpecs(definition), Teams, chosen,
                definition.ManaColors.Select(MagicKeywords.ProtectionColors.SymbolToName).ToArray()).ToArray();
            if (combos.Length == 0)
            {
                DungeonLairEffect.Unoffer(state.Cards.Get(chosen));
                state.PopStack();
                CompleteResolution(state, entry, runtime);
                return DecisionValidation.Ok;
            }
            var options = combos.Select((combo, index) => new DecisionOption($"cast:{index}",
                definition.Name + TargetLabel(state, combo), chosen, Amount: index)).ToArray();
            var step = new DecisionRequest(runtime.NewDecisionId(), request.Player, DecisionKind.ChooseOne,
                $"Choose targets for {definition.Name}.", options,
                abilityId: DungeonLairEffect.TargetsKey(entry.Resolution));
            entry.Resolution.SuspendForDecision(step.Id);
            runtime.CreateDecision(step);
            return DecisionValidation.Ok;
        }
        var chosenCard = selected.Card!.Value;
        var chosenDefinition = state.Cards.GetDefinition(chosenCard);
        var chosenCombos = EnumerateTargetCombinations(state, _pool.GetTargetSpecs(chosenDefinition), Teams, chosenCard,
            chosenDefinition.ManaColors.Select(MagicKeywords.ProtectionColors.SymbolToName).ToArray()).ToArray();
        var combo = chosenCombos[selected.Amount];
        var play = new PlayCardAction
        {
            Player = request.Player, Card = chosenCard, Targets = combo.Cards,
            StackTargets = combo.Stack, PlayerTargets = combo.Players,
            ChosenModes = RequiresX(chosenDefinition) ? [Cascade.FreeCastChoice, XValue.Choice(0)] : [Cascade.FreeCastChoice],
        };
        state.PopStack();
        if (Validate(state, play).Accepted) CastCard(state, play, runtime);
        DungeonLairEffect.Unoffer(state.Cards.Get(chosenCard));
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    /// <summary>
    /// One Tomb of Annihilation step answered: apply it (discard, sacrifice or the automatic loss), then
    /// either ask the next player/step or finish the room resolution.
    /// </summary>
    private DecisionValidation ApplyDungeonTombAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime, StackEntry entry)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (entry.Resolution.Ability.Effects is not [DungeonTombEffect tomb]
            || !DungeonRules.TryParseTombStep(request.AbilityId, entry.Resolution, out var step))
            return DecisionValidation.Fail("That dungeon choice is no longer available.");
        var selected = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (selected.Id == "lose-life") runtime.LoseLife(request.Player, 2);
        else if (selected.Card is { } card)
        {
            var instance = state.Cards.Get(card);
            if (tomb.Kind == DungeonRules.TombKind.Veils || tomb.Kind == DungeonRules.TombKind.Oubliette && step == 0)
                runtime.MoveCard(card, ZoneId.Of(ZoneKind.Graveyard, instance.Owner));
            else Sacrifices.Together(runtime, [card]);
        }
        var ctx = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
        if (DungeonRules.AdvanceTomb(ctx, tomb.Kind, step + 1) is { } next)
        {
            DungeonRules.AskTomb(ctx, tomb.Kind, next);
            return DecisionValidation.Ok;
        }
        state.PopStack();
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private DecisionRequest? ExpectedLairTargetsQuestion(MatchState state, StackEntry entry, DecisionRequest question)
    {
        if (question.Options.Count == 0 || question.Options[0].Card is not { } chosen
            || question.Options.Any(option => option.Card != chosen))
            return null;
        if (state.Cards.TryGet(chosen) is not { Zone.Kind: ZoneKind.Hand } || entry.Controller != question.Player) return null;
        var definition = state.Cards.GetDefinition(chosen);
        var combos = EnumerateTargetCombinations(state, _pool.GetTargetSpecs(definition), Teams, chosen,
            definition.ManaColors.Select(MagicKeywords.ProtectionColors.SymbolToName).ToArray()).ToArray();
        if (combos.Length == 0) return null;
        var options = combos.Select((combo, index) => new DecisionOption($"cast:{index}",
            definition.Name + TargetLabel(state, combo), chosen, Amount: index)).ToArray();
        return new DecisionRequest(question.Id, question.Player, DecisionKind.ChooseOne,
            $"Choose targets for {definition.Name}.", options, abilityId: question.AbilityId);
    }

    private static string TargetLabel(MatchState state, (IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players) combo)
    {
        var parts = combo.Cards.Select(id => state.Cards.GetDefinition(id).Name)
            .Concat(combo.Players.Select(player => state.Player(player).DisplayName)).ToArray();
        return parts.Length == 0 ? "" : $" ({string.Join(", ", parts)})";
    }
}
