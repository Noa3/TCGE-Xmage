// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // These values bridge synchronous battlefield moves only. Once the card dies, the
    // pending/stacked trigger owns the observed amount and its ordinary snapshot binding.
    private readonly record struct DeathObservation(bool WasCreature, int? Power, int? Toughness, PlayerId Controller, bool HadPrintedAbilities);
    private readonly Dictionary<CardInstanceId, DeathObservation> _movingDeaths = new();
    // The sources that dealt damage this turn to a creature that is moving to a graveyard (DamagedDeathTriggers).
    private readonly Dictionary<CardInstanceId, CardInstanceId[]> _damagedDeaths = new();
    private IReadOnlyDictionary<CardInstanceId, DeathObservation>? _deathBatch;
    private CreatureRound? _deathPowerSbaRound;

    public void OnBattlefieldDeparture(MatchState state, CardInstanceId id, ZoneId destination)
    {
        // CR 722.2a: the prepare copy in exile ceases when its permanent leaves the battlefield.
        PrepareSpells.Unprepare(state, state.Cards.Get(id));
        Saga.SetSeen(state.Cards.Get(id), 0);
        state.Cards.Get(id).Tags.Remove(GrowSourceEffect.MonstrousTag);
        ActivateOnlyOnce.Forget(state.Cards.Get(id));
        state.Cards.Get(id).Tags.Remove(MonstrousTriggers.PendingTag);
        // "if it was a creature" on a leaves-the-battlefield trigger (EnduringReturn / Weatherseed
        // Totem): the permanent's own type as it left, before the zone change retires type
        // replacements (CR 603.10a). Recomputed on every departure.
        var leaving = state.Cards.Get(id);
        leaving.Tags.Remove(EnduringReturn.DiedAsNoncreatureTag);
        if (!HasCurrentType(state, id, MagicCardTypes.Creature)) leaving.Tags.Add(EnduringReturn.DiedAsNoncreatureTag);
        CollectLinkedExileDeparture(state, id);
        CollectHideawayDeparture(state, id);
        CollectSelfDeparture(state, id);
        // Titania's Song: its effect continues until end of turn after it leaves.
        TitaniaSongStatics.OnSourceLeft(state, id);
        ObserveBlessingDeparture(state, id);
        // Capture current source properties before the move retires controller, colors and grants.
        if (_counterSources.Count > 0)
        {
            var name = state.Cards.GetDefinition(id).Name;
            var definitionId = state.Cards.Get(id).DefinitionId;
            if (MongerDamageRecipe.Knows(name) || ForceOfNatureRecipe.IsPrintingId(definitionId)
                || GaeasLiegeRecipe.IsPrintingId(definitionId) || HowlingMineRecipe.IsPrintingId(definitionId)
                || GoblinSacrificePumpRecipe.Knows(name)
                || name is SailmongerRecipe.Name or PublicDefensiveActivationRecipe.Sanctuary
                    or MagaRecipe.Name or VariableEntryCreatureActivations.HaldirName)
                RecordDepartingCounterSource(state, id);
        }
        // "If it had a counter on it" (Leader's Talent): last-known counters, any destination.
        state.Cards.Get(id).Tags.Remove(BattlefieldToGraveyardTriggers.DepartedWithCounterTag);
        if (state.Cards.Get(id).Counters.Any(counter => counter.Amount > 0))
            state.Cards.Get(id).Tags.Add(BattlefieldToGraveyardTriggers.DepartedWithCounterTag);
        if (destination.Kind != ZoneKind.Graveyard) return;
        // "a modified creature died under your control this turn" (Intermediate Chirography): a creature
        // with a counter on it or an Aura or Equipment attached, seen as it leaves (look-back, CR 603.10a).
        var departing = state.Cards.Get(id);
        if (HasCurrentType(state, id, MagicCardTypes.Creature)
            && (departing.Counters.Any(counter => counter.Amount > 0)
                || state.Battlefields.Any(attached => attached.AttachedTo == id && !attached.IsFaceDown
                    && (state.Cards.GetDefinition(attached.Id).HasType("Equipment")
                        || state.Cards.GetDefinition(attached.Id).HasType("Aura")))))
            _zoneFactsThisTurn[departing.Controller] = _zoneFactsThisTurn.GetValueOrDefault(departing.Controller) | ModifiedCreatureDiedBit;
        PersistUndying.RecordDeparture(state.Cards.Get(id));
        Modular.RecordDeparture(state, state.Cards.Get(id));
        if (state.Cards.Get(id).TurnBound.Count > 0 && DamagedDeathTriggers.SourcesOf(state, state.Cards.Get(id)) is { Length: > 0 } damagers)
            _damagedDeaths[id] = damagers;
        ObserveEggDeparture(state, id);
        var card = state.Cards.Get(id);
        DeathObservation death = _deathPowerSbaRound?.Facts.FirstOrDefault(fact => fact.Card.Id == id) is { } fact
            ? new(fact.Creature, fact.Creature ? Math.Max(0, fact.Power) : null, fact.Creature ? Math.Max(0, fact.Toughness) : null, fact.Controller, HasPrintedAbilities(card))
            : _deathBatch is { } batch && batch.TryGetValue(id, out var observed)
                ? observed : ObserveDeath(state, card);
        _movingDeaths[id] = death;
        ObserveSoulNetDeath(state, id, death.WasCreature);
    }

    private static DeathObservation ObserveDeath(MatchState state, CardInstance card)
    {
        var creature = HasCurrentType(state, card.Id, MagicCardTypes.Creature);
        return new(creature, creature ? Math.Max(0, PowerOf(state, card)) : null,
            creature ? Math.Max(0, ToughnessOf(state, card)) : null, card.Controller, HasPrintedAbilities(card));
    }

    private static TriggerEngine.Pending BindDeathObservation(TriggerEngine.Pending pending, DeathObservation death, CardInstanceId dying)
    {
        var usesLki = DeathLki.Uses(pending.Ability);
        if (!usesLki && !EventPlayer.Uses(pending.Ability) && pending.EventController is null) return pending;
        return pending with
        {
            EventController = new EventController(death.Controller, dying),
            EventPower = usesLki ? death.Power ?? 0 : pending.EventPower,
            EventToughness = usesLki ? death.Toughness ?? 0 : pending.EventToughness,
        };
    }

    private void WithDeathObservationBatch(MatchState state, Action apply)
    {
        using var soulNetBatch = BeginSoulNetBatch(state);
        var previous = _deathBatch;
        _deathBatch = state.Battlefields.ToDictionary(card => card.Id, card => ObserveDeath(state, card));
        try { apply(); }
        finally { _deathBatch = previous; }
    }

    private static bool ValidObservedDrawCount(MatchSnapshot.SnapshotState state, AbilityInstanceId id, int remaining, bool halfX) =>
        TryReadCounterSources(state.ModuleCounters, out var bindings, out _)
        && bindings.TryGetValue(CounterSourceStackKey(id), out var binding)
        && binding.LastKnown is { } amount && remaining <= (halfX ? amount / 2 : amount);
}
