// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>
    /// "Whenever you gain life, ..." triggers once per life-gain event (CR 119.9, 603.2) for the permanents of the player who
    /// gained it. The abilities wait like any other trigger and go on the stack the next time a player would get priority.
    /// </summary>
    public void OnCardDrawn(MatchState state, PlayerId player, CardInstanceId card, IEffectRuntime runtime)
    {
        CollectSecondDrawTriggers(state, player, card, runtime);
        foreach (var opponent in state.OpponentsOf(player).Select(opponent => opponent.Id).ToArray())
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnCardDrawn, $"{player} drew a card.",
                         controller: opponent, include: ExactTriggerFallback.SupportsOpponentDrawTrigger))
            {
                _waitingTriggers.Add(pending with { EventController = new EventController(player, CardInstanceId.None) });
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnCardDrawn, $"{player} drew a card.",
                     controller: player, include: (definition, ability) => ExactTriggerFallback.SupportsDrawTrigger(definition, ability)
                         && ability.Conditions.Count == 0
                         || ability is { Trigger: TriggerType.OnCardDrawn, Conditions.Count: 0 } && TargetedTriggerBody.Supports(definition, ability)))
        {
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        // Emblems (CR 114): "Whenever a player draws a card, ..." on an emblem fires for every
        // draw, whoever draws, with the emblem's owner as the trigger's controller.
        foreach (var owner in state.Players.Where(owner => !owner.HasLost).Select(owner => owner.Id).ToArray())
            foreach (var emblemId in state.Zone(ZoneId.Of(ZoneKind.CommandZone, owner)).Order.ToArray())
            {
                var emblemDef = state.Cards.GetDefinition(emblemId);
                if (!Emblems.IsEmblem(emblemDef)) continue;
                foreach (var ability in _pool.GetTriggeredAbilities(emblemDef)
                             .Where(ability => ability.Trigger == TriggerType.OnCardDrawn
                                 && ability.Text.StartsWith(ExactTriggerFallback.AnyDrawHead, StringComparison.Ordinal)
                                 && ability.Conditions.Count == 0))
                {
                    _waitingTriggers.Add(new TriggerEngine.Pending
                    {
                        Id = FormattableString.Invariant($"{ability.Trigger}:{emblemId}:{_triggers.NextSequence++}"),
                        Ability = ability,
                        Source = emblemId, Controller = owner, Reason = "a player drew a card",
                        EventController = new EventController(player, CardInstanceId.None),
                    });
                    runtime.Log($"{owner} has a waiting trigger: {ability.Name}");
                }
            }
    }

    public void OnLifeGained(MatchState state, PlayerId player, int amount, IEffectRuntime runtime)
    {
        RecordLifeGained(player, amount);
        if (amount > 0) state.Player(player).Resources.Add(InterveningIfGate.LifeGainEventsKey, 1);
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLifeGained, $"{player} gained {amount} life.",
                     controller: player))
        {
            _waitingTriggers.Add(EventAmount.With(pending, amount));
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        // Emblems (CR 114): "Whenever you gain life, ..." emblems of the gaining player.
        foreach (var emblemId in state.Zone(ZoneId.Of(ZoneKind.CommandZone, player)).Order.ToArray())
        {
            var emblemDef = state.Cards.GetDefinition(emblemId);
            if (!Emblems.IsEmblem(emblemDef)) continue;
            foreach (var ability in _pool.GetTriggeredAbilities(emblemDef)
                         .Where(ability => ability.Trigger == TriggerType.OnLifeGained
                             && ability.Text.StartsWith("Whenever you gain life, ", StringComparison.Ordinal)))
            {
                var pending = new TriggerEngine.Pending
                {
                    Id = FormattableString.Invariant($"{ability.Trigger}:{emblemId}:{_triggers.NextSequence++}"),
                    Ability = ability,
                    Source = emblemId, Controller = player, Reason = "a player gained life",
                    Targets = ability.Targets,
                };
                _waitingTriggers.Add(EventAmount.With(pending, amount));
                runtime.Log($"{player} has a waiting trigger: {ability.Name}");
            }
        }
    }

    /// <summary>
    /// "Whenever you roll one or more dice, ..." triggers once per roll event (CR 706.2, 603.2) for the
    /// permanents of the player who rolled, however many dice the event rolled.
    /// </summary>
    public void OnDiceRolled(MatchState state, PlayerId player, int count, IEffectRuntime runtime)
    {
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnDiceRolled, $"{player} rolled dice.",
                     controller: player))
        {
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }

    /// <summary>
    /// Collects the state triggers whose condition is true (CR 603.8). One that is already waiting or on the stack for the
    /// same source and ability does not trigger again until it has left the stack.
    /// </summary>
    private void CollectStateTriggers(MatchState state, IEffectRuntime runtime)
    {
        // Cheap guard: state-based actions are checked very often, and almost no board has a state trigger.
        if (!state.Battlefields.Any(card => !card.IsFaceDown
                && state.Cards.GetDefinition(card.Id).OracleText.Contains("When you control no ", StringComparison.Ordinal))) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnStateTrigger, "A state trigger's condition is true.",
                     include: (definition, ability) => StateTriggers.Supports(definition, ability)))
        {
            if (_waitingTriggers.Any(waiting => waiting.Source == pending.Source && waiting.Ability.Id == pending.Ability.Id)
                || state.Stack.Any(entry => entry.SourceCard == pending.Source && entry.Resolution.Ability.Id == pending.Ability.Id))
                continue;
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }
}
