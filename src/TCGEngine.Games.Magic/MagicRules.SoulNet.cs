// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private sealed record SoulNetObserver(CardInstanceId Source, PlayerId Controller, TriggeredAbility Trigger);
    private readonly Dictionary<CardInstanceId, SoulNetObserver[]> _soulNetDeaths = new();
    private SoulNetObserver[]? _soulNetBatch;

    private SoulNetObserver[] SoulNetObservers(MatchState state) => state.Zone(ZoneId.Battlefield).Order
        .Select(state.Cards.Get)
        .Where(card => SoulNetRecipe.HasPrintingPrefix(card.DefinitionId) && HasPrintedAbilities(card))
        .OrderBy(card => card.Id.Value)
        .SelectMany(card => _pool.Find(card.DefinitionId) is { } definition
            && _pool.GetAbilities(definition) is [TriggeredAbility trigger] && SoulNetRecipe.Supports(definition, trigger)
            ? new[] { new SoulNetObserver(card.Id, card.Controller, trigger) } : [])
        .ToArray();

    private sealed class SoulNetBatchScope(MagicRules rules, SoulNetObserver[]? previous, DeathWatchObserver[]? previousWatchers) : IDisposable
    {
        public void Dispose()
        {
            rules._soulNetBatch = previous;
            rules._deathWatchBatch = previousWatchers;
        }
    }

    // One batch for every simultaneous departure: Soul Net and the generic death watchers look back at the same board.
    private IDisposable BeginSoulNetBatch(MatchState state)
    {
        var previous = _soulNetBatch;
        var previousWatchers = _deathWatchBatch;
        _soulNetBatch = SoulNetObservers(state);
        _deathWatchBatch = DeathWatchObservers(state);
        return new SoulNetBatchScope(this, previous, previousWatchers);
    }

    // CR 603.10a: look back before the move, including a Soul Net that is itself a dying creature.
    private void ObserveSoulNetDeath(MatchState state, CardInstanceId id, bool wasCreature)
    {
        ObserveDeathWatchers(state, id, wasCreature);
        if (!wasCreature) return;
        var observers = _soulNetBatch ?? SoulNetObservers(state);
        if (observers.Length != 0) _soulNetDeaths[id] = observers;
    }

    private void CollectSoulNetDeath(CardInstanceId id)
    {
        if (!_soulNetDeaths.Remove(id, out var observers)) return;
        foreach (var (source, controller, trigger) in observers)
            _waitingTriggers.Add(new TriggerEngine.Pending
            {
                Id = FormattableString.Invariant($"{trigger.Trigger}:{source}:{_triggers.NextSequence++}"),
                Ability = trigger, Source = source, Controller = controller, Reason = "a creature died",
            });
    }
}
