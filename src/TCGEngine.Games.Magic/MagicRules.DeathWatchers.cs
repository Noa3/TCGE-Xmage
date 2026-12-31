// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private sealed record DeathWatchObserver(CardInstanceId Source, PlayerId Controller, TriggeredAbility Trigger, DeathWatchCondition Condition);
    private readonly Dictionary<CardInstanceId, (DeathWatchObserver[] Observers, DeathObservation Dying)> _deathWatches = new();
    private DeathWatchObserver[]? _deathWatchBatch;

    private DeathWatchObserver[] DeathWatchObservers(MatchState state) => state.Zone(ZoneId.Battlefield).Order
        .Select(state.Cards.Get)
        .Where(card => HasPrintedAbilities(card) && !TitaniaSongStatics.Applies(state, card) && DeathWatcher.MayWatch(state.Cards.GetDefinition(card.Id)))
        .Concat(EmblemObservers(state))
        .OrderBy(card => card.Id.Value)
        .SelectMany(card => _pool.GetTriggeredAbilities(state.Cards.GetDefinition(card.Id))
                .Where(trigger => OracleInterpreter.ModalAware(DeathWatcher.Supports, state.Cards.GetDefinition(card.Id), trigger))
                .Select(trigger => new DeathWatchObserver(card.Id, card.Controller, trigger, (DeathWatchCondition)trigger.Conditions[0])))
        .ToArray();

    // Emblems live in the command zone (Emblems): their death triggers watch the same deaths.
    private IEnumerable<CardInstance> EmblemObservers(MatchState state) =>
        state.Players.Where(player => !player.HasLost)
            .SelectMany(player => state.Zone(ZoneId.Of(ZoneKind.CommandZone, player.Id)).Order
                .Select(state.Cards.Get)
                .Where(card => Emblems.IsEmblem(state.Cards.GetDefinition(card.Id))));

    // CR 603.10a: look back before the move, including a watcher that is itself dying in the same event.
    private void ObserveDeathWatchers(MatchState state, CardInstanceId id, bool wasCreature)
    {
        if (!wasCreature || state.Cards.TryGet(id) is not { } dying) return;
        var observers = (_deathWatchBatch ?? DeathWatchObservers(state))
            .Where(observer => observer.Condition.Watches(observer.Source, observer.Controller, id, dying.Controller, dying.IsToken,
                state.Cards.TryGet(observer.Source)?.AttachedTo, state)).ToArray();
        if (observers.Length != 0)
            _deathWatches[id] = (observers, _movingDeaths.TryGetValue(id, out var observed) ? observed : ObserveDeath(state, dying));
    }

    private void CollectDeathWatchers(CardInstanceId id, IEffectRuntime runtime)
    {
        if (!_deathWatches.Remove(id, out var watched)) return;
        foreach (var (source, controller, trigger, _) in watched.Observers)
        {
            var pending = new TriggerEngine.Pending
            {
                Id = FormattableString.Invariant($"{trigger.Trigger}:{source}:{_triggers.NextSequence++}"),
                Ability = trigger, Source = source, Controller = controller, Reason = "a creature died",
            };
            _waitingTriggers.Add(BindDeathObservation(pending, watched.Dying, id));
            runtime.Log($"{controller} has a waiting trigger: {trigger.Name}");
        }
    }
}
