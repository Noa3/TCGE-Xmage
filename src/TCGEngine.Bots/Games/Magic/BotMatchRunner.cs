// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// Drives a match to completion by asking the engine for legal actions and having bots choose
/// among them.
///
/// This is the piece that makes the game actually playable rather than merely correct: the engine
/// decides what is legal, the bot decides what to do. The runner receives full engine state;
/// it is not a restricted player-view boundary.
/// </summary>
public sealed class BotMatchRunner
{
    private readonly MatchEngine _engine;
    private readonly Dictionary<PlayerId, IMagicBot> _bots;
    private readonly int _maxActions;
    private readonly ChoicePolicy _score;
    private readonly bool _useObservedDefaults;

    public BotMatchRunner(
        MatchEngine engine,
        Dictionary<PlayerId, IMagicBot> bots,
        int maxActions = 20_000,
        ChoicePolicy? choices = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(bots);

        _engine = engine;
        _bots = bots;
        _maxActions = maxActions;
        _score = choices ?? ChoicePolicy.Default;
        _useObservedDefaults = choices is null;

        // Every seat must be driven by somebody. A match with a human seat cannot be simulated.
        foreach (var id in engine.State.Players.Select(p => p.Id))
        {
            if (!bots.ContainsKey(id))
                throw new ArgumentException($"Seat {id} has no bot; a bot-vs-bot match needs one per player.", nameof(bots));
        }
    }

    /// <summary>
    /// Whether the match is over.
    ///
    /// A duel has an authoritative engine outcome. A multi-seat game does not: the two-player enum
    /// cannot say which of four seats won, so the game module is asked instead. Stopping on the
    /// duel outcome alone meant a Commander match kept running long after it was decided.
    /// </summary>
    private bool HasConcluded(bool multiSeat)
    {
        if (!multiSeat)
            return _engine.Outcome is not null;

        var state = _engine.State;

        if (state.Players.Count(p => !p.HasLost) <= 1)
            return true;

        // A team game also ends when a whole team has been eliminated (CR 800.4a). Only the rules
        // module knows the seating, so it is the only place that answer can come from.
        return _engine.Rules is TCGEngine.Games.Magic.MagicRules magic
            && magic.ResolveOutcome(state).Concluded;
    }

    /// <summary>
    /// The longest one lookahead may think, as in a server room; null, the default, lets it end by its step budget alone, so a
    /// run is the same on every machine.
    /// </summary>
    public TimeSpan? ForesightLimit { get; init; }

    /// <summary>
    /// When set, runs only while the engine itself works on a submitted action or answer (Submit, SubmitAnswer), so a
    /// measurement can tell the rules engine's time from the bots' thinking. Measuring only: nothing reads it back.
    /// </summary>
    public System.Diagnostics.Stopwatch? EngineClock { get; init; }

    /// <summary>
    /// Runs until the match ends. Returns the number of actions submitted.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Two callbacks, and the order between them is the point.</b> <paramref name="before"/>
    /// sees the position as it stands, with the offered actions and no move made yet;
    /// <paramref name="observer"/> sees what happened and whether the engine accepted it. A caller
    /// that only gets <paramref name="observer"/> is told about a position after it has already
    /// changed, which is fine for a log and wrong for anything that explains the position - a
    /// tutor, a hint, an undo entry, a replay annotation.
    /// </para>
    /// <para>
    /// <b>This was not hypothetical.</b> A guided lesson read its hint from <c>observer</c> and so
    /// described the position after the player's move, and a step whose situation lasts one moment
    /// - "put a creature down" - was over before it could be explained. The lesson finished having
    /// explained three of five steps and had no way to say so. Reading from <paramref name="before"/>
    /// is the same information one moment earlier, and every step is on the table when its own
    /// action is being considered.
    /// </para>
    /// </remarks>
    /// <param name="observer">Called after each submitted action, with the result.</param>
    /// <param name="before">
    /// Called before each bot decides, with the state, the seat that is about to act and the legal
    /// actions it is choosing between. Must not submit anything; it observes.
    /// </param>
    public BotMatchResult Run(
        Action<BotMatchEvent>? observer = null,
        Action<BotMatchTurn>? before = null)
    {
        var submitted = 0;

        // Each bot seat is told its own dealt deck list, once, before the first decision: a player
        // knows the list they brought (IOwnDeckAwareBot). Nobody is told another seat's list.
        TellOwnDecks(_engine, _bots);

        // The engine's Outcome is the two-player contract, so it is null for a free-for-all or a
        // team game by design. Stopping on it alone meant a four-player match kept running long
        // after it was decided. The seat count decides which question is the right one to ask.
        var multiSeat = _engine.State.Players.Count > 2;
        while (!HasConcluded(multiSeat) && submitted < _maxActions)
        {
            var state = _engine.State;

            if (state.PendingDecisions.Count > 0)
            {
                var request = state.PendingDecisions[0];
                var openingAnswer = _useObservedDefaults && request.AbilityId?.StartsWith("magic.opening:", StringComparison.Ordinal) == true
                    ? MagicOpeningHandPolicy.Choose(_engine.ViewFor(request.Player), request.Id) : null;
                var answer = openingAnswer;
                if (answer is null)
                {
                    // Honor the decision owner's observation-only policy without overriding a refusal.
                    if (!_useObservedDefaults) answer = _score.ChooseAnswer(request, state);
                    else
                    {
                        var view = _engine.ViewFor(request.Player);
                        if (_bots[request.Player] is IPlayerViewDecisionBot observedBot)
                        {
                            try { answer = observedBot.DecideDecision(view, request.Id); }
                            catch (Exception error) when (error is not OutOfMemoryException)
                            {
                                // Only the observation-only callback is contained; never expose its payload.
                                return new BotMatchResult(_engine.Outcome, submitted, false,
                                    $"Seat {request.Player} decision policy failed ({request.Kind}).");
                            }
                        }
                        else answer = ChoicePolicy.ChooseObservedAnswer(view, request.Id);
                    }
                }
                if (answer is null)
                {
                    return new BotMatchResult(
                        Outcome: _engine.Outcome,
                        ActionsSubmitted: submitted,
                        Converged: false,
                        Failure: $"Seat {request.Player} has no selectable answer to decision {request.Id} ({request.Kind}).");
                }
                if (answer.Id != request.Id)
                {
                    return new BotMatchResult(_engine.Outcome, submitted, false,
                        $"Seat {request.Player} returned an answer for a different decision ({request.Kind}).");
                }
                EngineClock?.Start();
                var decisionResult = ResolveDecision(answer);
                EngineClock?.Stop();
                submitted++;
                if (!decisionResult.Accepted)
                {
                    // Validation errors may contain private option IDs; report only decision metadata.
                    return new BotMatchResult(
                        Outcome: _engine.Outcome,
                        ActionsSubmitted: submitted,
                        Converged: false,
                        Failure: $"Seat {request.Player} could not answer decision {request.Id} ({request.Kind}, {request.Options.Count} options): the engine rejected the answer.");
                }
                continue;
            }

            var who = MagicRules.StepOwner(state);

            if (!_bots.TryGetValue(who, out var bot))
                break;

            var legal = _engine.Rules.GetLegalActions(state, who).ToList();

            // VOR der Entscheidung, und das ist der ganze Unterschied: zu diesem Zeitpunkt steht
            // die Lage noch so, wie sie ist, und der Schritt ist noch auf dem Tisch. Nach der
            // Aktion ist er es nicht mehr.
            PlayerView? blockingView = null;
            PlayerView? attackingView = null;
            PlayerView? damageView = null;
            PlayerView? actionView = null;
            if (bot is IPlayerViewBlockingBot && legal.Any(offer => offer.Action is DeclareBlockersAction))
            {
                blockingView = _engine.ViewFor(who); legal = blockingView.LegalActions.ToList();
            }
            else if (bot is IPlayerViewAttackingBot && legal.Any(offer => offer.Action is DeclareAttackersAction))
            {
                attackingView = _engine.ViewFor(who); legal = attackingView.LegalActions.ToList();
            }
            else if (bot is IPlayerViewCombatDamageBot && legal.Any(offer => offer.Action is AssignCombatDamageAction))
            {
                damageView = _engine.ViewFor(who); legal = damageView.LegalActions.ToList();
            }
            else if (bot is IPlayerViewActionBot)
            {
                actionView = _engine.ViewFor(who); legal = actionView.LegalActions.ToList();
            }
            before?.Invoke(new BotMatchTurn(submitted, who, state, legal));

            // A bot that declares it is handed the match to think ahead with, server-side, right before it decides
            // this position (IForesightBot). Every other bot, and every other reader, gets nothing of it.
            if (bot is IForesightBot { WantsForesight: true } foreseer
                && (blockingView ?? attackingView ?? actionView) is { } foreseen && foreseer.WouldForesee(foreseen))
            {
                using var limit = ForesightLimit is { } longest ? new CancellationTokenSource(longest) : null;
                try
                {
                    if (MatchForesight.TryCapture(_engine, who, limit?.Token ?? default, out var foresight)) foreseer.Foresee(foresight!);
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    return new BotMatchResult(_engine.Outcome, submitted, false, $"Seat {who} lookahead failed.");
                }
            }

            GameAction? chosen;
            if (blockingView is not null || attackingView is not null || damageView is not null || actionView is not null)
            {
                var policy = blockingView is not null ? "block" : attackingView is not null ? "attack"
                    : damageView is not null ? "damage" : "action";
                try
                {
                    chosen = blockingView is not null ? ((IPlayerViewBlockingBot)bot).DecideBlocks(blockingView)
                        : attackingView is not null ? ((IPlayerViewAttackingBot)bot).DecideAttacks(attackingView)
                        : damageView is not null ? ((IPlayerViewCombatDamageBot)bot).DecideCombatDamage(damageView)
                        : ((IPlayerViewActionBot)bot).DecideAction(actionView!);
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    return new BotMatchResult(_engine.Outcome, submitted, false,
                        $"Seat {who} {policy} policy failed.");
                }
            }
            else chosen = bot.Decide(state, who, legal);

            if (chosen is not null && (chosen.Player != who
                || (actionView is not null && !legal.Any(offer => ReferenceEquals(offer.Action, chosen)))
                || (blockingView is not null && (chosen is not DeclareBlockersAction
                    || !legal.Any(offer => ReferenceEquals(offer.Action, chosen))))
                || (attackingView is not null && (chosen is not DeclareAttackersAction
                    || !legal.Any(offer => ReferenceEquals(offer.Action, chosen))))
                || (damageView is not null && (chosen is not AssignCombatDamageAction
                    || !legal.Any(offer => ReferenceEquals(offer.Action, chosen))))))
            {
                return new BotMatchResult(
                    Outcome: _engine.Outcome,
                    ActionsSubmitted: submitted,
                    Converged: false,
                    Failure: $"Seat {who} produced an action outside its authorized offer.");
            }

            // The runner must not invent a pass. Some steps - the declare-blockers step above all -
            // are not priority steps, so "the bot had nothing better" does not imply "passing is
            // legal". A bot that returns null there is a bot bug, and saying so is more useful than
            // submitting a move the engine will reject.
            if (chosen is null && !legal.Any(a => a.Action is PassPriorityAction))
            {
                var step = _engine.State.PhaseContext is MagicCombatContext combat
                    ? combat.Current.ToString()
                    : _engine.State.Phase;

                return new BotMatchResult(
                    Outcome: _engine.Outcome,
                    ActionsSubmitted: submitted,
                    Converged: false,
                    Failure: $"Bot at seat {who.Value} produced no action in {step}, where passing is not a legal move.");
            }

            // A bot that prefers to pass still has to say so in the only way the engine accepts.
            var action = chosen ?? (actionView is not null
                ? legal.First(offer => offer.Action is PassPriorityAction).Action
                : new PassPriorityAction { Player = who });
            EngineClock?.Start();
            var result = _engine.Submit(action);
            EngineClock?.Stop();

            observer?.Invoke(new BotMatchEvent(submitted, who, bot.Name, action, result.Accepted, result.Error));
            submitted++;

            if (!result.Accepted)
            {
                // A bot proposing an illegal action is a bot bug, not a rules outcome. Stopping is
                // the honest response: continuing would hide a real defect behind a plausible game.
                return new BotMatchResult(
                    Outcome: _engine.Outcome,
                    ActionsSubmitted: submitted,
                    Converged: false,
                    Failure: $"Seat {who} ({bot.Name}) submitted an illegal action: {result.Error}");
            }
        }

        // The result reports the same question the loop asked, not the duel-only outcome. Reporting
        // _engine.Outcome here labelled a decided Commander match as unfinished, because the
        // two-player enum has no winner to hold.
        var concluded = HasConcluded(multiSeat);

        return new BotMatchResult(
            Outcome: _engine.Outcome,
            ActionsSubmitted: submitted,
            Converged: concluded,
            Failure: concluded
                ? null
                : $"The match did not finish within {_maxActions} actions.");
    }

    /// <summary>Submits a selected answer through the engine's decision-completion entry point.</summary>
    /// <remarks>
    /// <para>
    /// <c>SubmitAnswer</c> and not <c>Submit</c>, and the difference is a rule rather than a
    /// preference: a pending decision blocks every other action, and <c>SubmitAnswer</c> is the one
    /// door that goes through. <c>Submit</c> executes the answer inside the rules module and then
    /// stops — the question is never taken off the pending list, so the next iteration asks the same
    /// question again and the match spends its whole action budget re-asking it.
    /// </para>
    /// <para>
    /// <b>That is not a theoretical difference.</b> With <c>Submit</c>, a six-seat Commander match
    /// against the real xmage 100-card decks asked <c>ChooseCard</c> 299,989 times in 300,000
    /// actions and never played a card: the first tutor's question was answered, accepted, and never
    /// cleared. The same code had no test, because every test in the suite answers through
    /// <c>MatchFixture.AnswerDecision</c> — which uses the right door and carries a comment saying
    /// why. A single place doing it correctly does not help the second place.
    /// </para>
    /// </remarks>
    private ActionResult ResolveDecision(DecisionAnswer answer) => _engine.SubmitAnswer(answer);

    /// <summary>
    /// Hands every deck-aware bot the card ids its own seat was dealt from (the engine's replay deck
    /// record for that seat), and nothing else.
    /// </summary>
    /// <remarks>
    /// The replay record is the list the match was actually dealt from (MatchEngine registers exactly
    /// that list with the rules module), so the bot is told what it brought, not what a caller meant.
    /// A seat without a recorded list is told nothing and plays as before.
    /// </remarks>
    public static void TellOwnDecks<TBot>(MatchEngine engine, IReadOnlyDictionary<PlayerId, TBot> bots)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(bots);
        var decks = engine.ExportReplay().Decks;
        foreach (var (seat, bot) in bots)
        {
            if (bot is not IOwnDeckAwareBot aware) continue;
            var entries = decks.Where(entry => entry.Player == seat).Take(2).ToArray();
            if (entries.Length == 1 && entries[0].CardIds is { Count: > 0 } ids) aware.UseOwnDeck(ids.ToArray());
        }
    }
}

/// <summary>One action a bot took, for logging or a replay viewer.</summary>
public sealed record BotMatchEvent(
    int Index,
    PlayerId Seat,
    string BotName,
    GameAction Action,
    bool Accepted,
    string? Error);

/// <summary>
/// The position a seat is about to choose in, before anything has moved.
/// </summary>
/// <remarks>
/// <para>
/// <b>Carries the state by reference on purpose.</b> It is the live state, not a copy: a caller
/// that wanted a snapshot of "the position as it was before this move" would have to copy it
/// itself, because a copy taken per action for a nine-hundred-action match is nine hundred
/// match states in memory. Sharing it is safe because <see cref="MatchEngine"/> is only ever
/// advanced from the runner's own thread, one action at a time.
/// </para>
/// <para>
/// <b>The legal actions come along because they are the question.</b> Anything that explains the
/// position - a tutor naming the move it wants, a difficulty setting suggesting a card, an undo
/// entry recording what was on offer - needs the same list the bot is choosing from, and
/// recomputing it would be a second call into the rules that could disagree with the first.
/// </para>
/// </remarks>
/// <param name="Index">How many actions have been submitted so far.</param>
/// <param name="Seat">The seat whose bot is about to choose.</param>
/// <param name="State">The live state, before the move.</param>
/// <param name="LegalActions">What that seat may do, as the rules offer it.</param>
public sealed record BotMatchTurn(
    int Index,
    PlayerId Seat,
    MatchState State,
    IReadOnlyList<LegalAction> LegalActions);

/// <summary>The outcome of a simulated match.</summary>
public sealed record BotMatchResult(
    MatchOutcome? Outcome,
    int ActionsSubmitted,
    bool Converged,
    string? Failure);
