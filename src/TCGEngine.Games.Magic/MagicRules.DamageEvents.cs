// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>
    /// Dispatches the damage dealt to permanents since the last check (DamageEventTriggers); a finished combat damage step
    /// dispatches its own at once (MagicRules.CombatDamageStepTriggers.cs).
    /// </summary>
    private void CollectDamageEventTriggers(MatchState state, IEffectRuntime runtime)
    {
        foreach (var target in state.Battlefields.Where(card => card.TurnBound.Any(effect => effect.Kind == DamageEventTriggers.Marker)).ToArray())
        {
            var events = target.TurnBound.Where(effect => effect.Kind == DamageEventTriggers.Marker).ToArray();
            target.TurnBound.RemoveAll(effect => effect.Kind == DamageEventTriggers.Marker);
            foreach (var recorded in events)
                if (DamageEventTriggers.Parse(recorded.Keyword) is var (source, amount, combat))
                    DispatchDamageEvent(state, runtime, source, target.Id, amount, combat);
        }
    }

    /// <summary>One source dealt <paramref name="amount"/> damage, to the permanent <paramref name="target"/> or to a player.</summary>
    private void DispatchDamageEvent(MatchState state, IEffectRuntime runtime, CardInstanceId source, CardInstanceId? target, int amount, bool combat)
    {
        if (amount <= 0) return;
        var deals = state.Cards.TryGet(source) is not null
            ? _triggers.Collect(state, runtime, TriggerType.OnDealsDamage, "dealt damage", [source], DamageEventTriggers.Supports)
            : [];
        var dealt = target is { } permanent
            ? _triggers.Collect(state, runtime, TriggerType.OnIsDealtDamage, "was dealt damage", [permanent], DamageEventTriggers.Supports)
            : [];
        foreach (var pending in deals.Concat(dealt))
        {
            if (pending.Ability.Conditions is [DamageEventCondition { Combat: true }] && !combat) continue;
            _waitingTriggers.Add(EventAmount.With(pending, amount));
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        // "Whenever ~ deals [combat] damage to a creature": the damaged creature is the event's object ("that creature").
        if (target is { } damaged && state.Cards.TryGet(source) is not null && state.Cards.TryGet(damaged) is { } creature
            && HasCurrentType(state, damaged, MagicCardTypes.Creature))
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnDealsDamage, "dealt damage to a creature", [source],
                         CreatureDamageTriggers.Supports))
            {
                if (pending.Ability.Conditions is [CreatureDamageCondition { Combat: true }] && !combat) continue;
                _waitingTriggers.Add(pending with { EventController = new EventController(creature.Controller, damaged) });
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
    }
}
