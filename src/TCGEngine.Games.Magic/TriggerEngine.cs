// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Fires triggered abilities when the game reaches their condition.
/// </summary>
/// <remarks>
/// <para>
/// Without this, every triggered ability in the catalogue is a card that sits there doing nothing.
/// The enum in the core named eleven triggers and nothing read them: the abilities could be
/// registered, displayed, serialised into a replay - and never once happen.
/// </para>
/// <para>
/// CR 603.3 / 117.5: a trigger waits for the next priority boundary, not for permission to trigger.
/// Placement and resolution are separate: players may respond after placement. The rules module
/// handles the supported automatic placement cases; simultaneous ordering and target choices need
/// their own authoritative decisions and must not be replaced by immediate effect execution.
/// </para>
/// <para>
/// What is fired today: the eleven triggers the core names, for permanents and players alike. The
/// battlefield scan skips a trigger whose source is no longer there (CR 603.6d); the dying card's
/// own "when this dies" sentence is collected by <see cref="CollectSelfDeath"/> instead, which
/// refuses a card that was exiled, because that card did not die.
/// </para>
/// </remarks>
public sealed class TriggerEngine
{
    private readonly MagicRules _rules;
    private readonly MagicCardPool _pool;

    public TriggerEngine(MagicRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _rules = rules;
        _pool = rules.Pool;
    }

    /// <summary>Counter the engine stamps on each waiting trigger, for logs and tests.</summary>
    private long _nextId;

    internal long NextSequence
    {
        get => _nextId;
        set => _nextId = value;
    }

    /// <summary>One trigger that has fired and is waiting for its controller.</summary>
    /// <remarks>
    /// A record so that two references to the same waiting trigger are equal. The rules remove one by
    /// identity, and a client that read the list, held a pending trigger and named it later would
    /// otherwise be talking about a different object than the one it read - and its choice would be
    /// silently ignored.
    /// </remarks>
    public sealed record Pending
    {
        public required string Id { get; init; }

        public required TriggeredAbility Ability { get; init; }

        public required CardInstanceId Source { get; init; }

        public required PlayerId Controller { get; init; }

        public EventController? EventController { get; init; }
        public ObjectIncarnation? TriggerObject { get; init; }

        /// <summary>What fired it, in the rules' own words, so a log line can say so.</summary>
        public required string Reason { get; init; }

        /// <summary>
        /// The creature that caused the trigger, when the event names one.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Empty for every trigger whose event has no subject - "whenever you draw a card", "at the
        /// beginning of your upkeep". Optional rather than required, because a required field would
        /// force every existing trigger site to invent a subject, and a fabricated one is worse than
        /// an honest "this event has no subject".
        /// </para>
        /// <para>
        /// It is here because "whenever enchanted creature attacks" has to name the creature, and
        /// the effect that follows usually needs it: "its controller loses 1 life", "exile it". A
        /// trigger that fired without saying which creature fired leaves the effect to guess, and
        /// guessing is how a card damages the wrong player.
        /// </para>
        /// </remarks>
        public IReadOnlyList<CardInstanceId> EventSubjects { get; init; } = Array.Empty<CardInstanceId>();
        public IReadOnlyList<ITargetSpec> Targets { get; init; } = Array.Empty<ITargetSpec>();

        // Capture at the triggering event, before departure or a new incarnation can re-choose.
        public string? ChosenCreatureType { get; init; }

        /// <summary>The triggering event's amount, for an ability that says "that much" / "that many".</summary>
        public int? EventAmount { get; init; }

        /// <summary>The last-known power and toughness of the creature a death trigger observed (DeathLki).</summary>
        public int? EventPower { get; init; }
        public int? EventToughness { get; init; }

        /// <summary>Chosen bottom-to-top slot while the controller selects targets for a batch.</summary>
        public int? PlacementOrder { get; init; }

        /// <summary>The exact pending target choice after placement has begun.</summary>
        public long? TargetDecisionId { get; init; }

        public override string ToString() => $"{Reason}: {Ability.Name}";
    }

    /// <summary>
    /// Collects every trigger in play whose condition the event satisfies.
    /// </summary>
    /// <remarks>
    /// Collects rather than fires. The caller decides what to do with them, because "which triggers
    /// are waiting" is a question the rules ask at several points, and answering it by firing would
    /// make the question destructive.
    /// </remarks>
    /// <param name="ereignis">
    /// The cards the event names, for triggers that have a subject. Empty for events that do not.
    /// </param>
    public IReadOnlyList<Pending> Collect(
        MatchState state,
        IEffectRuntime runtime,
        TriggerType trigger,
        string reason,
        IReadOnlyList<CardInstanceId>? ereignis = null,
        Func<CardDefinition, TriggeredAbility, bool>? include = null,
        PlayerId? controller = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(runtime);

        var pending = new List<Pending>();

        // Ordered by instance id so the same game state always produces the same order, and a
        // replay of the same actions fires the same triggers in the same sequence. Collect order is
        // stack order once a player chooses, but which triggers are waiting must not depend on a
        // dictionary's iteration order.
        // A card in its owner's graveyard is walked too, for the triggers that function there (GraveyardSelfReturn), and a
        // vanguard card in its command zone, whose triggered abilities may trigger there (CR 902.7, 113.6p).
        foreach (var card in state.Cards.All()
                     .Where(c => (c.Zone.Kind is ZoneKind.Battlefield && MagicRules.HasPrintedAbilities(c)
                             || c.Zone.Kind is ZoneKind.Graveyard && c.Zone == ZoneId.Of(ZoneKind.Graveyard, c.Owner) && c.Controller == c.Owner
                             || VanguardAvatars.FunctionsFromCommandZone(c))
                         && (controller is null || c.Controller == controller))
                     .OrderBy(c => c.Id.Value))
        {
            // Titania's Song: an animated artifact has lost all its abilities, so none of its
            // triggers are collected while the song (or its lingering form) applies.
            // Phasing: a phased-out permanent is treated as though it does not exist.
            if (card.PhasedOut || TitaniaSongStatics.Applies(state, card)) continue;
            var definition = state.Cards.GetDefinition(card.Id);
            var inGraveyard = card.Zone.Kind is ZoneKind.Graveyard;

            // Triggered abilities granted by an attached Aura or Equipment are the creature's own while attached (GrantedAbilities),
            // judged against the granted text as a definition of their own.
            foreach (var (abilityDefinition, ability) in _pool.GetTriggeredAbilities(definition).Select(own => (definition, own))
                         .Concat(inGraveyard ? Enumerable.Empty<(CardDefinition, TriggeredAbility)>() : GrantedAbilities.TriggersFor(state, card)))
            {
                if (GraveyardSelfReturn.FunctionsInGraveyard(abilityDefinition, ability) != inGraveyard) continue;
                // Counter-source deaths are collected at the actual graveyard move, including SBA
                // and sacrifice deaths. A later destruction event must not collect them twice.
                if (include is not null ? !Includes(include, abilityDefinition, ability) : BlackMarketRecipe.IsDeath(abilityDefinition, ability)
                    || FixedDeathTokenRecipe.Supports(abilityDefinition, ability) || DeathCounterDrawRecipe.SupportsDraw(abilityDefinition, ability)
                    || HangarbackWalkerRecipe.Supports(abilityDefinition, ability) || LifebloodHydraRecipe.Supports(abilityDefinition, ability) || ChasmSkulkerTriggers.Supports(abilityDefinition, ability)
                    || ArtifactEntryGraveyardDrawRecipe.CollectsGraveyardDrawOnMove(abilityDefinition, ability)
                    || SolemnSimulacrumRecipe.SupportsDeath(abilityDefinition, ability)
                    || HydroidKrasisRecipe.Supports(abilityDefinition, ability) || VariableEntryCreatureFollowups.SupportsGoldvein(abilityDefinition, ability)
                    || FixedSelfDeathDrawRecipe.Supports(abilityDefinition, ability)
                    || SmallCreatureReanimationRecipe.Supports(abilityDefinition, ability)
                    // Per-attacker triggers are collected once for each attacking creature (MagicRules.DeclareAttackers).
                    || CreatureAttackTriggers.IsPerAttacker(ability)
                    // The Basilisk recipe collects from individual reciprocal block pairs instead.
                    || ability.Effects is [BasiliskCombatRecipe.Instruction])
                    continue;
                // The event the caller asked about has to match the event the ability listens for.
                // Without this the parameter was never used and every Collect returned every trigger
                // on the battlefield: one death made a Black Market count it and pay out, because
                // the "at the beginning of your precombat main phase" ability was handed over as if
                // a death had caused it. Every other caller was getting the same wrong answer.
                if (ability.Trigger != trigger)
                    continue;

                if (!Satisfied(state, runtime, ability, card, ereignis))
                    continue;
                // "This ability triggers only once each turn." (recorded as it is put on the stack)
                if (TriggerOncePerTurn.IsLimited(ability) && TriggerOncePerTurn.UsedThisTurn(state, card, ability)) continue;

                pending.Add(new Pending
                {
                    Id = $"{trigger}:{card.Id}:{_nextId++}",
                    Ability = ability,
                    Source = card.Id,
                    Controller = card.Controller,
                    Reason = reason,
                    Targets = ability.Targets,
                    ChosenCreatureType = ability.Effects is [ChosenTypeTopCardEffect]
                        ? CreatureTypeChoice.Of(state, card.Id) ?? string.Empty : null,
                });
            }
        }

        return pending;
    }

    // A modal trigger is collected wherever its head would be: the caller's predicate judges its single-instruction twin.
    private static bool Includes(Func<CardDefinition, TriggeredAbility, bool> include, CardDefinition definition, TriggeredAbility ability) =>
        OracleInterpreter.ModalAware(include, definition, ability);

    internal Pending BindSelfCast(StackEntry spell, TriggeredAbility ability) => new()
    {
        Id = $"{TriggerType.OnSpellCast}:{spell.SourceCard}:{_nextId++}",
        Ability = ability,
        Source = spell.SourceCard,
        Controller = spell.Controller,
        Reason = "You cast this spell",
        Targets = ability.Targets,
    };

    /// <summary>
    /// Collects the death sentences of the permanent that just died.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A second path, because the first one cannot reach the card.</b> <see cref="Collect"/> walks
    /// what is on the battlefield, and a permanent that died is in the graveyard by the time the
    /// event is read - so "when this creature dies" was the one death sentence the engine could
    /// never collect, and the audit refused the whole family for that reason.
    /// </para>
    /// <para>
    /// <b>Only its own sentence.</b> The dying card is handed over as the event's subject, so
    /// <see cref="DiesAsItselfCondition"/> is satisfied for this card and for nothing else; a sentry
    /// standing next to it does not fire. CR 603.6d covers leaves-the-battlefield triggers, not this
    /// one: the death happened, and the ability is independent of its source once it has triggered.
    /// </para>
    /// </remarks>
    /// <param name="id">The card that died. Has to be in a graveyard.</param>
    /// <param name="controller">Its controller at the moment it died, from the event.</param>
    public IReadOnlyList<Pending> CollectSelfDeath(
        MatchState state,
        IEffectRuntime runtime,
        CardInstanceId id,
        PlayerId controller,
        string reason) => CollectSelfDeath(state, runtime, id, controller, reason, null);

    /// <summary>Own-death sentences a recipe collects from its own zone-move hook.</summary>
    internal static bool IsRecipeOwnedDeath(CardDefinition definition, TriggeredAbility ability) =>
        BlackMarketRecipe.IsDeath(definition, ability)
        || FixedDeathTokenRecipe.Supports(definition, ability) || DeathCounterDrawRecipe.SupportsDraw(definition, ability)
        || HangarbackWalkerRecipe.Supports(definition, ability) || LifebloodHydraRecipe.Supports(definition, ability) || ChasmSkulkerTriggers.Supports(definition, ability)
        || ArtifactEntryGraveyardDrawRecipe.CollectsGraveyardDrawOnMove(definition, ability)
        || SolemnSimulacrumRecipe.SupportsDeath(definition, ability)
        || VariableEntryCreatureFollowups.SupportsGoldvein(definition, ability)
        || FixedSelfDeathDrawRecipe.Supports(definition, ability)
        || CorpseAugurRecipe.SupportsDeath(definition, ability)
        || SmallCreatureReanimationRecipe.Supports(definition, ability);

    internal IReadOnlyList<Pending> CollectSelfDeath(
        MatchState state,
        IEffectRuntime runtime,
        CardInstanceId id,
        PlayerId controller,
        string reason,
        Func<CardDefinition, TriggeredAbility, bool>? include)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(reason);

        var card = state.Cards.TryGet(id);

        // Graveyard only: a card that was exiled instead of dying has not died, and a card still on
        // the battlefield is the other path's job.
        if (card is null || card.Zone.Kind != ZoneKind.Graveyard)
            return Array.Empty<Pending>();

        var ereignis = new[] { id };
        var pending = new List<Pending>();

        var definition = state.Cards.GetDefinition(id);
        foreach (var ability in _pool.GetTriggeredAbilities(definition))
        {
            // Zone-move-owned triggers do not also collect from legacy destruction or cost callbacks.
            if (ability.Trigger != TriggerType.OnDestroyed
                || (include is not null ? !Includes(include, definition, ability)
                    : IsRecipeOwnedDeath(definition, ability) || MagicRules.IsGenericOwnDeath(definition, ability)))
                continue;

            if (!Satisfied(state, runtime, ability, card, ereignis))
                continue;

            pending.Add(new Pending
            {
                Id = $"{TriggerType.OnDestroyed}:{id}:{_nextId++}",
                Ability = ability,
                Source = id,
                Controller = controller,
                Reason = reason,
                Targets = ability.Targets,
            });
        }

        return pending;
    }

    /// <summary>True when the trigger's own condition holds for this permanent.</summary>
    private bool Satisfied(
        MatchState state,
        IEffectRuntime runtime,
        TriggeredAbility ability,
        CardInstance card,
        IReadOnlyList<CardInstanceId>? ereignis)
    {
        // The condition itself is carried by the ability's effect list, not by a predicate here: an
        // ability that draws a card and an ability that searches its library both trigger on the
        // same event, and only the effects differ. What is checked here is only the parts that
        // depend on the permanent - summoning sickness and a card that has left play.
        foreach (var condition in ability.Conditions)
        {
            var ctx = new EffectContext(
                state,
                card.Controller,
                new AbilityResolution(
                    default, ability, card.Id, card.Controller, Array.Empty<CardInstanceId>()),
                runtime);

            // Eine Bedingung, die sich fuer ein Ereignis interessiert, bekommt es hier - und nur
            // hier. ICondition hat keinen Platz dafuer, und eine zweite Schnittstelle waere eine
            // zweite Art, Bedingungen zu pruefen, an der man sie vergisst.
            //
            // "as" und nicht "is": eine Bedingung, die kein Ereignis braucht, sieht keine - und
            // eine, die es braucht und keines bekommt, feuert nicht. Das ist die sichere Richtung:
            // eine Karte, die nicht feuert, ist ein sichtbarer Fehler, eine, die bei jedem Angriff
            // feuert, ist ein verdeckter.
            var pruef = condition as IEventAwareCondition;

            if (pruef is not null
                ? !pruef.IsMetFor(ctx, ereignis ?? Array.Empty<CardInstanceId>())
                : !condition.IsMet(ctx))
                return false;
        }

        // An intervening "if" (CR 603.4): the ability triggers only while its condition holds.
        foreach (var gate in ability.Effects.OfType<InterveningIfGate>())
            if (!gate.Holds(_rules, state, card.Id)) return false;

        return true;
    }

    /// <summary>Pushes a waiting trigger onto the stack, to resolve like any other object (CR 603.4).</summary>
    /// <param name="targets">
    /// The cards the controller chose for this trigger, by target slot.
    /// </param>
    /// <remarks>
    /// A trigger that names a target gets its choice here, and it has to get it here: "when this
    /// creature enters, return target card from your graveyard" - Eternal Witness, in 9 of the 82
    /// decks - cannot be put on the stack without knowing which card, and passing an empty list made
    /// every targeted trigger resolve against nothing and log that it found nothing. That is a card
    /// that works in a deck with no graveyard and silently fails in a deck with one.
    /// </remarks>
    public void PutOnStack(
        MatchState state,
        IEffectRuntime runtime,
        Pending pending,
        StackItemId itemId,
        AbilityInstanceId abilityId,
        IReadOnlyList<CardInstanceId>? targets = null) => PutOnStack(state, runtime, pending, itemId, abilityId, targets, null);

    internal void PutOnStack(MatchState state, IEffectRuntime runtime, Pending pending, StackItemId itemId,
        AbilityInstanceId abilityId, IReadOnlyList<CardInstanceId>? targets, IReadOnlyList<PlayerId>? playerTargets,
        IReadOnlyList<StackItemId>? stackTargets = null)
    {
        ArgumentNullException.ThrowIfNull(pending);

        var chosenModes = pending.Ability.Effects is [ChosenTypeTopCardEffect]
            ? new[] { pending.ChosenCreatureType ?? string.Empty }
            : EventAmount.Uses(pending.Ability) ? EventAmount.Modes(pending.EventAmount ?? 0)
            : DeathLki.Uses(pending.Ability) ? DeathLki.Modes(pending.EventPower ?? 0, pending.EventToughness ?? 0)
            : null;
        var resolution = new AbilityResolution(
            abilityId,
            pending.Ability,
            pending.Source,
            pending.Controller,
            targets ?? Array.Empty<CardInstanceId>(),
            chosenModes: chosenModes,
            stackTargets: stackTargets, playerTargets: playerTargets) { EventController = pending.EventController, TriggerObject = pending.TriggerObject };

        // The target is public once announced; the private option list is not.
        var targetLabel = playerTargets is [var recipient] ? $" → {state.Player(recipient).DisplayName}" : string.Empty;
        var entry = new StackEntry(
            itemId,
            pending.Source,
            abilityId,
            $"{pending.Ability.Name} ({pending.Reason}){targetLabel}",
            pending.Controller,
            resolution,
            StackItemKind.TriggeredAbility);

        _rules.TransferCounterSource(pending, abilityId);
        state.PushStack(entry);
        _rules.TrackEntryLoot(resolution);
        _rules.TrackEntryRummage(resolution);
        runtime.Emit(new AbilityActivatedEvent(pending.Controller, abilityId, pending.Source));
        runtime.Emit(new StackItemPushedEvent(entry.Id, entry.Description));
    }
}


/// <summary>
/// A condition that needs to know which cards the event names.
/// </summary>
/// <remarks>
/// <para>
/// <b>A second interface, deliberately, not a second parameter.</b> Almost every condition asks
/// about the board - how many lands, how many creatures, whether a card is yours - and an event
/// parameter on <see cref="ICondition"/> would make every one of them carry something they do not
/// use. The engine asks once, at the point where the event is known.
/// </para>
/// <para>
/// <b>Opt-in, so a condition that does not implement this keeps its old behaviour.</b> Nothing
/// changes for the conditions already there, and a new one is written against this interface only
/// when the event is what it is about.
/// </para>
/// </remarks>
public interface IEventAwareCondition : ICondition
{
    /// <summary>Whether the condition is met for the cards the event names.</summary>
    /// <param name="ctx">The context, for the board.</param>
    /// <param name="ereignis">The cards the event names, empty for an event that names none.</param>
    bool IsMetFor(EffectContext ctx, IReadOnlyList<CardInstanceId> ereignis);
}
