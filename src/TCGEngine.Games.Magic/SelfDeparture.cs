// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When ~ leaves the battlefield, &lt;body&gt;" (CR 603.6c, 603.10a): a leaves-the-battlefield trigger of the departing permanent
/// itself, read by ExactTriggerFallback and queued by MagicRules.CollectSelfDeparture as the permanent leaves (it looks back in
/// time, so it needs no battlefield presence to resolve).
/// </summary>
internal static class SelfDeparture
{
    internal static readonly ICondition Condition = new SelfDepartureCondition();

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnLeavesBattlefield, NeedsOnBattlefield: false, Costs.Count: 0 }
            || ability.Conditions is not [SelfDepartureCondition]) return false;
        var card = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText };
        return ExactTriggerFallback.Read(card, ability.Text, 0) is { Trigger: TriggerType.OnLeavesBattlefield } again
            && again.Text == ability.Text
            && again.Targets.Select(target => target.Describe()).SequenceEqual(ability.Targets.Select(target => target.Describe()))
            && again.Effects.Select(effect => (effect as EffectComponent)?.Id ?? effect.GetType().Name)
                .SequenceEqual(ability.Effects.Select(effect => (effect as EffectComponent)?.Id ?? effect.GetType().Name));
    }

    private sealed class SelfDepartureCondition : ICondition
    {
        public bool IsMet(EffectContext context) => true;
        public string Describe() => "this permanent left the battlefield";
    }
}

public sealed partial class MagicRules
{
    // A generic self-departure trigger, queued with the source's last known controller as it leaves.
    private void CollectSelfDeparture(MatchState state, CardInstanceId id)
    {
        var card = state.Cards.Get(id);
        if (card.IsFaceDown || !HasPrintedAbilities(card)) return;
        var definition = state.Cards.GetDefinition(id);
        if (!state.TryGetPlayer(card.Controller, out var player) || player.HasLost) return;
        var observation = ObserveDeath(state, card);
        foreach (var ability in _pool.GetTriggeredAbilities(definition).Where(candidate => SelfDeparture.Supports(definition, candidate)))
        {
            var pending = BindDeathObservation(new TriggerEngine.Pending
            {
                Id = FormattableString.Invariant($"{ability.Trigger}:{id}:{_triggers.NextSequence++}"),
                Ability = ability, Source = id, Controller = card.Controller, TriggerObject = new(id, IncarnationOf(id)),
                Reason = "leaving the battlefield", Targets = ability.Targets,
            }, observation, id);
            _waitingTriggers.Add(CaptureCounterSource(state, pending));
        }
    }
}
