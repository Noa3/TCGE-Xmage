// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// The ordinary priority window of <see cref="HeuristicMagicBot"/>, decided from one authorized
/// player projection only.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this is.</b> The legacy <c>Decide</c> entry point receives the whole
/// <see cref="MatchState"/>. This callback instead receives
/// exactly what the seat may see - its own hand, the public table, everyone else's hand count - and
/// chooses from the exact offers the rules already produced. It never constructs an action and
/// never pays for anything the projection did not disclose.
/// </para>
/// <para>
/// <b>The combat steps are not re-decided here.</b> Attacks, blocks and damage assignment have
/// their own view-only policies, and every driver prefers them; they are delegated to rather than
/// re-scored so the two answers for one step cannot drift apart.
/// </para>
/// <para>
/// <b>Ambiguity is refused, not guessed.</b> A card whose current metadata is absent, concealed or
/// duplicated is dropped before it can justify anything, and a printing is resolved from the
/// disclosed name/oracle/types/printed cost/set/collector only when exactly one registered
/// definition matches. A projection that contradicts itself therefore funds nothing instead of
/// funding the wrong card.
/// </para>
/// <para>
/// <b>The interface protects the input, not the process.</b> Nothing here stops other in-process
/// code from reading the engine. What the contract guarantees is that this callback is handed only
/// this projection and returns only one of its offers.
/// </para>
/// </remarks>
public sealed partial class HeuristicMagicBot
{
    private const long PlannedActionScore = 100;
    // Spend already available mana on a genuinely unattached Equipment before a competing cast
    // consumes it. This does not tap sources speculatively for Equip.
    private const long UnattachedEquipScore = 110;
    private const long LandDropScore = 40;
    // An already offered cast is authorized by the engine, independently of the funding estimate.
    // Unknown current source characteristics are not used for strategic scoring.
    private const long UnpricedCastScore = -5;
    // A tap nobody planned is mana that empties at the end of the step (CR 202.2), so passing is
    // strictly better than an unplanned activation.
    private const long UnplannedTapScore = -10;

    /// <summary>Chooses one of this view's own offers, or the offered pass when nothing is worth doing.</summary>
    public GameAction? DecideAction(PlayerView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        // An ordinary action needs a live priority holder with no question outstanding. A projection
        // that lost its owner, that seats its owner twice, or that hands priority to somebody else
        // is not a position this policy can answer.
        if (view.Outcome is not null || !view.Viewer.IsValid || view.PriorityPlayer != view.Viewer
            || view.PendingDecisions.Count != 0) return null;
        var self = view.Players.Where(player => player.Id == view.Viewer).Take(2).ToArray();
        if (self.Length != 1 || self[0].HasLost) return null;

        // Only this seat's own offers are candidates. A foreign offer is not selected even when it
        // would score best, and a projection with no own offer has no ordinary action to take.
        var offers = WithoutLosingPacts(view, view.LegalActions.Where(offer => offer.Action.Player == view.Viewer).ToArray());
        if (offers.Length == 0) return null;

        // Ultra: the offer its lookahead chose for exactly these offers, if any (HeuristicMagicBot.Ultra.cs).
        if (_ultraConclusion is not null && TakeUltraConclusion(view) is { } ultra) return ultra;

        // The combat steps own their declarations; the existing view-only policies answer them.
        if (offers.Any(offer => offer.Action is DeclareAttackersAction)) return DecideAttacks(view);
        if (offers.Any(offer => offer.Action is DeclareBlockersAction)) return DecideBlocks(view);
        if (offers.Any(offer => offer.Action is AssignCombatDamageAction)) return DecideCombatDamage(view);

        // A pass-only window needs neither printing resolution nor funding analysis.
        // Preserve the exact first offered pass without consuming strategy randomness.
        if (offers.All(offer => offer.Action is PassPriorityAction or ConcedeAction))
            return OfferedPass(offers);

        // Vanguard: Momir Vig's avatar spends the turn's mana itself (HeuristicMagicBot.Vanguard.cs).
        if (DecideMomirVig(view, offers) is { } momirVig) return momirVig;

        // Hard: the same planner with better targets and a fuller mana plan (HeuristicMagicBot.Hard.cs).
        if (PlaysHard) return DecideHardAction(view, offers, self[0]);

        // One current, unambiguous, disclosed description per card, plus the registered definition
        // that description resolves to. Both are rebuilt from this view; nothing is remembered
        // between calls, and InspectableCards is never read as a live characteristic.
        var cards = ObservedCards(view);
        var definitions = ResolveObservedDefinitions(cards);
        var battlefield = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield)
            .SelectMany(zone => zone.Cards).Where(card => card.Revealed).Select(card => card.Id).ToHashSet();

        // The shared bounded planner decides the funding and the cast that funding pays for, over a
        // reduced copy of this view: the same zones, offers and pools, and only the disclosed,
        // unambiguous card details, with their exact ResourceCost and offer ResourceGain values.
        var safeOffers = offers.Where(offer => offer.Action is not ConcedeAction)
            .Where(offer => IsSafeObservedOffer(view, offer.Action, cards, definitions, battlefield)).ToArray();
        var readyOffers = safeOffers.Where(offer => offer.DeferredManaCost is null).ToArray();
        var eligible = EligibleGoal(view, definitions, cards, battlefield);
        // X spells: priced at the X they are worth, or held (HeuristicMagicBot.XSpells.cs). Null without an X card.
        var xWindow = PlanXSpells(view, self[0], readyOffers, cards, definitions, eligible);
        if (xWindow is not null) { readyOffers = xWindow.Offers.ToArray(); cards = xWindow.Cards; }
        var planned = ObservedResourceFundingPolicy.ChooseBotOrdinary(
            ReducedView(view, cards, readyOffers), xWindow is null ? eligible : card => !xWindow.Held.Contains(card.Id) && eligible(card),
            ObservedAbilityGoals(view, cards, definitions, battlefield),
            EligibleActivation(view, definitions, cards, battlefield));
        if (planned is not null && !offers.Any(offer => ReferenceEquals(offer.Action, planned.Action))) planned = null;

        var candidates = readyOffers
            .Select(offer => (Offer: offer, Score: ObservedScore(offer, planned, cards, definitions, FreePlanarRoll(view, self[0]))))
            .ToArray();
        if (candidates.Length == 0) return OfferedPass(offers);

        // Nothing positive is left: the honest answer is the pass the engine offered, never a tap
        // that would empty at the end of the step and never a payment this view cannot price.
        var best = candidates.Max(entry => entry.Score);
        if (best <= 0) return ChooseChannelFunding(view, self[0], safeOffers, cards, definitions, battlefield)
            ?? OfferedPass(offers);

        // Normal and Hard take the deliberate top-ranked offer. Casual varies only between positive
        // moves of comparable worth, so it can never drop a planned payment for a pass in the same
        // window.
        var ranked = _difficulty == BotDifficulty.Casual
            ? candidates.Where(entry => entry.Score > 0 && entry.Score >= best - 2).ToArray()
            : candidates.Where(entry => entry.Score == best).ToArray();
        return _difficulty == BotDifficulty.Casual
            ? ranked[_random.Next(ranked.Length)].Offer.Action
            : ranked[0].Offer.Action;
    }

    /// <summary>Higher is better; every band is a deliberate, readable heuristic.</summary>
    private long ObservedScore(LegalAction offer, LegalAction? planned,
        IReadOnlyDictionary<CardInstanceId, CardView> cards,
        IReadOnlyDictionary<CardInstanceId, CardDefinition> definitions, bool freePlanarRoll) =>
        planned is not null && ReferenceEquals(offer.Action, planned.Action) ? PlannedActionScore
        : offer.Action switch
        {
            // The floor every other score is measured against. It is what the caller gets when the
            // planner can neither fund nor cast anything.
            PassPriorityAction => 0L,
            // Planechase (CR 901.9): the first roll of a turn costs nothing, so it is taken when nothing
            // better is left. A paid roll would spend mana no plan reserved for it and is never chosen.
            TakeSpecialAction { PermissionId: MagicPlanechase.RollPermission } => freePlanarRoll ? FreePlanarRollScore : -1L,
            PlayCardAction play => !cards.TryGetValue(play.Card, out var card) ? UnpricedCastScore
                : card.Types.Contains(MagicCardTypes.Land) ? LandDropScore
                : card.Types.Contains(MagicCardTypes.Creature) ? 90L : 80L,
            ActivateAbilityAction activation => definitions.TryGetValue(activation.Card, out var source)
                && _planningPool.GetActivatedAbilities(source).Any(ability => ability.Id == activation.AbilityId
                    && ability.Effects is [EquipEffect])
                ? cards.TryGetValue(activation.Card, out var equipment) && equipment.AttachedTo is null
                    ? UnattachedEquipScore : UnplannedTapScore
                : definitions.TryGetValue(activation.Card, out source)
                    && source.Abilities.OfType<ActivatedAbility>().Any(ability =>
                        ability.Id == activation.AbilityId && !ability.IsManaAbility) ? 30L : UnplannedTapScore,
            _ => -1L,
        };

    /// <summary>The exact offered pass, or null when this seat was not offered one.</summary>
    private static GameAction? OfferedPass(IReadOnlyList<LegalAction> offers) =>
        offers.FirstOrDefault(offer => offer.Action is PassPriorityAction)?.Action;

    // Below every card play and land drop, above the pass.
    private const long FreePlanarRollScore = 1;

    /// <summary>Whether this seat's next planar die roll is free: its public roll count for this turn is zero (CR 901.9).</summary>
    private static bool FreePlanarRoll(PlayerView view, PlayerViewEntry self) =>
        PlanechaseRolls.TakenOnTurn(self.Resources, view.TurnNumber) == 0;

    /// <summary>
    /// The registered recipes whose known self-use is a wasted card, refused before scoring.
    /// </summary>
    /// <remarks>
    /// Only an exactly resolved definition can justify a targeted cast. An unresolved printing
    /// must not bypass the target-safety policies; an already offered untargeted cast still uses
    /// the engine's own permission rather than an invented rule or funding estimate.
    /// </remarks>
    private bool IsSafeObservedOffer(PlayerView view, GameAction action,
        IReadOnlyDictionary<CardInstanceId, CardView> cards,
        IReadOnlyDictionary<CardInstanceId, CardDefinition> definitions,
        IReadOnlySet<CardInstanceId> battlefield)
    {
        // A cast that asks for X afterwards is a human's path; the bot sizes X from the per-X offers (XSpells.cs).
        if (IsAskedXOffer(action)) return false;
        if (action is ActivateAbilityAction activate && definitions.TryGetValue(activate.Card, out var abilitySource))
        {
            var ability = _planningPool.GetActivatedAbilities(abilitySource).FirstOrDefault(entry => entry.Id == activate.AbilityId);
            if (ability is not null && ability.Targets is [PlayerTargetSpec { OpponentsOnly: false }]
                && ability.Effects is [GainLifeTargetPlayerEffect { Amount: > 0 }])
                return activate.PlayerTargets.Count == 1 && activate.PlayerTargets[0] == view.Viewer
                    && activate.Targets.Count == 0 && activate.StackTargets.Count == 0;
            if (ability is not null && ability.Targets is [PlayerTargetSpec { OpponentsOnly: false }]
                && ability.Effects is [DrawTargetPlayerEffect { Count: > 0 } targetedDraw])
                return activate.PlayerTargets.Count == 1 && activate.PlayerTargets[0] == view.Viewer
                    && activate.Targets.Count == 0 && activate.StackTargets.Count == 0
                    && MagicPublicPlanning.CanReserveDraw(view, targetedDraw.Count, 0);
            if (ability is not null && RemovalAbility(ability))
                return activate.Targets.Count == 1 && activate.PlayerTargets.Count == 0 && activate.StackTargets.Count == 0
                    && UsefulRemovalTarget(view, ability, activate.Targets[0], cards, battlefield);
            if (ability is not null && PositiveAbilityBuff(ability))
                return activate.Targets.Count == 1 && activate.PlayerTargets.Count == 0 && activate.StackTargets.Count == 0
                    && (!ability.Costs.OfType<SacrificeCost>().Any() || activate.Targets[0] != activate.Card)
                    && IsOwnObservedCreature(view.Viewer, activate.Targets[0], cards, battlefield);
            if (ability is not null && ability.Targets is [DamageTargetSpec]
                && ability.Effects is [DamageTargetEffect { Amount: StaticValue { Value: > 0 } }])
                return activate.PlayerTargets.Count == 1 && IsObservedOpponent(view, activate.PlayerTargets[0])
                    && activate.Targets.Count == 0 && activate.StackTargets.Count == 0;
        }
        if (action is not PlayCardAction play) return true;
        if (!definitions.TryGetValue(play.Card, out var definition))
            return play.Targets.Count == 0 && play.PlayerTargets.Count == 0 && play.StackTargets.Count == 0;

        // This conservative policy spends a plain positive buff only on a disclosed creature we control.
        // It does not change which opposing or allied targets a human may legally choose.
        if (IsPlainPositiveStatRecipe(definition))
            return play.Targets.Count == 1 && IsOwnObservedCreature(view.Viewer, play.Targets[0], cards, battlefield);

        // A registered plain counter answers somebody else's waiting stack entry, never our own.
        // The controller is a public fact; no target identity is read.
        if (IsPlainCounter(definition))
            return play.StackTargets.Count == 1
                && MagicPublicPlanning.IsOtherWaitingStackEntry(view, play.StackTargets[0]);

        // A registered "target player draws" spell is only cast where it is a real benefit: on
        // ourselves, and only while the public draw reservations actually leave the cards.
        var draw = TargetPlayerDrawPlan(definition);
        if (draw.Count > 0)
            return play.PlayerTargets.Count == 1 && play.PlayerTargets[0] == view.Viewer
                && MagicPublicPlanning.CanReserveDraw(view, draw.Count, draw.LifeLoss);

        // The balanced drain loses as much as it gains, so pointing it at ourselves is a no-op.
        if (IsPlainTargetPlayerDrain(definition))
            return play.PlayerTargets.Count == 1 && play.PlayerTargets[0] != view.Viewer;

        // Plain healing benefits this seat, not an opponent merely listed first in the offers.
        if (IsPlainTargetPlayerLifeGain(definition))
            return play.PlayerTargets.Count == 1 && play.PlayerTargets[0] == view.Viewer;

        // A registered plain damage spell is not aimed at our own player or a permanent we control.
        // Controller and current zone are public; the target's printed identity is never inspected.
        if (IsCreatureSelfPowerDamageSpell(_planningPool.AsSpellAbility(definition)))
            return play.Targets.Count == 1 && play.PlayerTargets.Count == 0 && play.StackTargets.Count == 0
                && IsUsefulCreatureSelfDamageTarget(view, play.Targets[0], cards, battlefield);
        if (IsPlainPositiveDamageRecipe(definition))
        {
            if (play.PlayerTargets.Count == 1 && play.PlayerTargets[0] == view.Viewer) return false;
            if (play.Targets.Any(id => battlefield.Contains(id)
                && cards.TryGetValue(id, out var target) && target.Controller == view.Viewer)) return false;
        }

        return true;
    }

    /// <summary>
    /// Which of our own hand cards may be paid for right now.
    /// </summary>
    /// <remarks>
    /// In our own empty main phase anything the projection prices may be funded, which is what the
    /// shared planner already did. Outside it the mana does not survive the step, so only a card
    /// that can actually be cast in a response is a goal. A registered plain counter is a goal only
    /// while an opponent has a waiting stack entry to answer, in any window: with nothing to counter
    /// the cast is not offered at all, and tapping for it would only empty the pool. A card this
    /// view cannot resolve cannot justify speculative funding; the separate demo path is unchanged.
    /// </remarks>
    private Func<CardView, bool> EligibleGoal(PlayerView view, IReadOnlyDictionary<CardInstanceId, CardDefinition> definitions,
        IReadOnlyDictionary<CardInstanceId, CardView> cards, IReadOnlySet<CardInstanceId> battlefield)
    {
        var ownEmptyMain = view.ActivePlayer == view.Viewer && view.Stack.Count == 0
            && view.Phase is "PrecombatMain" or "PostcombatMain";
        var otherWaiting = view.Stack.Any(entry => entry.Controller != view.Viewer);
        return card =>
        {
            if (!definitions.TryGetValue(card.Id, out var definition)) return false;
            // A future cast needs a useful recipient too; filtering only funded casts wastes taps.
            if (IsPlainPositiveStatRecipe(definition)
                && !cards.Keys.Any(target => IsOwnObservedCreature(view.Viewer, target, cards, battlefield))) return false;
            if (IsPlainCounter(definition)) return otherWaiting;
            if (IsCreatureSelfPowerDamageSpell(_planningPool.AsSpellAbility(definition))
                && !cards.Keys.Any(target => IsUsefulCreatureSelfDamageTarget(view, target, cards, battlefield))) return false;
            var draw = TargetPlayerDrawPlan(definition);
            if (draw.Count > 0 && !MagicPublicPlanning.CanReserveDraw(view, draw.Count, draw.LifeLoss)) return false;
            return ownEmptyMain || definition.HasType(MagicCardTypes.Instant);
        };
    }

    /// <summary>
    /// Which activations of the seat's own permanents may be funded with mana.
    /// </summary>
    /// <remarks>
    /// A spell in hand and an ability in play compete for the same pool, so an activation is only
    /// worth tapping for when it improves something the seat already controls - an unattached
    /// equipment moving onto a creature of its own - and only in the seat's own main phase with an
    /// empty stack: mana raised for a sorcery-speed ability in any other step is gone at the end of
    /// that step (CR 202.2). Every other activation keeps the previous behaviour of funding casts
    /// only, because an ability whose value this view cannot price is not worth emptying a pool for.
    /// </remarks>
    private Func<CardView, ActivationFundingCost, bool> EligibleActivation(PlayerView view,
        IReadOnlyDictionary<CardInstanceId, CardDefinition> definitions,
        IReadOnlyDictionary<CardInstanceId, CardView> cards, IReadOnlySet<CardInstanceId> battlefield)
    {
        var ownEmptyMain = view.ActivePlayer == view.Viewer && view.Stack.Count == 0
            && view.Phase is "PrecombatMain" or "PostcombatMain";
        return (card, activation) =>
        {
            if (!ownEmptyMain) return false;
            if (!definitions.TryGetValue(card.Id, out var definition)) return false;
            var colors = definition.HasKeyword(MagicKeywords.Devoid)
                ? Array.Empty<string>()
                : card.ManaColors?.Select(MagicKeywords.ProtectionColors.SymbolToName).ToArray();
            if (colors is null || colors.Any(color =>
                !MagicKeywords.ProtectionColors.All.Contains(color, StringComparer.Ordinal))) return false;
            // Equipment's executable ability is derived by the module's attachment reader, not
            // necessarily stored in the general activated-ability table used by the other goals.
            return EquipmentAttachment.ReadAbility(definition)?.Id == activation.AbilityId
                && EquipmentAttachment.IsEquipment(definition)
                // A disclosed creature is not a funding goal if protection makes this particular
                // Equipment unable to target it. The engine still authorizes the eventual action.
                && cards.Any(target => target.Key != card.Id
                    && IsOwnObservedCreature(view.Viewer, target.Key, cards, battlefield)
                    && !colors.Any(color => target.Value.Keywords.Contains(
                        MagicKeywords.ProtectionColors.From(color), StringComparer.OrdinalIgnoreCase)));
        };
    }

    /// <summary>
    /// The registered plain positive-damage recipe, read from the pool's own spell rather than from
    /// a name or a fragment of printed prose.
    /// </summary>
    /// <remarks>
    /// This mirrors the recipe check the legacy full-state filter performs. It is stated again here
    /// because that helper needs a <see cref="MatchState"/> to reach the card, and this policy may
    /// not have one; the two must be kept in step, so the shape is written the same way.
    /// </remarks>
    private bool IsPlainPositiveDamageRecipe(CardDefinition planned)
    {
        if (!_planningPool.HasSpell(planned.Id)) return false;
        return IsPositiveDamageSpell(_planningPool.AsSpellAbility(planned));
    }

    /// <summary>
    /// One current description per card: disclosed in a zone right now, and not duplicated.
    /// </summary>
    /// <remarks>
    /// Duplicate details for one id mean the projection disagrees with itself about that card, so it
    /// is dropped rather than picked between; an id whose zone reference is concealed right now is
    /// dropped for the same reason. This is the only card set anything downstream is allowed to see.
    /// </remarks>
    private static Dictionary<CardInstanceId, CardView> ObservedCards(PlayerView view)
    {
        var references = view.Zones.SelectMany(zone => zone.Cards).ToLookup(card => card.Id);
        var cards = new Dictionary<CardInstanceId, CardView>();
        foreach (var group in view.AllKnownCards.GroupBy(card => card.Id))
        {
            if (group.Count() != 1) continue;
            var current = references[group.Key].Take(2).ToArray();
            if (current.Length != 1 || !current[0].Revealed) continue;
            cards.Add(group.Key, group.Single());
        }
        return cards;
    }

    private IReadOnlyDictionary<string, CardDefinition>? _observedPrintings;

    /// <summary>Printings of the whole public catalogue, each keyed by what a projection discloses.</summary>
    private IReadOnlyDictionary<string, CardDefinition> ObservedPrintings => _observedPrintings ??= BuildObservedPrintings();

    /// <remarks>
    /// A printing whose disclosed name/oracle/types/printed cost/set/collector does not identify
    /// exactly one registered definition is dropped, not guessed at: two candidates are two
    /// different cards as far as this policy is concerned.
    /// </remarks>
    private IReadOnlyDictionary<string, CardDefinition> BuildObservedPrintings()
    {
        var variants = new Dictionary<string, List<CardDefinition>>(StringComparer.Ordinal);
        foreach (var definition in _planningPool.Definitions)
        {
            var key = PrintingKey(definition.Name, definition.OracleText, definition.Types,
                CardManaCost.FromDefinition(definition), definition.SetCode, definition.CollectorNumber);
            if (!variants.TryGetValue(key, out var list)) variants[key] = list = [];
            list.Add(definition);
        }

        var unique = new Dictionary<string, CardDefinition>(StringComparer.Ordinal);
        foreach (var (key, list) in variants)
            if (list.Count == 1) unique[key] = list[0];
        return unique;
    }

    /// <summary>Resolves the disclosed descriptions to registered definitions, skipping the rest.</summary>
    private Dictionary<CardInstanceId, CardDefinition> ResolveObservedDefinitions(IReadOnlyDictionary<CardInstanceId, CardView> cards)
    {
        var printings = ObservedPrintings;
        var definitions = new Dictionary<CardInstanceId, CardDefinition>();
        foreach (var (id, card) in cards)
        {
            var key = PrintingKey(card.Name, card.OracleText, card.Types,
                card.PrintedManaCost, card.SetCode, card.CollectorNumber);
            if (printings.TryGetValue(key, out var definition)) definitions[id] = definition;
        }
        return definitions;
    }

    /// <summary>
    /// The disclosed printing fields, in a form two records can be compared by.
    /// </summary>
    /// <remarks>
    /// The mana cost travels as the view renders it (<see cref="CardManaCost"/>) so a definition
    /// that only carries a generic value and coloured symbols still matches its own projection.
    /// Null and the empty string stay distinct: "prints nothing" is not "cost unknown".
    /// </remarks>
    private static string PrintingKey(string name, string oracle, IReadOnlyList<string> types,
        string? manaCost, string setCode, string collectorNumber) =>
        string.Join("\u001f", name, oracle, string.Join("\u001e", types.Order(StringComparer.Ordinal)),
            manaCost ?? "\u0000", setCode, collectorNumber);

    /// <summary>
    /// A reduced copy of this authorized projection, never a theoretical one.
    /// </summary>
    /// <remarks>
    /// Every field is the caller's own reference; only the card details are narrowed to the current,
    /// unambiguous, disclosed set. The offers keep their identities, their ResourceGain and their
    /// mode grouping, so an action selected here is one of the offers the engine produced.
    /// </remarks>
    private static PlayerView ReducedView(PlayerView view, IReadOnlyDictionary<CardInstanceId, CardView> cards,
        IReadOnlyList<LegalAction> offers) => new()
    {
        Viewer = view.Viewer,
        TurnNumber = view.TurnNumber,
        Phase = view.Phase,
        PhaseStep = view.PhaseStep,
        ActivePlayer = view.ActivePlayer,
        PriorityPlayer = view.PriorityPlayer,
        Players = view.Players,
        Opponents = view.Opponents,
        Zones = view.Zones,
        Stack = view.Stack,
        AllKnownCards = cards.Values.ToArray(),
        PendingDecisions = view.PendingDecisions,
        LegalActions = offers,
        Outcome = view.Outcome,
    };
}
