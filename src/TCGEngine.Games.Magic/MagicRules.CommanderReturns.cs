// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CommanderReturnAbilityPrefix="magic.commander.return:";
    private const string CommanderReturnOption="magic.commander.return";
    private long _commanderReturnMove;
    private readonly Dictionary<CardInstanceId,long> _commanderReturnMoves=new();
    private readonly Dictionary<CardInstanceId,long> _commanderReturnArrivals=new();

    public void OnCardZoneChanged(MatchState state,CardInstanceId card,ZoneId from,ZoneId to,IEffectRuntime runtime)
    {
        ForgetKicked(state, card, from, to);
        ForgetEvoked(state, card, to);
        TrackDashed(state, card, to);
        TrackEscaped(state, card, to);
        TrackPlotted(state, card, to);
        TrackWarped(state, card, to);
        TrackImpending(state, card, to, runtime);
        TrackBlitzed(state, card, from, to);
        TrackForetold(state, card, to);
        TrackDiscardedMayhem(state, card, from, to);
        TrackSneaked(state, card, to, runtime);
        RevealFaceDownSpell(state, card, from, to);
        PersistUndying.ForgetDeparture(state, card, from);
        ForgetAdventure(state, card, from, to);
        TurnBackToFront(state, card, to);
        if (to.Kind == ZoneKind.Battlefield) DayNight.OnEnter(state, card, runtime);
        BindMadness(state, card, from, to, runtime);
        ZoneChangeReplacements.HandleLibraryArrival(state, card, to, runtime);
        ZoneChangeReplacements.HandleDeathTokenArrival(state, card, to, runtime);
        if (from.Kind == ZoneKind.Battlefield && to.Kind != ZoneKind.Battlefield) ExiledWithIt.Forget(state, card);
        // CR 701.8a: a card put from its owner's hand into their graveyard was discarded (into exile, for madness).
        if (from.Kind == ZoneKind.Hand && (to.Kind == ZoneKind.Graveyard || to.Kind == ZoneKind.Exile
                && state.Cards.TryGet(card)?.Tags.Contains(Madness.Tag) == true) && state.Cards.TryGet(card) is { } discarded)
        {
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnDiscard, $"{discarded.Owner} discards", [card],
                         DiscardTriggers.Supports))
            {
                // "one or more cards": a later card of the same discard joins the waiting trigger (one per batch).
                if (DiscardTriggers.IsBatch(pending.Ability) && _waitingTriggers.Any(waiting => waiting.Source == pending.Source
                        && waiting.Ability.Id == pending.Ability.Id && waiting.EventController?.Player == discarded.Owner)) continue;
                _waitingTriggers.Add(pending with { EventController = new EventController(discarded.Owner, card) });
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
            // "When you cycle ~": the cycled card's own trigger, from the graveyard it was just discarded to.
            if (discarded.Tags.Contains(DiscardTriggers.CycledTag) && to.Kind == ZoneKind.Graveyard)
                foreach (var ability in _pool.GetTriggeredAbilities(state.Cards.GetDefinition(card)).Where(DiscardTriggers.IsSelfCycle))
                {
                    _waitingTriggers.Add(new TriggerEngine.Pending
                    {
                        Id = string.Create(CultureInfo.InvariantCulture, $"{ability.Trigger}:{card}:{_triggers.NextSequence++}"),
                        Ability = ability, Source = card, Controller = discarded.Owner, Reason = "you cycled this card",
                        Targets = ability.Targets,
                    });
                    runtime.Log($"{discarded.Owner} has a waiting trigger: {ability.Name}");
                }
        }
        CollectGraveyardArrivalSelfTriggers(state, card, from, to, runtime);
        RecordZoneFacts(state, card, from, to);
        CollectGraveyardArrivalTriggers(state, card, from, to, runtime);
        CollectGraveyardArrivalBatchTriggers(state, card, from, to, runtime);
        CollectSacrificeTriggers(state, card, from, runtime);
        // "Whenever one or more cards leave your graveyard": one waiting trigger per source and action (GraveyardDepartureTriggers).
        if (from.Kind == ZoneKind.Graveyard && to.Kind != ZoneKind.Graveyard && state.Cards.TryGet(card) is { } departed
            && from == ZoneId.Of(ZoneKind.Graveyard, departed.Owner))
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLeftGraveyard, $"a card left {departed.Owner}'s graveyard", [card],
                         GraveyardDepartureTriggers.Supports))
                if (!_waitingTriggers.Any(waiting => waiting.Source == pending.Source && waiting.Ability.Id == pending.Ability.Id))
                {
                    _waitingTriggers.Add(pending);
                    runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
                }
        // "Whenever an artifact is put into a graveyard from the battlefield": every battlefield-to-graveyard move (BattlefieldToGraveyardTriggers).
        if (from.Kind == ZoneKind.Battlefield && to.Kind != ZoneKind.Battlefield && state.Cards.TryGet(card) is { } putIntoGraveyard)
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnPutIntoGraveyardFromBattlefield,
                         $"{state.Cards.GetDefinition(putIntoGraveyard.Id).Name} left the battlefield", [card],
                         BattlefieldToGraveyardTriggers.Supports))
            {
                _waitingTriggers.Add(pending with { EventController = new EventController(putIntoGraveyard.Controller, card) });
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
        if (to.Kind == ZoneKind.Library && state.Cards.TryGet(card) is { } shuffledIn && shuffledIn.Tags.Remove(ShuffleInsteadOfGraveyard.Tag))
        {
            runtime.Log($"{state.Cards.GetDefinition(card).Name} is revealed and shuffled into its owner's library instead.");
            runtime.ShuffleLibraryExcept(shuffledIn.Owner, []);
        }
        AsEntersLifePayment.Offer(state, card, from, to, runtime);
        AsEntersReveal.Offer(state, card, from, to, runtime);
        AsEntersColorChoice.Offer(state, card, from, to, runtime);
        ModalTriggerChosenModes.Forget(state, card, from, to);
        AsEntersBasicLandTypeChoice.Offer(state, card, from, to, runtime);
        AsEntersCreatureTypeChoice.Offer(state, card, from, to, runtime);
        PrimalClayForms.Offer(state, card, from, to, runtime);
        EntryCounterChoice.Offer(state, card, from, to, runtime);
        Devour.Offer(state, card, from, to, runtime);
        Soulbond.Offer(state, card, from, to, runtime);
        if (from.Kind == ZoneKind.Battlefield && to.Kind != ZoneKind.Battlefield)
        {
            CollectAnimateDeadDeparture(state, card, runtime);
            // CR 610.3: cards exiled "until ~ leaves the battlefield" return as soon as it leaves.
            ExileUntilSourceLeavesEffect.ReturnLinked(state, card, runtime);
            HandExileUntilLeave.ReturnLinked(state, card, runtime);
            // A permanent that leaves is a new object: it is no longer renowned (CR 400.7).
            state.Cards.Get(card).TurnBound.RemoveAll(effect => effect.Kind is RenownEffect.Marker or Echo.Marker);
            // Soulbond: a pairing ends when either creature leaves (CR 702.96c).
            Soulbond.Unpair(state, card);
        }
        if(from.Kind==ZoneKind.Battlefield && to.Kind==ZoneKind.Graveyard && from!=to)
        {
            if (_movingDeaths.TryGetValue(card, out var died) && died.WasCreature) RecordCreatureDeath(state, card);
            CollectEggDeparture(card);
            CollectSoulNetDeath(card);
            CollectDeathWatchers(card, runtime);
            MarkReturnOnDeathEffect.ReturnMarked(state, runtime, card);
            CollectSchemeCreatureDeath(state, card, runtime);
            CollectCounterSourceDeath(state,card,runtime);
            if (_movingDeaths.TryGetValue(card, out var death) && death.WasCreature
                && state.Cards.Get(card) is { IsFaceDown: false } solemn
                && state.Cards.GetDefinition(card).Name == SolemnSimulacrumRecipe.Name)
                _waitingTriggers.AddRange(_triggers.CollectSelfDeath(state, runtime, card, solemn.Controller,
                    "The creature died.", SolemnSimulacrumRecipe.SupportsDeath));
            // CR 700.4/700.7: a self-reference does not require the object to still be a creature.
            if (death.HadPrintedAbilities
                && state.Cards.GetDefinition(card).Name == "Purple-Crystal Crab")
                _waitingTriggers.AddRange(_triggers.CollectSelfDeath(state, runtime, card, death.Controller,
                    "The creature died.", FixedSelfDeathDrawRecipe.Supports));
            // "Whenever a creature dealt damage by ~ this turn dies": the sources that damaged the dying creature.
            if (_damagedDeaths.Remove(card, out var damagers) && _movingDeaths.TryGetValue(card, out var damaged) && damaged.WasCreature)
                foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnDamagedCreatureDied,
                             "A creature dealt damage by this source died.", damagers, DamagedDeathTriggers.Supports))
                {
                    _waitingTriggers.Add(BindDeathObservation(pending, damaged, card));
                    runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
                }
            // Generic own-death sentences: every way to the graveyard from the battlefield, "dies" only for a creature.
            if (_movingDeaths.TryGetValue(card, out var moved) && moved.HadPrintedAbilities)
                foreach (var pending in _triggers.CollectSelfDeath(state, runtime, card, moved.Controller,
                             "The permanent went to a graveyard from the battlefield.",
                             (definition, ability) => IsGenericOwnDeath(definition, ability)
                                 && (moved.WasCreature || ExactTriggerFallback.OwnGraveyardBody(definition.Name, ability.Text) is { Dies: false })))
                {
                    _waitingTriggers.Add(BindDeathObservation(pending, moved, card));
                    runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
                }
            CollectLastKnownDeath(state, card, runtime);
            CollectSpellbombGraveyardTrigger(state, card, runtime);
            // CR 603.3a/603.10a: record the last battlefield controller before retiring object state.
            if (state.Cards.Get(card) is { IsFaceDown: false } deceased
                && FixedDeathTokenRecipe.IsDeathCandidate(state.Cards.GetDefinition(card).Name))
                foreach (var pending in _triggers.CollectSelfDeath(state, runtime, card, deceased.Controller,
                    "The creature died.", FixedDeathTokenRecipe.Supports))
                    _waitingTriggers.Add(pending);
            if (state.Cards.Get(card) is { IsFaceDown: false } artifact
                && ArtifactEntryGraveyardDrawRecipe.CollectsGraveyardDrawOnMove(state.Cards.GetDefinition(card).Name))
                foreach (var pending in _triggers.CollectSelfDeath(state, runtime, card, artifact.Controller,
                    "The artifact went to a graveyard from the battlefield.", ArtifactEntryGraveyardDrawRecipe.CollectsGraveyardDrawOnMove))
                    _waitingTriggers.Add(pending);
            if (state.Cards.Get(card) is { IsFaceDown: false } reanimator
                && SmallCreatureReanimationRecipe.Knows(state.Cards.GetDefinition(card).Name))
                foreach (var pending in _triggers.CollectSelfDeath(state, runtime, card, reanimator.Controller,
                    "The creature died.", SmallCreatureReanimationRecipe.Supports))
                    _waitingTriggers.Add(CaptureCounterSource(state, pending, lastKnown: 0));
        }
        if (to.Kind == ZoneKind.Battlefield)
            AscendRecipe.OnBattlefieldArrival(state, state.Cards.Get(card).Controller, runtime);
        var entered = from.Kind != ZoneKind.Battlefield && to.Kind == ZoneKind.Battlefield;
        HandleCardZoneChanged(state,card,from,to, entryCountersInitialized: entered);
        // CR 603.6: arrival, not casting, causes entry triggers. Collect once per real entry move.
        if(entered)
        {
            // CR 602.12b first: the printed loyalty is on the permanent as it enters, so a trigger
            // that reads the object never sees the version without it.
            SeedPrintedLoyaltyOnArrival(state,card,runtime);
            NoteCastEntry(state, card, from);
            SpentManaEntry.Apply(state, card, from, runtime);
            // CR 702.62a: a creature cast with suspend has haste.
            if (state.Cards.Get(card).Tags.Remove(Suspend.HasteTag))
                state.Cards.Get(card).TurnBound.Add(new TurnBoundEffect(EntryCounterChoice.HasteKind, MagicKeywords.Haste, null));
            // Power-up abilities are cheaper the turn their permanent entered (CR 702.193a); only those permanents keep the mark.
            if (state.Cards.Get(card) is { IsFaceDown: false } arrived
                && (_pool.GetActivatedAbilities(state.Cards.GetDefinition(card)).Any(ability => ability.Activation.Contains(PowerUpCostReduction.Instance))
                    // "Activate only if this land entered this turn" (ActivateOnlyIfCondition) reads the same mark.
                    || state.Cards.GetDefinition(card).OracleText.Contains(" entered this turn", StringComparison.Ordinal)))
                arrived.TurnBound.Add(new TurnBoundEffect(PowerUpCostReduction.EnteredThisTurn, null, state.TurnNumber));
            CollectEntryTriggers(state,card,runtime);
            CollectLandEntryTriggers(state,card,runtime);
        }
    }

    public void OnCardZoneChanged(MatchState state,CardInstanceId card,ZoneId from,ZoneId to)
        => HandleCardZoneChanged(state,card,from,to, entryCountersInitialized: false);

    private void HandleCardZoneChanged(MatchState state,CardInstanceId card,ZoneId from,ZoneId to,bool entryCountersInitialized)
    {
        AsEntersCopy.EndCopy(state, card, from, to);
        TrackExileReturnDeparture(state, card, from);
        if(from==to)
        {
            // CR 400.8 / 903.9a: re-exile is a fresh arrival, not permission to reuse an old answer.
            if(to.Kind==ZoneKind.Exile && Commander?.IsDesignatedCommander(card)==true)
                RecordCommanderReturnArrival(card,to);
            return;
        }
        // A spell's payment origin mark lives only while it waits on the stack (MagicRules.SpellPaymentSnapshots.cs).
        if (from == ZoneId.Stack) UnmarkSpellPaymentOrigin(state, card);
        if (from == ZoneId.Stack && _balances.Count != 0)
            foreach (var id in _balances.Keys.Where(id => _balances[id].Source == card).ToArray()) _balances.Remove(id);
        InvalidateCastingDiscardCosts(card, from);
        InvalidateCastingSacrificeCosts(card, from, to);
        RetireCastingSacrificeValue(card, from);
        // Capture the old object's last-known count before counter retirement and incarnation change.
        if (from.Kind == ZoneKind.Battlefield && to.Kind != ZoneKind.Battlefield) FreezeTriggerEventController(state, card);
        if (from.Kind == ZoneKind.Battlefield && to.Kind != ZoneKind.Battlefield) RememberDepartingInstillHost(state, card);
        CaptureCounterSourceDeparture(state,card,from,to);
        // CR 122.2: counters belong to the prior zone object, not its reused physical ID.
        if (!entryCountersInitialized) state.Cards.TryGet(card)?.Counters.Clear();
        if(from.Kind==ZoneKind.Battlefield && state.Cards.TryGet(card) is { } departed)
        {
            if(state.PhaseContext is MagicCombatContext combat)
                combat.BlockingCreatures?.Remove(card);
            // CR 400.7: these properties belong to the departed permanent, not its next incarnation.
            departed.Damage=0;
            AddedCharacteristics.Retire(departed);
            RecordFaceDownDeparture(departed);
            departed.Tags.Remove(EnduringReturn.ReplacementTag);
            departed.Tags.Remove(TokenCopy.NotLegendaryTag);
            departed.IsTapped=false;
            departed.IsFaceDown=false;
            departed.Controller=departed.Owner;
        }
        RetireResolvedBattlefieldModifiers(state,card,from,to);
        TrackAuraBattlefieldIncarnation(card,from,to);
        TrackHandTopSourceDeparture(state,card,from,to);
        RetireAuraAttachmentsOnZoneChange(state,card,from,to);
        RetireEquipmentAttachmentsOnZoneChange(state,card,from,to);
        OnSignatureSpellZoneChanged(state,card,to);
        if(Commander?.IsDesignatedCommander(card)!=true) return;
        var moved=state.Cards.Get(card);
        if(to.Kind==ZoneKind.CommandZone)
        {
            moved.Controller=moved.Owner;
            moved.IsFaceDown=false;
            moved.IsTapped=false;
        }
        RecordCommanderReturnArrival(card,to);
    }

    private void RecordCommanderReturnArrival(CardInstanceId card,ZoneId to)
    {
        var version=checked(++_commanderReturnMove);
        _commanderReturnMoves[card]=version;
        _commanderReturnArrivals.Remove(card);
        // An Oathbreaker whose owner already declined the command zone before the move is not asked again (906.10).
        var declined=SkipsOathbreakerArrivalQuestion(card,to);
        if(to.Kind is ZoneKind.Graveyard or ZoneKind.Exile && !declined) _commanderReturnArrivals[card]=version;
    }

    private static string CommanderReturnAbilityId(CardInstanceId card,long version) =>
        FormattableString.Invariant($"{CommanderReturnAbilityPrefix}{card.Value}:{version}");

    private void OfferCommanderReturns(MatchState state,IEffectRuntime runtime,ICollection<string> applied)
    {
        if(state.PendingDecisions.Count>0) return;
        var arrivals=_commanderReturnArrivals.OrderBy(item=>item.Key.Value).ToArray();
        _commanderReturnArrivals.Clear();
        foreach(var (id,version) in arrivals)
        {
            var card=state.Cards.TryGet(id);
            if(card is null || Commander?.IsDesignatedCommander(id)!=true
                || card.Zone.Kind is not (ZoneKind.Graveyard or ZoneKind.Exile) || state.Player(card.Owner).HasLost) continue;
            if(IsOathbreakerMatch)
                // The Oathbreaker's own words for the same question (MagicRules.OathbreakerReturns.cs).
                runtime.CreateDecision(OathbreakerReturnQuestion(runtime,card,CommanderReturnAbilityId(id,version)));
            else
            runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(),card.Owner,DecisionKind.YesNo,
                "Put your commander into the command zone? (CR 903.9a)",
                new[] { new DecisionOption(CommanderReturnOption,"Return to command zone",id),
                    new DecisionOption(DecisionOptions.Decline,"Keep in the current zone",id) },
                abilityId:CommanderReturnAbilityId(id,version)));
            applied.Add($"Commander return choice offered to {card.Owner}.");
        }
    }

    private bool ApplyCommanderReturn(MatchState state,DecisionRequest request,DecisionAnswer answer,IEffectRuntime runtime,
        out DecisionValidation result)
    {
        result=DecisionValidation.Ok;
        if(request.AbilityId?.StartsWith(CommanderReturnAbilityPrefix,StringComparison.Ordinal)!=true) return false;
        var parts=request.AbilityId[CommanderReturnAbilityPrefix.Length..].Split(':');
        if(parts.Length!=2 || !long.TryParse(parts[0],NumberStyles.None,CultureInfo.InvariantCulture,out var id) || id<=0
            || !long.TryParse(parts[1],NumberStyles.None,CultureInfo.InvariantCulture,out var version) || version<=0
            || request.AbilityId!=CommanderReturnAbilityId(new CardInstanceId(id),version))
        { result=DecisionValidation.Fail("Invalid Commander return request.");return true; }
        var card=state.Cards.TryGet(new CardInstanceId(id));
        // A queued choice cannot move a later zone incarnation of this physical card.
        if(card is null || card.Owner!=request.Player || state.Player(request.Player).HasLost
            || Commander?.IsDesignatedCommander(card.Id)!=true
            || !_commanderReturnMoves.TryGetValue(card.Id,out var current) || current!=version
            || card.Zone.Kind is not (ZoneKind.Graveyard or ZoneKind.Exile)) return true;
        if(answer.SelectedOptionIds.Single()==CommanderReturnOption)
            runtime.MoveCard(card.Id,ZoneId.Of(ZoneKind.CommandZone,card.Owner));
        return true;
    }
}
