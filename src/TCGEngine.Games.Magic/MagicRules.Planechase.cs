// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The Planechase casual variant (CR 901): planar decks, the starting plane, the planar controller, the planar
/// die, planeswalking, phenomena and the planar abilities' trigger queue.
/// </summary>
/// <remarks>
/// <para>
/// Everything a match needs to continue lives in <see cref="MatchState"/>: the planar decks are
/// <see cref="ZoneKind.PlanarDeck"/> zones, a face-up plane or phenomenon is a card in its owner's command zone,
/// the planar controller and the die count are public player resources, and a planar ability that has
/// triggered but is not on the stack yet waits in its controller's delayed list. The only private field is
/// whether the variant is on, which a snapshot carries as a module counter.
/// </para>
/// <para>
/// Moving a planar card between its planar deck and the command zone is not a zone change (CR 311.2, 312.2,
/// 901.4 keep it in the command zone throughout), so it bypasses the engine's zone-change pipeline and its
/// triggers. A card turned face down becomes a new object (CR 901.7a), and gets a new instance id.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    private const string PlanechaseCounter = "magic.planechase";
    private bool _planechase;

    // ------------------------------------------------------------------ setup (CR 901.3)

    private void SetupPlanarDecks(MatchState state, MatchConfig config, IEffectRuntime runtime)
    {
        _planechase = MagicPlanechase.IsEnabled(config.Options);
        if (!_planechase) return;
        // A match started without an admission (a direct engine) meets the refusal the lobby and the admission give.
        if (PlanechaseRefusal(config) is { } refusal)
            throw new NotSupportedException(refusal);

        var selection = MagicPlanechase.ParseSelection(config.Options.GetValueOrDefault(MagicPlanechase.PlanesOptionKey));
        // CR 901.12c: with shared team turns only the cards whose text applies to the whole team exactly are played.
        var teams = TeamTurns is not null;
        if (MagicPlanechase.ValidateSelection(selection, sharedTeamTurns: teams) is { } invalid)
            throw new InvalidOperationException(invalid);

        foreach (var player in state.Players)
        {
            var deck = ZoneId.Of(ZoneKind.PlanarDeck, player.Id);
            state.RegisterZone(deck);
            var names = selection.Count > 0 ? selection
                : AutomaticPlanarDeck(runtime.Rng, teams ? MagicPlanechase.ImplementedWithSharedTeamTurns : MagicPlanechase.Implemented);
            foreach (var name in names)
            {
                // CR 901.6: the owner is the player who started the game with the card in their planar deck.
                var card = new CardInstance(new CardInstanceId(state.NextCardInstanceId()), PlanechaseRules.DefinitionIdOf(name),
                    deck, player.Id, player.Id);
                state.Cards.Add(card);
                state.Zone(deck).InsertAtBottom(card.Id);
            }
            runtime.Shuffle(deck);
        }
    }

    /// <summary>
    /// <see cref="MagicPlanechase.AutomaticDeckSize"/> different cards of <paramref name="implemented"/>, at most
    /// <see cref="MagicPlanechase.MaximumPhenomena"/> of them phenomena (CR 901.3), drawn with the match's random source.
    /// </summary>
    private static IReadOnlyList<string> AutomaticPlanarDeck(IRandomSource random, IReadOnlyList<string> implemented)
    {
        var pool = implemented.ToArray();
        for (var i = pool.Length - 1; i > 0; i--)
        {
            var j = random.NextUnbiasedInt(i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }
        var deck = new List<string>(MagicPlanechase.AutomaticDeckSize);
        var phenomena = 0;
        foreach (var name in pool)
        {
            if (deck.Count == MagicPlanechase.AutomaticDeckSize) break;
            if (PlanechaseRules.IsPhenomenon(name))
            {
                if (phenomena == MagicPlanechase.MaximumPhenomena) continue;
                phenomena++;
            }
            deck.Add(name);
        }
        if (deck.Count < MagicPlanechase.AutomaticDeckSize)
            throw new InvalidOperationException("Too few implemented planes for an automatic planar deck.");
        return deck;
    }

    // ------------------------------------------------------------------ starting plane (CR 901.5)

    /// <summary>
    /// Once every opening hand is kept, the starting player turns up the top card of their planar deck; a
    /// phenomenon goes to the bottom and the process repeats. No ability triggers during this (CR 901.5).
    /// </summary>
    private void BeginPlanechaseWhenReady(MatchState state, IEffectRuntime runtime)
    {
        if (!_planechase || OpeningInProgress(state) || PlanechaseRules.HasStarted(state) || IsMatchConcluded(state)) return;
        var starter = state.TryGetPlayer(state.ActivePlayer, out var active) && !active.HasLost
            ? active.Id : NextLivingSeatAfter(state, state.ActivePlayer);
        if (!starter.IsValid) return;
        PlanechaseRules.SetPlanarController(state, starter, runtime);
        var deck = state.Zone(ZoneId.Of(ZoneKind.PlanarDeck, starter));
        var name = state.Player(starter).DisplayName;
        for (var turned = 0; turned < deck.Order.Count; turned++)
        {
            var card = TurnUpTopPlanarCard(state, starter)!;
            var cardName = PlanechaseRules.NameOf(card);
            if (!PlanechaseRules.IsPhenomenon(cardName))
            {
                runtime.Log($"{name} turns {cardName} face up as the starting plane.");
                return;
            }
            PutOnBottomOfPlanarDeck(state, card);
            runtime.Log($"{name} turns up the phenomenon {cardName} and puts it on the bottom of their planar deck.");
        }
    }

    // ------------------------------------------------------------------ planar controller (CR 311.5, 901.6)

    private void BeginPlanarTurn(MatchState state, IEffectRuntime runtime)
    {
        // "... until they leave the game or a different player becomes the active player".
        if (_planechase && PlanechaseRules.HasStarted(state) && state.TryGetPlayer(state.ActivePlayer, out var active) && !active.HasLost)
            PlanechaseRules.SetPlanarController(state, active.Id, runtime);
    }

    /// <summary>The next seat after <paramref name="player"/> in turn order that is still in the game.</summary>
    private static PlayerId NextLivingSeatAfter(MatchState state, PlayerId player)
    {
        var seats = state.Players;
        var start = seats.ToList().FindIndex(seat => seat.Id == player);
        for (var offset = 1; offset <= seats.Count; offset++)
        {
            var seat = seats[((start < 0 ? 0 : start) + offset) % seats.Count];
            if (!seat.HasLost && seat.Id != player) return seat.Id;
        }
        return PlayerId.None;
    }

    // ------------------------------------------------------------------ planar cards

    private static CardInstance? TurnUpTopPlanarCard(MatchState state, PlayerId player)
    {
        if (!state.TryGetZone(ZoneId.Of(ZoneKind.PlanarDeck, player), out var deck) || deck.Order.Count == 0) return null;
        var card = state.Cards.Get(deck.Order[0]);
        deck.Remove(card.Id);
        // A face-up plane or phenomenon sits in its owner's command zone (CR 901.4).
        card.Zone = ZoneId.Of(ZoneKind.CommandZone, card.Owner);
        state.Zone(card.Zone).InsertAtBottom(card.Id);
        return card;
    }

    /// <summary>
    /// Puts a planar card on the bottom of its owner's planar deck face down. A face-up card turned face down is
    /// a new object (CR 311.6, 312.6, 901.7a): it gets a new id, without counters, and nothing on the stack
    /// refers to it any more.
    /// </summary>
    private static CardInstance PutOnBottomOfPlanarDeck(MatchState state, CardInstance card)
    {
        RecordPlanarLastKnown(state, card);
        state.Zone(card.Zone).Remove(card.Id);
        state.Cards.Remove(card.Id);
        var deck = ZoneId.Of(ZoneKind.PlanarDeck, card.Owner);
        var fresh = new CardInstance(new CardInstanceId(state.NextCardInstanceId()), card.DefinitionId, deck, card.Owner, card.Owner);
        state.Cards.Add(fresh);
        state.Zone(deck).InsertAtBottom(fresh.Id);
        return fresh;
    }

    /// <summary>
    /// CR 113.7a: an ability on the stack whose source stops being that object uses its last known information.
    /// Naar Isle's upkeep ability is the only implemented one that reads its source's counters.
    /// </summary>
    private static void RecordPlanarLastKnown(MatchState state, CardInstance card)
    {
        var flames = card.Counters.Where(counter => counter.Type == PlanechaseRules.FlameCounter).Sum(counter => counter.Amount);
        RebuildStackEntries(state, entry => entry.SourceCard == card.Id && entry.Resolution.Ability is PlanarAbility { Effects: [PlanechaseRules.FlameCounterEffect] }
            && entry.Resolution.ChosenModes.Count == 0,
            entry => (entry.Controller, [PlanechaseRules.FlameCounterEffect.LastKnownPrefix + flames.ToString(CultureInfo.InvariantCulture)]));
    }

    /// <summary>Replaces matching stack entries in place with a new controller or chosen modes (same ids, same order).</summary>
    private static void RebuildStackEntries(MatchState state, Func<StackEntry, bool> matches,
        Func<StackEntry, (PlayerId Controller, IReadOnlyList<string> Modes)> change)
    {
        if (!state.Stack.Any(matches)) return;
        var entries = state.Stack.ToArray();
        while (state.Stack.Count > 0) state.PopStack();
        foreach (var entry in entries)
        {
            if (!matches(entry))
            {
                state.PushStack(entry);
                continue;
            }
            var (controller, modes) = change(entry);
            var old = entry.Resolution;
            var resolution = new AbilityResolution(old.Id, old.Ability, old.Source, controller, old.Targets, modes, old.StackTargets, old.PlayerTargets)
                { EventController = old.EventController };
            state.PushStack(new StackEntry(entry.Id, entry.SourceCard, entry.Ability, entry.Description, controller, resolution, entry.Kind)
                { Countered = entry.Countered });
        }
    }

    // ------------------------------------------------------------------ planeswalk (CR 701.31)

    /// <summary>
    /// CR 701.31b: every face-up plane and phenomenon goes to the bottom of its owner's planar deck face down,
    /// then <paramref name="walker"/> turns up the top card of their own planar deck. "Planeswalk to" and
    /// "encounter" abilities trigger (CR 901.11, 312.5).
    /// </summary>
    private static void Planeswalk(MatchState state, IEffectRuntime runtime, PlayerId walker)
    {
        var leaving = PlanechaseRules.FaceUp(state).ToArray();
        // CR 901.11b / 603.10a: "planeswalk away from" abilities look back at the cards turned face down.
        PlaneswalkAwayFrom(state, runtime, leaving);
        foreach (var card in leaving)
        {
            PutOnBottomOfPlanarDeck(state, card);
            runtime.Log($"{state.Player(card.Owner).DisplayName} puts {PlanechaseRules.NameOf(card)} on the bottom of their planar deck.");
        }
        TurnUpAfterPlaneswalk(state, runtime, walker);
    }

    private static void TurnUpAfterPlaneswalk(MatchState state, IEffectRuntime runtime, PlayerId walker)
    {
        if (TurnUpTopPlanarCard(state, walker) is not { } arrived) return;
        var name = PlanechaseRules.NameOf(arrived);
        var walkerName = state.Player(walker).DisplayName;
        if (PlanechaseRules.IsPhenomenon(name))
        {
            runtime.Log($"{walkerName} planeswalks and encounters {name}.");
            QueuePlanarTriggers(state, arrived, PlanarTrigger.Encounter);
        }
        else
        {
            runtime.Log($"{walkerName} planeswalks to {name}.");
            QueuePlanarTriggers(state, arrived, PlanarTrigger.PlaneswalkTo);
        }
    }

    /// <summary>Resolution of the planeswalking ability (CR 901.8); only the planar controller may planeswalk (701.31a).</summary>
    /// <remarks>
    /// With shared team turns the teammate of the planar controller may roll the planar die (CR 901.12d) and controls
    /// the planeswalking ability their Planeswalker symbol triggers; that ability has no source, so CR 901.12c does not
    /// reach it, and as it resolves its controller is not the planar controller and does not planeswalk (CR 701.31a).
    /// </remarks>
    internal static void ResolvePlaneswalking(EffectContext ctx)
    {
        if (PlanechaseRules.PlanarController(ctx.State) == ctx.Controller)
            Planeswalk(ctx.State, ctx.Runtime, ctx.Controller);
        else if (ctx.State.TryGetPlayer(ctx.Controller, out var roller) && !roller.HasLost)
            ctx.Runtime.Log($"{roller.DisplayName} is not the planar controller, so the planeswalking ability does nothing (CR 701.31a).");
    }

    // ------------------------------------------------------------------ the planar die (CR 116.2i, 901.9)

    private static int RollsThisTurn(MatchState state, PlayerId player)
    {
        var resources = state.Player(player).Resources;
        return resources[PlanechaseRules.RollTurnKey] == state.TurnNumber ? resources[PlanechaseRules.RollsKey] : 0;
    }

    /// <summary>Why <paramref name="player"/> cannot roll the planar die now, or null when they can (CR 901.9).</summary>
    /// <remarks>
    /// CR 901.12d: with shared team turns each member of the active team is an active player and may roll while their
    /// team holds priority (CR 805.5a), each paying for their own earlier rolls of the turn. Without shared team turns
    /// <see cref="MatchState.IsActivePlayer"/> and <see cref="HoldsPriority"/> name the active player alone.
    /// </remarks>
    private string? PlanarRollError(MatchState state, PlayerId player)
    {
        if (!_planechase || !PlanechaseRules.HasStarted(state))
            return "This match is not played with Planechase.";
        if (!state.IsActivePlayer(player))
            return "Only the active player may roll the planar die.";
        if (state.Phase is not (nameof(MagicPhase.PrecombatMain) or nameof(MagicPhase.PostcombatMain)) || state.PhaseContext is not null)
            return "The planar die can only be rolled during a main phase.";
        if (!HoldsPriority(state, player) || state.PendingDecisions.Count != 0)
            return "The planar die can only be rolled while you have priority.";
        if (state.Stack.Count != 0)
            return "The planar die can only be rolled while the stack is empty.";
        var cost = RollsThisTurn(state, player);
        if (cost > 0 && MagicMana.CanPay(state, player, new MagicMana.ManaCost(cost, [])) is not null)
            return $"Rolling the planar die again this turn costs {cost} mana, and your mana pool cannot pay it.";
        return null;
    }

    private ActionResult ValidatePlanarRoll(MatchState state, TakeSpecialAction action) =>
        PlanarRollError(state, action.Player) is { } error ? ActionResult.Rejected(error) : ActionResult.AcceptedResult;

    /// <summary>
    /// Admission and setup: why this match cannot add Planechase (<see cref="MagicPlanechase.Refusal"/> - shared team
    /// turns, CR 901.12c-d; a Limited event's match), or null when it can or plays without it.
    /// </summary>
    private string? PlanechaseRefusal(MatchConfig config) =>
        !MagicPlanechase.IsEnabled(config.Options) ? null
        : MagicPlanechase.Refusal(config.Options.GetValueOrDefault("format"), config.Players.Count,
            supervillainRumble: MagicArchenemy.TrySetupOf(config.Options) == ArchenemySetup.SupervillainRumble,
            sharedTeamTurns: TeamTurns is not null);

    /// <summary>The admission's form of <see cref="PlanechaseRefusal"/>, before a seed is drawn.</summary>
    private MatchAdmission? RefusePlanechase(MatchConfig config) =>
        PlanechaseRefusal(config) is { } refusal ? MatchAdmission.Refuse(refusal, MatchAdmissionDiagnostic.ForMatch(refusal)) : null;

    private void OfferPlanarRoll(MatchState state, PlayerId player, List<LegalAction> actions)
    {
        if (!_planechase || PlanarRollError(state, player) is not null) return;
        var cost = RollsThisTurn(state, player);
        var action = new TakeSpecialAction { Player = player, PermissionId = MagicPlanechase.RollPermission };
        // The client captions the free roll by this exact label (client workstream contract).
        if (cost == 0)
            actions.Add(new LegalAction(action, "Roll the planar die"));
        else
            actions.Add(new LegalAction(action, $"Roll the planar die for {cost} mana."));
    }

    private void TakePlanarRoll(MatchState state, PlayerId player, IEffectRuntime runtime)
    {
        var cost = RollsThisTurn(state, player);
        if (cost == 0)
        {
            RollPlanarDie(state, player, null, runtime);
            return;
        }
        var price = new MagicMana.ManaCost(cost, []);
        var payments = MagicMana.PaymentOptions(state, player, price);
        if (payments.Count == 1)
        {
            RollPlanarDie(state, player, payments[0], runtime);
            return;
        }
        // CR 202.3b: the generic cost may be paid with any mana in the pool; the player chooses which.
        runtime.CreateDecision(PlanarPaymentQuestion(state, player, runtime.NewDecisionId()));
    }

    private DecisionRequest PlanarPaymentQuestion(MatchState state, PlayerId player, DecisionId id)
    {
        var cost = RollsThisTurn(state, player);
        var options = MagicMana.PaymentOptions(state, player, new MagicMana.ManaCost(cost, []))
            .Select(payment => new DecisionOption(MagicPayment.PaymentId(payment),
                $"Pay {ManaSymbols(payment)} to roll the planar die."))
            .Append(new DecisionOption(MagicPayment.DeclineId, "Do not roll the planar die."))
            .ToArray();
        return new DecisionRequest(id, player, DecisionKind.PayMana, $"Pay {{{cost}}} to roll the planar die.", options,
            abilityId: PlanechaseRules.PaymentQuestion + state.TurnNumber.ToString(CultureInfo.InvariantCulture) + ":" + cost.ToString(CultureInfo.InvariantCulture));
    }

    private static string ManaSymbols(ManaPayment payment) =>
        string.Concat(payment.Mana.Where(part => part.Amount > 0)
            .SelectMany(part => Enumerable.Repeat("{" + part.Color.Letter() + "}", part.Amount)));

    private void RollPlanarDie(MatchState state, PlayerId player, ManaPayment? payment, IEffectRuntime runtime)
    {
        var cost = RollsThisTurn(state, player);
        if (payment is not null)
            MagicMana.Pay(state, player, new MagicMana.ManaCost(cost, []), payment, runtime);
        SetPlayerResource(state, player, PlanechaseRules.RollTurnKey, state.TurnNumber, runtime);
        SetPlayerResource(state, player, PlanechaseRules.RollsKey, cost + 1, runtime);

        // CR 901.3a: one Planeswalker face, one chaos face, four blank faces; the match's random source (seeded).
        var face = runtime.Rng.NextUnbiasedInt(6);
        // Every seat sees the roll the rule just made (1 = Planeswalker symbol, 2 = chaos, 3-6 = blank); this
        // writes the drawn face down and draws nothing.
        state.RandomOutcomes.Record(player, RandomOutcomeKind.Die, PlanechaseRolls.DieSides, [face + 1], PlanechaseRolls.DieWhy);
        var name = state.Player(player).DisplayName;
        switch (face)
        {
            case 0:
                runtime.Log($"{name} rolls the Planeswalker symbol on the planar die.");
                // CR 901.9c / 901.8: the source-less planeswalking ability triggers, controlled by the roller.
                QueuePlanarTrigger(state, player, PlanechaseRules.Planeswalking, CardInstanceId.None);
                break;
            case 1:
                runtime.Log($"{name} rolls the chaos symbol on the planar die.");
                ChaosEnsues(state);
                break;
            default:
                runtime.Log($"{name} rolls a blank face on the planar die.");
                // Chaotic Aether: "each blank roll of the planar die is a {CHAOS} roll until a player planeswalks away from a plane."
                if (PlanechaseRules.BlankRollsAreChaos(state))
                {
                    runtime.Log($"With Chaotic Aether, {name}'s blank roll is a chaos roll.");
                    ChaosEnsues(state);
                }
                break;
        }
        // "Whenever you roll the planar die": the abilities of the face-up cards whose controller rolled (CR 901.9d).
        QueueRollTriggers(state, player);
        // CR 901.9a-c: the active player gets priority (a special action does not use the stack, CR 116.3c).
        state.PriorityPassedTwice = false;
        state.PriorityChainStart = state.PriorityPlayer;
    }

    private static void SetPlayerResource(MatchState state, PlayerId player, string key, int value, IEffectRuntime runtime)
    {
        var resources = state.Player(player).Resources;
        var old = resources[key];
        if (old == value) return;
        resources.Set(key, value);
        runtime.Emit(new ResourceChangedEvent(player, key, old, value));
    }

    /// <summary>CR 311.7: every face-up plane's chaos ability triggers, controlled by the planar controller.</summary>
    private static void ChaosEnsues(MatchState state)
    {
        foreach (var plane in PlanechaseRules.FaceUp(state).ToArray())
            QueuePlanarTriggers(state, plane, PlanarTrigger.Chaos);
    }

    // ------------------------------------------------------------------ triggers

    private static bool IsWaitingPlanarTrigger(DelayedEffect effect) => effect.Step == PlanechaseRules.Waiting;

    private static void QueuePlanarTriggers(MatchState state, CardInstance source, PlanarTrigger trigger)
    {
        var controller = PlanechaseRules.PlanarController(state);
        if (!controller.IsValid) return;
        foreach (var ability in PlanechaseRules.AbilitiesOf(PlanechaseRules.NameOf(source), trigger))
        {
            // CR 603.4: an intervening "if" that is false when the event happens means the ability never triggered.
            if (ability.Condition is { } condition && !condition(state, controller)) continue;
            QueuePlanarTrigger(state, controller, ability, source.Id);
        }
    }

    internal static void QueuePlanarTrigger(MatchState state, PlayerId controller, PlanarAbility ability, CardInstanceId source) =>
        state.Player(controller).Delayed.Add(new DelayedEffect(PlanechaseRules.Waiting, null, ability.Id, checked((int)source.Value), string.Empty));

    /// <summary>
    /// "Whenever you roll the planar die" (Stairs to Infinity, Ten Wizards Mountain): the face-up cards' abilities trigger
    /// when their controller - the planar controller - rolls.
    /// </summary>
    private static void QueueRollTriggers(MatchState state, PlayerId roller)
    {
        if (PlanechaseRules.PlanarController(state) != roller) return;
        foreach (var card in PlanechaseRules.FaceUp(state).ToArray())
            QueuePlanarTriggers(state, card, PlanarTrigger.Roll);
    }

    /// <summary>"At the beginning of your upkeep / draw step / end step" of the face-up planes (CR 503.1, 504.2, 513.1).</summary>
    private void CollectPlanarStep(MatchState state, string phase)
    {
        if (!_planechase) return;
        var trigger = phase switch
        {
            nameof(MagicPhase.Upkeep) => PlanarTrigger.Upkeep,
            nameof(MagicPhase.Draw) => PlanarTrigger.DrawStep,
            nameof(MagicPhase.End) => PlanarTrigger.EndStep,
            _ => (PlanarTrigger?)null,
        };
        if (trigger is not { } step) return;
        // CR 103.8a: the starting player of a two-player game skips their first draw step, so nothing begins.
        if (step == PlanarTrigger.DrawStep && state.SkipFirstDraw && state.TurnNumber == 1) return;
        // "your" step: the planar controller's, who is an active player at the beginning of every step (CR 901.12b: the
        // primary player of the active team, whose team's step it is).
        if (!state.IsActivePlayer(PlanechaseRules.PlanarController(state))) return;
        foreach (var plane in PlanechaseRules.FaceUp(state).ToArray())
            QueuePlanarTriggers(state, plane, step);
    }

    /// <summary>
    /// Puts waiting planar triggers on the stack (CR 603.3), asking for each one's targets as it is put there
    /// (CR 603.3d). Runs before the module's other waiting triggers, so the active player's planar abilities go
    /// on the stack before other players' abilities (CR 603.3b).
    /// </summary>
    private bool PlacePlanarTriggers(MatchState state, IEffectRuntime runtime)
    {
        if (!_planechase || state.PendingDecisions.Count != 0 || state.Phase == nameof(MagicPhase.Untap)) return false;
        var placed = false;
        foreach (var player in PlayersFromActive(state))
        {
            foreach (var waiting in player.Delayed.Where(IsWaitingPlanarTrigger).ToArray())
            {
                if (player.HasLost || PlanechaseRules.Find(waiting.Kind) is not { } ability)
                {
                    player.Delayed.Remove(waiting);
                    placed = true;
                    continue;
                }
                var question = PlanarTargetQuestion(state, player.Id, ability, default);
                if (question is { Options: [{ Id: NoTargetOption }] })
                {
                    // "up to one target" with nothing to choose: the ability is put on the stack with no target.
                    player.Delayed.Remove(waiting);
                    placed = true;
                    PushPlanarAbility(state, runtime, player.Id, ability, new CardInstanceId(waiting.Amount), [], []);
                    continue;
                }
                if (question is { Options.Count: > 0 })
                {
                    runtime.CreateDecision(PlanarTargetQuestion(state, player.Id, ability, runtime.NewDecisionId())!);
                    return true;
                }
                player.Delayed.Remove(waiting);
                placed = true;
                // CR 603.3d: a triggered ability with no legal target is removed from the stack.
                if (question is not null)
                {
                    runtime.Log($"The ability of {ability.Name} has no legal target and is removed.");
                    continue;
                }
                PushPlanarAbility(state, runtime, player.Id, ability, new CardInstanceId(waiting.Amount), [], []);
            }
        }
        return placed;
    }

    private static IEnumerable<PlayerState> PlayersFromActive(MatchState state)
    {
        var seats = state.Players.ToList();
        var start = Math.Max(0, seats.FindIndex(seat => seat.Id == state.ActivePlayer));
        for (var offset = 0; offset < seats.Count; offset++)
            yield return seats[(start + offset) % seats.Count];
    }

    private DecisionRequest? PlanarTargetQuestion(MatchState state, PlayerId controller, PlanarAbility ability, DecisionId id)
    {
        if (ability.Targets.Count == 0) return null;
        var options = new List<DecisionOption>();
        var spec = ability.Targets[0];
        if (spec is PlayerTargetSpec or DamageTargetSpec)
        {
            var players = spec is PlayerTargetSpec playerSpec
                ? playerSpec.GetLegalPlayerTargets(state, controller, Teams)
                : ((DamageTargetSpec)spec).GetLegalPlayerTargets(state, controller);
            foreach (var target in players)
                options.Add(new DecisionOption(PlanarPlayerOption(target), state.Player(target).DisplayName, Amount: target.Value));
        }
        if (spec is not PlayerTargetSpec && PlanechaseRules.IsGraveyardTarget(spec))
        {
            // A card in a graveyard (a public zone), by its name.
            foreach (var card in state.Cards.All().Where(card => card.Zone.Kind == ZoneKind.Graveyard).OrderBy(card => card.Id.Value))
                if (ValidateTargets(state, ability.Targets, [card.Id], [], controller, []).Accepted)
                    options.Add(new DecisionOption(PlanarCardOption(card.Id), state.Cards.GetDefinition(card.Id).Name, card.Id));
        }
        else if (spec is not PlayerTargetSpec)
        {
            // CR 708.5: a face-down permanent is named only to the player who may look at it; the option label is
            // the module's face-down label for everyone, as every other card choice of this module words it.
            foreach (var permanent in state.Battlefields.OrderBy(card => card.Id.Value))
                if (ValidateTargets(state, ability.Targets, [permanent.Id], [], controller, []).Accepted)
                    options.Add(new DecisionOption(PlanarCardOption(permanent.Id),
                        IsFaceDownObject(permanent) ? "Face-down creature" : state.Cards.GetDefinition(permanent.Id).Name, permanent.Id));
        }
        // "up to one target": choosing none is legal (CR 601.2c).
        if (UpToOneTarget.AllowsNone(ability.Targets))
            options.Add(new DecisionOption(NoTargetOption, "Choose no target"));
        return new DecisionRequest(id, controller, DecisionKind.ChooseTarget, $"Choose a target for the ability of {ability.Name}.",
            options, abilityId: PlanechaseRules.TargetQuestion + ability.Id);
    }

    private static string PlanarPlayerOption(PlayerId player) => "player:" + player.Value.ToString(CultureInfo.InvariantCulture);
    private static string PlanarCardOption(CardInstanceId card) => "card:" + card.Value.ToString(CultureInfo.InvariantCulture);

    private void PushPlanarAbility(MatchState state, IEffectRuntime runtime, PlayerId controller, PlanarAbility ability, CardInstanceId source,
        IReadOnlyList<CardInstanceId> targets, IReadOnlyList<PlayerId> playerTargets)
    {
        var resolution = new AbilityResolution(new AbilityInstanceId(_nextAbilityId++), ability, source, controller, targets, [], [], playerTargets);
        var entry = new StackEntry(new StackItemId(_nextStackId++), source, resolution.Id, ability.Name, controller, resolution,
            StackItemKind.TriggeredAbility);
        state.PushStack(entry);
        RecordBattlefieldTargetLock(state, resolution, null);
        state.PriorityChainStart = state.PriorityPlayer;
        state.PriorityPassedTwice = false;
        runtime.Emit(new AbilityTriggeredEvent(controller, resolution.Id, source));
        runtime.Emit(new StackItemPushedEvent(entry.Id, entry.Description));
    }

    // ------------------------------------------------------------------ resolution

    /// <summary>A resolving planar ability waits on its "you may" question with its stack entry back on the stack.</summary>
    private static bool SuspendPlanarChoice(EffectContext ctx, StackEntry entry)
    {
        if (entry.Resolution.Ability is not PlanarAbility || entry.Resolution.SuspendedDecision is not { } id
            || ctx.State.FindPendingDecision(id) is not { } question || !PlanechaseRules.IsQuestion(question)) return false;
        ctx.State.PushStack(entry);
        return true;
    }

    // ------------------------------------------------------------------ questions

    private DecisionRequest? ExpectedPlanarQuestion(MatchState state, DecisionRequest request)
    {
        var key = request.AbilityId!;
        if (key.StartsWith(PlanechaseRules.TargetQuestion, StringComparison.Ordinal))
        {
            if (!state.TryGetPlayer(request.Player, out var player)
                || NextWaitingPlanarTrigger(player) is not { } waiting
                || PlanechaseRules.Find(waiting.Kind) is not { } ability) return null;
            return PlanarTargetQuestion(state, player.Id, ability, request.Id);
        }
        if (key.StartsWith(PlanechaseRules.ChoiceQuestion, StringComparison.Ordinal))
        {
            if (state.Stack.LastOrDefault() is not { Resolution.Ability: PlanarAbility ability } entry || entry.Resolution.SuspendedDecision != request.Id)
                return null;
            // CR 901.12c: a member of the planar controller's team answering for their own part of the ability.
            if (ability.Effects is [PlanechaseRules.ITeamChoice teamChoice] && IsTeamChoiceEntry(state, entry))
                return PlanechaseRules.TeamOf(state, entry.Controller).Contains(request.Player) && !ChosenForTeam(entry).ContainsKey(request.Player)
                    ? teamChoice.TeamQuestion(state, request.Id, request.Player, entry.Resolution) : null;
            return ability.Effects switch
            {
                [PlanechaseRules.MayAddFiveColorsEffect] => PlanechaseRules.MayAddFiveColorsEffect.Question(request.Id, entry.Controller, entry.Resolution),
                [PlanechaseRules.MayDestroyPowerlessEffect] => PlanechaseRules.MayDestroyPowerlessEffect.Question(request.Id, entry.Controller, entry.Resolution),
                [PlanechaseRules.SacrificeNonblackEffect] => PlanechaseRules.SacrificeNonblackEffect.Question(request.Id, entry.Controller, entry.Resolution, state),
                _ => null,
            };
        }
        if (key.StartsWith(PlanechaseRules.PaymentQuestion, StringComparison.Ordinal))
            return PlanarRollError(state, request.Player, ignoringQuestion: request) is null ? PlanarPaymentQuestion(state, request.Player, request.Id) : null;
        return null;
    }

    /// <summary>The roll's timing while its own payment question is the open decision.</summary>
    private string? PlanarRollError(MatchState state, PlayerId player, DecisionRequest ignoringQuestion)
    {
        if (state.PendingDecisions.Count != 1 || state.PendingDecisions[0].Id != ignoringQuestion.Id) return "The planar die payment is no longer open.";
        if (!_planechase || !state.IsActivePlayer(player) || !HoldsPriority(state, player) || state.Stack.Count != 0
            || state.Phase is not (nameof(MagicPhase.PrecombatMain) or nameof(MagicPhase.PostcombatMain)) || state.PhaseContext is not null)
            return "The planar die can no longer be rolled.";
        var cost = RollsThisTurn(state, player);
        return cost > 0 && MagicMana.CanPay(state, player, new MagicMana.ManaCost(cost, [])) is null ? null : "The planar die cost can no longer be paid.";
    }

    private DecisionValidation ValidatePlanarAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        if (IsPlanarOrderQuestion(request)) return ValidatePlanarOrder(state, request, answer);
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        if (!state.TryGetPlayer(request.Player, out var player) || player.HasLost) return DecisionValidation.Fail("The chooser has left the game.");
        var expected = ExpectedPlanarQuestion(state, request);
        return expected is not null && expected.AbilityId == request.AbilityId && expected.Prompt == request.Prompt
            && request.Kind == expected.Kind && request.MinSelections == 1 && request.MaxSelections == 1
            && !request.RequiresOrdering && request.MoveToZone is null && !request.TapOnArrival && expected.Options.SequenceEqual(request.Options)
            ? DecisionValidation.Ok : DecisionValidation.Fail("The Planechase choice is no longer available.");
    }

    private DecisionValidation ApplyPlanarAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        if (IsPlanarOrderQuestion(request)) return ApplyPlanarOrder(state, request, answer, runtime);
        var result = ValidatePlanarAnswer(state, request, answer);
        if (!result.Success) return result;
        var selected = request.Options.Single(option => option.Id == answer.SelectedOptionIds.Single());
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var key = request.AbilityId!;
        if (key.StartsWith(PlanechaseRules.TargetQuestion, StringComparison.Ordinal))
        {
            var player = state.Player(request.Player);
            var waiting = NextWaitingPlanarTrigger(player)!.Value;
            player.Delayed.Remove(waiting);
            var ability = PlanechaseRules.Find(waiting.Kind)!;
            var isPlayer = selected.Id.StartsWith("player:", StringComparison.Ordinal);
            var none = selected.Id == NoTargetOption;
            PushPlanarAbility(state, runtime, player.Id, ability, new CardInstanceId(waiting.Amount),
                isPlayer || none ? [] : [selected.Card!.Value], isPlayer ? [new PlayerId(selected.Amount)] : []);
        }
        else if (key.StartsWith(PlanechaseRules.ChoiceQuestion, StringComparison.Ordinal))
        {
            var entry = state.PopStack()!;
            if (entry.Resolution.Ability.Effects is [PlanechaseRules.ITeamChoice teamChoice] && IsTeamChoiceEntry(state, entry))
            {
                ContinueTeamChoice(state, entry, teamChoice, request.Player, selected.Id, runtime);
                return DecisionValidation.Ok;
            }
            var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
            var yes = selected.Id == "yes";
            switch (entry.Resolution.Ability.Effects)
            {
                case [PlanechaseRules.MayAddFiveColorsEffect]:
                    PlanechaseRules.MayAddFiveColorsEffect.Apply(context, yes);
                    break;
                case [PlanechaseRules.MayDestroyPowerlessEffect]:
                    PlanechaseRules.MayDestroyPowerlessEffect.Apply(context, yes);
                    break;
                case [PlanechaseRules.SacrificeNonblackEffect]:
                    PlanechaseRules.SacrificeNonblackEffect.Apply(context, selected.Card!.Value);
                    break;
            }
            CompleteResolution(state, entry, runtime);
        }
        else if (selected.Id != MagicPayment.DeclineId)
        {
            var cost = RollsThisTurn(state, request.Player);
            var payment = MagicMana.PaymentOptions(state, request.Player, new MagicMana.ManaCost(cost, []))
                .First(option => MagicPayment.PaymentId(option) == selected.Id);
            RollPlanarDie(state, request.Player, payment, runtime);
        }
        return DecisionValidation.Ok;
    }

    // ------------------------------------------------------------------ state-based action (CR 704.6f)

    private void ApplyPhenomenonStateBasedAction(MatchState state, IEffectRuntime runtime, List<string> applied)
    {
        if (!_planechase) return;
        var controller = PlanechaseRules.PlanarController(state);
        if (!controller.IsValid) return;
        foreach (var card in PlanechaseRules.FaceUp(state).ToArray())
        {
            var name = PlanechaseRules.NameOf(card);
            if (!PlanechaseRules.IsPhenomenon(name)) continue;
            // "... and it isn't the source of a triggered ability that has triggered but not yet left the stack".
            if (state.Stack.Any(entry => entry.SourceCard == card.Id)
                || state.Players.Any(player => player.Delayed.Any(effect => IsWaitingPlanarTrigger(effect) && effect.Amount == card.Id.Value)))
                continue;
            Planeswalk(state, runtime, controller);
            applied.Add($"The planar controller planeswalks away from {name}.");
            return;
        }
    }

    // ------------------------------------------------------------------ leaving the game (CR 800.4a, 901.10)

    private void DepartPlanechase(MatchState state, PlayerId departed, IEffectRuntime runtime)
    {
        if (!_planechase || !state.TryGetPlayer(departed, out var leaver)) return;
        // CR 311.5 / 901.6: the next player in turn order becomes the planar controller first.
        if (leaver.Resources[PlanechaseRules.ControllerKey] == 1)
            PlanechaseRules.SetPlanarController(state, NextLivingSeatAfter(state, departed), runtime);
        var controller = PlanechaseRules.PlanarController(state);

        // CR 901.10b: abilities from phenomena the leaver owned stay on the stack, controlled by the new planar controller.
        if (controller.IsValid)
            RebuildStackEntries(state, entry => entry.Controller == departed && entry.Resolution.Ability is PlanarAbility { Trigger: PlanarTrigger.Encounter }
                    && state.Cards.TryGet(entry.SourceCard) is { } source && source.Owner == departed,
                entry => (controller, entry.Resolution.ChosenModes));

        // CR 800.4a: the leaver's open Planechase questions end with them. A resolving planar ability that waits on
        // its controller's "you may" answer is a stack object they control, so it ceases to exist too.
        foreach (var question in state.PendingDecisions.Where(request => request.Player == departed && PlanechaseRules.IsQuestion(request)).ToArray())
        {
            state.RemovePendingDecision(question.Id);
            foreach (var entry in state.Stack.Where(entry => entry.Controller == departed && entry.Resolution.SuspendedDecision == question.Id).ToArray())
                state.RemoveFromStack(entry.Id);
            // CR 901.12c: a teammate's part of a team choice ends with them; the ability goes on with the others.
            if (state.Stack.LastOrDefault() is { Resolution.Ability: PlanarAbility { Effects: [PlanechaseRules.ITeamChoice choice] } } waiting
                && waiting.Resolution.SuspendedDecision == question.Id && waiting.Controller != departed)
                ContinueTeamChoiceWithout(state, state.PopStack()!, choice, runtime);
        }
        // CR 800.4a: an ability the leaver controls that waits on a teammate's choice ceases to exist, and so does the question.
        foreach (var entry in state.Stack.Where(entry => entry.Controller == departed && entry.Resolution.Ability is PlanarAbility
                     && entry.Resolution.SuspendedDecision is { } open && state.FindPendingDecision(open) is { } asked && PlanechaseRules.IsQuestion(asked)).ToArray())
        {
            state.RemovePendingDecision(entry.Resolution.SuspendedDecision!.Value);
            state.RemoveFromStack(entry.Id);
        }

        // Waiting abilities the leaver controlled cease to exist (CR 800.4a), except a phenomenon's (CR 901.10b).
        foreach (var waiting in leaver.Delayed.Where(IsWaitingPlanarTrigger).ToArray())
        {
            leaver.Delayed.Remove(waiting);
            if (controller.IsValid && PlanechaseRules.Find(waiting.Kind) is { Trigger: PlanarTrigger.Encounter }
                && state.Cards.TryGet(new CardInstanceId(waiting.Amount)) is { } source && source.Owner == departed)
                state.Player(controller).Delayed.Add(waiting);
        }

        // CR 800.4a / 901.10: every planar card the leaver owns leaves the game, face up or in the planar deck.
        var owned = state.Cards.All().Where(card => card.Owner == departed && PlanechaseRules.IsPlanar(card)
            && card.Zone.Kind is ZoneKind.PlanarDeck or ZoneKind.CommandZone).ToArray();
        var faceUpLeft = owned.Where(card => card.Zone.Kind == ZoneKind.CommandZone).ToArray();
        foreach (var card in faceUpLeft) RecordPlanarLastKnown(state, card);
        foreach (var card in owned)
        {
            state.Zone(card.Zone).Remove(card.Id);
            state.Cards.Remove(card.Id);
        }
        if (faceUpLeft.Length == 0) return;

        // CR 901.10a: if a plane leaves the game while a planeswalking ability is on the stack, that ability ceases to exist.
        if (faceUpLeft.Any(card => !PlanechaseRules.IsPhenomenon(PlanechaseRules.NameOf(card))))
            foreach (var entry in state.Stack.Where(entry => entry.Resolution.Ability == PlanechaseRules.Planeswalking).ToArray())
                state.RemoveFromStack(entry.Id);

        // CR 901.10: the planar controller turns the top card of their planar deck face up (planeswalks, 901.11a).
        if (controller.IsValid && state.Players.Count(player => !player.HasLost) >= 2)
        {
            runtime.Log($"{PlanechaseRules.NameOf(faceUpLeft[0])} leaves the game with its owner.");
            // CR 901.11b: the card that left the game is the one the planar controller planeswalks away from.
            PlaneswalkAwayFrom(state, runtime, faceUpLeft);
            TurnUpAfterPlaneswalk(state, runtime, controller);
        }
    }

    // ------------------------------------------------------------------ snapshots

    private void CapturePlanechaseCounters(IDictionary<string, long> counters)
    {
        if (_planechase) counters[PlanechaseCounter] = 1;
    }

    private void RestorePlanechaseCounters(IReadOnlyDictionary<string, long> counters) =>
        _planechase = counters.TryGetValue(PlanechaseCounter, out var on) && on == 1;

    /// <summary>Structural consistency of the planar state in a snapshot, before it replaces the live match.</summary>
    private bool TryValidatePlanechaseSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The snapshot contains inconsistent Planechase state.";
        var on = state.ModuleCounters.TryGetValue(PlanechaseCounter, out var flag) && flag == 1;
        if (state.ModuleCounters.ContainsKey(PlanechaseCounter) && !on) return false;
        var planar = state.Cards.Where(card => card.DefinitionId.StartsWith(PlanechaseRules.DefinitionPrefix, StringComparison.Ordinal)).ToArray();
        var waiting = state.Players.SelectMany(player => (player.Delayed ?? []).Where(IsWaitingPlanarTrigger).Select(effect => (player, effect))).ToArray();
        var holders = state.Players.Count(player => player.Resources.GetValueOrDefault(PlanechaseRules.ControllerKey) == 1);
        if (!on)
        {
            if (planar.Length != 0 || waiting.Length != 0 || holders != 0 || state.Zones.Any(zone => zone.Kind == ZoneKind.PlanarDeck)
                || !LastingPlanarEffectsAreValid(state, on)) return false;
            error = null;
            return true;
        }
        if (holders > 1 || state.Players.Any(player => player.Resources.GetValueOrDefault(PlanechaseRules.ControllerKey) is < 0 or > 1
                || player.Resources.GetValueOrDefault(PlanechaseRules.ControllerKey) == 1 && player.HasLost))
            return false;
        var faceUp = 0;
        foreach (var card in planar)
        {
            var name = card.DefinitionId[PlanechaseRules.DefinitionPrefix.Length..];
            if (!PlanechaseImplementation.Names.Contains(name, StringComparer.Ordinal)
                || card.Zone.Kind is not (ZoneKind.PlanarDeck or ZoneKind.CommandZone) || card.Zone.Owner is not { } zoneOwner || zoneOwner != card.Owner
                || card.Controller != card.Owner || !state.Players.Any(player => player.Id == card.Owner.Value && !player.HasLost))
                return false;
            if (card.Zone.Kind == ZoneKind.CommandZone) faceUp++;
            else if (card.Counters.Count != 0) return false;
        }
        if (faceUp > 1 || !LastingPlanarEffectsAreValid(state, on)) return false;
        foreach (var (player, effect) in waiting)
        {
            if (player.HasLost || PlanechaseRules.Find(effect.Kind) is not { } ability || effect.OnTurnNumber is not null
                || effect.Detail.Length != 0 && PlanarPlacement(effect) is null)
                return false;
            // The planeswalking ability and a planeswalk-away ability have no source object (MagicRules.PlaneswalkAwayFrom).
            if (ability == PlanechaseRules.Planeswalking || ability.Trigger == PlanarTrigger.PlaneswalkAway ? effect.Amount != 0
                : !planar.Any(card => card.Id == effect.Amount && card.DefinitionId == PlanechaseRules.DefinitionIdOf(ability.Card)))
                return false;
        }
        error = null;
        return true;
    }
}
