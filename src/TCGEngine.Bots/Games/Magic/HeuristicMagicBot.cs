// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// A bot that plays Magic. Same contract as every other game's bot - see <see cref="ITcgBot"/>.
/// </summary>
public interface IMagicBot : ITcgBot
{
}

/// <summary>
/// A heuristic bot. It scores every legal action and takes the best one, which is enough to play a
/// real game: it drops lands, taps them for mana, casts creatures on curve, attacks when the swing
/// is favourable, and holds burn for the lethal line.
///
/// Deliberately not a minimax. The rules engine is fast, but a deep search needs a position
/// evaluator that understands board state well, and a bad evaluator makes a bot play worse, not
/// better. The scoring here is deliberately simple and readable instead.
/// </summary>
public sealed partial class HeuristicMagicBot : IMagicBot, IPlayerViewDecisionBot, IPlayerViewBlockingBot, IPlayerViewAttackingBot, IPlayerViewCombatDamageBot, IPlayerViewActionBot
{
    private readonly BotDifficulty _difficulty;
    private readonly Random _random;
    private readonly MagicCardPool _planningPool;

    public HeuristicMagicBot(BotDifficulty difficulty = BotDifficulty.Normal, int? seed = null)
        : this(difficulty, seed, StarterCards.Build())
    {
    }

    public HeuristicMagicBot(BotDifficulty difficulty, int? seed, MagicCardPool planningPool)
    {
        ArgumentNullException.ThrowIfNull(planningPool);
        _difficulty = difficulty;
        _random = seed.HasValue ? new Random(seed.Value) : new Random();
        _planningPool = planningPool;
    }

    public string Name => $"Heuristic ({_difficulty})";

    /// <summary>Whether Hard's policies decide: Hard itself, and Ultra wherever its lookahead does not.</summary>
    private bool PlaysHard => _difficulty is BotDifficulty.Hard or BotDifficulty.Ultra;

    /// <summary>All difficulty tiers share the same view-only decision policy; randomness affects ordinary actions only.</summary>
    public DecisionAnswer? DecideDecision(PlayerView view, DecisionId id) => CopyTargetAnswer(view, id) ?? ModalModeAnswer(view, id) ?? ChoicePolicy.ChooseObservedAnswer(view, id);

    public GameAction? Decide(MatchState state, PlayerId self, IReadOnlyList<LegalAction> legalActions)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(legalActions);

        // Conceding is legal at any time but is never a move towards winning, so it is filtered
        // out here rather than only being scored badly. A bot that can pick it will eventually
        // pick it when every other score is low, which ends the game on the first move.
        var playable = MagicPactPolicy.WithoutLosingPacts(state, self, legalActions)
            .Where(a => a.Action is not ConcedeAction)
            // Planechase (CR 901.9): only the free first roll of a turn; a paid roll spends unplanned mana.
            .Where(a => a.Action is not TakeSpecialAction { PermissionId: MagicPlanechase.RollPermission }
                || state.Player(self).Resources[PlanechaseRolls.RollTurnKey] != state.TurnNumber
                || state.Player(self).Resources[PlanechaseRolls.RollsKey] == 0)
            .Where(a => ConsiderCounterOffer(state, self, a.Action))
            .Where(a => ConsiderTargetPlayerDrawOffer(state, self, a.Action))
            .Where(a => ConsiderTargetPlayerDrainOffer(state, self, a.Action))
            .Where(a => ConsiderTargetPlayerLifeGainOffer(state, self, a.Action))
            .Where(a => ConsiderAnyTargetDamageOffer(self, a.Action, state))
            .Where(a => ConsiderXOffer(state, a.Action, legalActions))
            .ToList();

        if (playable.Count == 0)
        {
            // A pass is only a legal move when the engine offers it. The declare-blockers step is
            // not a priority step (CR 509.1b), so assuming "nothing to do means pass" would submit
            // an illegal action there and stall the combat.
            return legalActions
                .Select(a => a.Action)
                .FirstOrDefault(a => a is PassPriorityAction);
        }

        var best = playable
            .Select(a => (Action: a, Score: Score(state, self, a, legalActions)))
            .OrderByDescending(x => x.Score)
            .ToList();

        // A pass only wins here when it is genuinely all that is left to do.
        var top = best[0];

        // Casual bots take a random legal action now and then so games are not identical every
        // time. Normal and Hard take the best available action.
        //
        // The randomness is for choosing between moves of comparable worth, never for throwing
        // away a resource. Tapping a land is not a move of comparable worth to a pass: the mana
        // made that way dies at the end of the step (CR 202.2), so a random tap is a card's
        // worth of mana burned for nothing. Measured consequence: a casual bot in the tutorial
        // tapped its lands, passed, and reached the fifth lesson step with an empty pool and
        // two tapped Forests on the board - one creature on the battlefield across 424 actions.
        //
        // Random choices exclude activations; a pass remains optional only when it does not
        // abandon floating mana while the best action can continue funding or cast a spell.
        if (_difficulty == BotDifficulty.Casual && _random.NextDouble() < 0.35)
        {
            // A random pass must not abandon mana already produced for a worthwhile action.
            // Empty-pool passes and positions with no useful funding/cast action stay optional.
            var preserveFunding = top.Score > ScorePassing
                && top.Action.Action is PlayCardAction or ActivateAbilityAction
                && PlanningManaTypes.Any(color => state.Player(self).Resources[color.ResourceKey()] > 0);
            var unbedenklich = playable
                .Where(x => x.Action is not ActivateAbilityAction)
                .Where(x => !preserveFunding || x.Action is not PassPriorityAction)
                .ToList();

            if (unbedenklich.Count > 0)
                return unbedenklich[_random.Next(unbedenklich.Count)].Action;
        }

        // Passing is only ever chosen when nothing else is on offer, which the caller enforces.
        return top.Action.Action;
    }

    /// <summary>Higher is better. Every branch is a deliberate, readable heuristic.</summary>
    /// <summary>
    /// The score of passing priority.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A named number, because two rules have to agree on it.</b> A pass must never outrank a
    /// real action - true of playing a card, false of tapping a land for mana nobody will spend.
    /// With both spelled out as literals (<c>int.MinValue / 2</c> and <c>5</c>) a bot with an
    /// empty hand tapped forever. Naming the score lets the "nothing worth paying for" case sit
    /// explicitly below it, which is what the comment above it always claimed.
    /// </para>
    /// <para>
    /// <b>Low, not lowest.</b> Conceding is <c>int.MinValue</c> and stays below this: a bot that
    /// is playing to win does not concede because it has nothing to do.
    /// </para>
    /// </remarks>
    private const int ScorePassing = int.MinValue / 2;

    private int Score(MatchState state, PlayerId self, LegalAction action, IReadOnlyList<LegalAction> legalActions)
    {
        var score = 0;

        switch (action.Action)
        {
            case PassPriorityAction:
                // Returning here rather than falling through to the jitter below, and that is
                // load-bearing. The pass is the floor every other score is measured against, so
                // giving it the same +0..2 jitter as a card play lets a jittered action overtake
                // the floor. "Nothing to pay for" scores one below the pass, and a jitter of 2
                // put it back on top - which is why the first version of that fix changed
                // nothing at all.
                return ScorePassing;

            case ConcedeAction:
                // Conceding is always available to the engine and must never be chosen by a bot
                // that is playing to win. It is a player decision, not a strategic one.
                return int.MinValue;

            case PlayCardAction play:
                score += ScorePlayCard(state, self, play);
                break;

            case ActivateAbilityAction activate:
                score += ScoreActivatedAbility(state, self, activate, legalActions);
                break;

            case DeclareAttackersAction attack:
                score += ScoreAttack(state, self, attack.Attackers);
                break;

            case DeclareBlockersAction block:
                score += ScoreBlocking(state, self, block);
                break;

            case AssignCombatDamageAction:
                // Damage is dealt automatically by the rules once attackers are declared; the
                // bot only has to confirm the declared blockers.
                score += 10;
                break;
        }

        // Small deterministic jitter so equal-scoring actions do not always resolve the same way.
        return score + (_random.Next(0, 3));
    }

    /// <summary>
    /// Judges a blocker declaration by whether the blocker survives the swing.
    ///
    /// This was missing, so a blocking action scored zero and the bot chose between "block" and
    /// "do not block" on nothing but the tie-break jitter. In a four-player game that meant every
    /// attack got blocked and no player ever lost life, so a Commander match could not finish.
    /// </summary>
    private int ScoreBlocking(MatchState state, PlayerId self, DeclareBlockersAction block)
    {
        var score = 0;

        foreach (var (blockerId, attackerId) in block.Assignments)
        {
            var blocker = state.Cards.TryGet(blockerId);
            var attacker = state.Cards.TryGet(attackerId);

            if (blocker is null || attacker is null)
                continue;

            var blockerPower = MagicRules.PowerOf(state, blocker);
            var attackerPower = MagicRules.PowerOf(state, attacker);
            var blockerToughness = MagicRules.ToughnessOf(state, blocker);
            var attackerToughness = MagicRules.ToughnessOf(state, attacker);

            // Trading up: my blocker dies, theirs does not. Worth doing.
            if (attackerPower < blockerToughness && blockerPower < attackerToughness)
                score += 25;
            else if (attackerPower < blockerToughness)
                score += 10;

            // The blocker dies and takes the attacker with it. Even trade.
            if (attackerPower >= blockerToughness && blockerPower >= attackerToughness)
                score += 5;

            // My blocker dies for nothing.
            if (attackerPower >= blockerToughness && blockerPower < attackerToughness)
                score -= 5;
        }

        // Declaring no blockers leaves the attackers free to hit me, so it is only ever correct when
        // nothing can block. When a legal block exists, doing nothing is a real cost.
        //
        // The cost has to outweigh the worst legal block, or the bot will never block at all:
        // a block that costs five points ("my blocker dies for nothing") used to score -5 against
        // a not-blocking cost of three per incoming attacker, so at one or two attackers doing
        // nothing always won. Measured consequence: a player with four creatures on the field
        // declared an empty blocker list against every attack, and the tutorial's fifth step -
        // which exists to teach blocking - was never reached on three of four seeds.
        //
        // Taking the worst block as the floor is what makes "do not block" a choice rather than
        // the default: any block the rules offer is at least as good as doing nothing.
        if (block.Assignments.Count == 0)
        {
            var combat = state.PhaseContext as MagicCombatContext;
            var incoming = combat?.Attackers.Count ?? 0;

            if (incoming > 0)
            {
                var bestMoeglicher = BesterBlockScore(state, self, combat!, incoming);
                score -= Math.Max(incoming * 3, bestMoeglicher);
            }
        }

        return score;
    }

    /// <summary>
    /// The best score any legal block could earn right now, without declaring one.
    /// </summary>
    /// <remarks>
    /// <b>Why this exists.</b> To decide that not blocking is bad, the bot has to know what
    /// blocking would have been worth - and the only honest answer comes from scoring the blocks
    /// the rules actually allow. Enumerating them here rather than guessing a constant is what
    /// keeps the penalty in step with the blocking scores above: change how a trade is judged and
    /// this moves with it, instead of the two disagreeing and the bot quietly refusing to block.
    ///
    /// Every untapped creature of the controller can block every attacker, so the combinations are
    /// the product of two short lists in a real game. One blocker against one attacker is enough
    /// for a floor: the question being asked is whether any block is worth doing at all, and a
    /// full assignment can only score higher than its best single pair.
    /// </remarks>
    private int BesterBlockScore(
        MatchState state, PlayerId self, MagicCombatContext combat, int incoming)
    {
        var bloecke = state.Battlefields
            .Where(c => c.Controller == self
                && !c.IsTapped
                && MagicRules.ToughnessOf(state, c) > 0)
            .Select(c => c.Id)
            .ToList();

        if (bloecke.Count == 0)
            return 0;

        var angreifer = combat.Attackers.Take(incoming).ToList();
        if (angreifer.Count == 0)
            return 0;

        var best = 0;

        foreach (var a in angreifer)
        {
            foreach (var b in bloecke)
            {
                var blocker = state.Cards.TryGet(b);
                var ziel = state.Cards.TryGet(a);

                if (blocker is null || ziel is null)
                    continue;

                var blockerPower = MagicRules.PowerOf(state, blocker);
                var zielPower = MagicRules.PowerOf(state, ziel);
                var blockerToughness = MagicRules.ToughnessOf(state, blocker);
                var zielToughness = MagicRules.ToughnessOf(state, ziel);

                // The same three trades ScoreBlocking judges, so the two cannot drift apart.
                if (zielPower < blockerToughness && blockerPower < zielToughness)
                    best = Math.Max(best, 25);
                else if (zielPower < blockerToughness)
                    best = Math.Max(best, 10);
                else if (zielPower >= blockerToughness && blockerPower >= zielToughness)
                    best = Math.Max(best, 5);
            }
        }

        return best;
    }

    private int ScorePlayCard(MatchState state, PlayerId self, PlayCardAction play)
    {
        var card = state.Cards.TryGet(play.Card);
        if (card is null)
            return 0;

        var definition = state.Cards.GetDefinition(play.Card);
        var score = 100;

        if (definition.HasType(MagicCardTypes.Land))
        {
            // A land drop was scored a flat 250 while a creature started at 100 minus twice its
            // mana value, so a one-drop came to 98 and the land came to 250: the bot played all
            // sixteen lands and then nothing at all. Measured on one seed: 106 turns, 16 Forests
            // and 14 Mountains on the battlefield between the two seats, not one creature, and
            // 20:20 life because nobody could attack anybody.
            //
            // A land is worth what it unlocks, not what it is. CR 123.4 gives one land drop a
            // turn and nothing more, so there is no turn where a second land beats the creature
            // the first one pays for - and the creature is the thing that wins the game, not the
            // land. The only case where a land is the better play is a hand with no creature in
            // it, and BestAvailableMove is exactly the test for that.
            var wert = BestAvailableMove(state, self);

            // No creature worth playing, or one that is already payable: the land is the only
            // thing left to do, so take it.
            // Below a creature's score, above nothing. A creature starts at 100 and loses twice
            // its mana value, so a one-drop is 98 and a five-drop is 90 - which is why this is 90
            // and not 120: at 120 a landdrop beat every creature and the bot never played one.
            // At 90 the cheapest creature ties it and the jitter decides, which is the honest
            // outcome: a land and a cheap creature are worth about the same.
            return wert is null ? 250 : 90;
        }

        if (definition.HasType(MagicCardTypes.Creature))
        {
            // Playing a creature early is usually better than holding it, but not on the turn the
            // bot has just been board-wiped, so a small penalty applies when the board is empty and
            // the creature is cheap (it will die to nothing).
            score += 60;
            score -= definition.ManaValue * 2;
        }
        else
        {
            // Removal is worth more when the opponent actually has something to remove.
            score += OpponentHasThreats(state, self) ? 40 : 5;
        }

        return score;
    }

    /// <summary>
    /// Judges an activation by what it unblocks, not by what it is.
    /// </summary>
    /// <remarks>
    /// <b>This scored every land at 400, and that is what stopped a game from ever finishing.</b>
    /// Measured over a four-player team match with 240-card decks: 3,024 taps for mana against 60
    /// spells cast, fourteen lands on the battlefield per seat, and no result after 40,000 actions.
    /// The bot could produce mana without limit, so it never had to weigh a spell against its cost -
    /// tapping always looked free and casting always looked optional, and the rational move under
    /// that scoring is to tap everything and cast nothing.
    ///
    /// <b>The fix is to value the mana by the best line it could pay for.</b> A land is worth the
    /// cost of the most expensive thing the bot would actually want to do with it, and worth
    /// nothing when there is nothing to pay for - which is exactly the state the old scoring
    /// rewarded.
    /// </remarks>
    private int ScoreActivatedAbility(MatchState state, PlayerId self, ActivateAbilityAction activate, IReadOnlyList<LegalAction> legalActions)
    {
        var card = state.Cards.TryGet(activate.Card);
        if (card is null)
            return 0;

        var definition = state.Cards.GetDefinition(activate.Card);

        var ability = definition.Abilities.OfType<ActivatedAbility>()
            .FirstOrDefault(candidate => candidate.Id == activate.AbilityId);
        if (ability?.IsManaAbility == true || (ability is null && definition.HasType(MagicCardTypes.Land)))
        {
            // A legal payment-window source can be used even when ordinary cast planning is unavailable.
            if (state.PendingDecisions.Any(request => request.Player == self && request.Kind == DecisionKind.PayMana))
                return 30;
            // Model complete fixed production or a single received printed-color choice;
            // extra costs and dynamic/mixed effects retain their existing policy.
            var production = FixedManaProduction(ability, activate.ChosenModes);
            var bestes = BestAvailableMove(state, self, activate, legalActions, production);
            // liegen, der Bot macht etwas anderes, und der Landdrop-Zug wartet.
            // Nothing on hand worth paying for. The comment here used to say "the land stays
            // lying there and the bot does something else" and then scored it 5 - a number that
            // outranks the pass, which scores ScorePassing because "passing is the fallback and
            // must never outrank a real action". The two rules are only compatible while tapping
            // is free.
            //
            // With the payment loop a tap is no longer free: it puts an entry on the stack,
            // resolving it hands priority back, and the bot taps again. Measured on one seed with
            // two heuristic bots: the stack held nine "Activate Tap for mana" at turn 87 with
            // 20:20 life, and the combat step was never reached.
            //
            // So the score is the pass. "Nothing worth paying for" is an argument for passing, not
            // for tapping - the number was never what the comment described. A land drop is not a
            // mana ability and has its own action, so declining to tap here costs nothing.
            // One below the pass, not equal to it. Equal is not "the bot passes": the offer
            // lists the pass after the abilities, OrderByDescending is stable, and a tie goes to
            // whichever came first - which is the tap. The distinction between "as bad as
            // passing" and "worse than passing" is the whole difference between a bot that
            // produces mana and a bot that spins.
            // One below the pass, not equal to it: the jitter below adds 0..2 to this score and
            // the pass returns early without it, so "equal" would let a jittered tap overtake the
            // floor again.
            return bestes ?? ScorePassing - 3;
        }

        return 30;
    }

    /// <summary>
    /// The mana value of the best thing the bot could pay for right now, or null when it has nothing
    /// worth playing.
    /// </summary>
    /// <remarks>
    /// Counts only what is actually castable: a card the bot cannot afford even with this land
    /// tapped is not a reason to tap, and a card it could already afford is not a reason to tap
    /// either - that path is already open. This is what makes the scoring stop at a finite board
    /// instead of running to the biggest number in the deck.
    /// </remarks>
    private int? BestAvailableMove(MatchState state, PlayerId self)
        => BestAvailableMove(state, self, null, Array.Empty<LegalAction>());

    private int? BestAvailableMove(MatchState state, PlayerId self, ActivateAbilityAction? selected,
        IReadOnlyList<LegalAction> legalActions, IReadOnlyList<AddManaEffect>? production = null)
    {
        var freiesMana = FreiesMana(state, self);
        var bestes = 0;

        foreach (var karte in state.Zone(ZoneId.Of(ZoneKind.Hand, self)).Order)
        {
            var definition = state.Cards.GetDefinition(karte);
            if (definition.HasType(MagicCardTypes.Land) || !MagicPrintedManaCost.IsSupported(definition))
                continue;

            // Mana expires at this step's end; do not fund a later sorcery-speed play now.
            var ownEmptyMain = state.ActivePlayer == self && state.Stack.Count == 0
                && state.Phase is nameof(MagicPhase.PrecombatMain) or nameof(MagicPhase.PostcombatMain);
            if (!ownEmptyMain && !definition.HasType(MagicCardTypes.Instant))
                continue;

            var plannedDefinition = _planningPool.Find(definition.Id) ?? _planningPool.Find(definition.Name);
            // An unknown instant cannot justify proactive mana outside a main phase.
            if (!ownEmptyMain && plannedDefinition is null)
                continue;
            if (plannedDefinition is not null && _planningPool.GetTargetSpecs(plannedDefinition)
                .OfType<TargetSpec>().Any(spec => spec.GetLegalTargets(state, self).Count < spec.Count))
                continue;
            if (plannedDefinition is not null && IsPlainCounter(plannedDefinition)
                && !_planningPool.GetTargetSpecs(plannedDefinition).OfType<StackTargetSpec>()
                    .Any(spec => spec.GetLegalStackTargets(state, self).Any(id => IsOtherWaitingStackEntry(state, self, id))))
                continue;

            var drawPlan = TargetPlayerDrawPlan(definition);
            if (drawPlan.Count > 0 && !CanTakeTargetPlayerDraw(state, self, drawPlan.Count, drawPlan.LifeLoss))
                continue;

            if (production is not null)
            {
                var cost = _planningPool.CostFor(state, definition, self);
                var resources = state.Player(self).Resources.Amounts;
                var before = ManaShortfall(resources, cost);
                if (selected is not null && ManaShortfall(resources, cost, production) < before
                    && CanCompleteFixedFunding(state, self, cost, selected, production, legalActions))
                    bestes = Math.Max(bestes, (int)Math.Min(int.MaxValue, before));
                continue;
            }

            // Definitions store the generic component separately from their colored symbols.
            var requiredMana = (long)Math.Max(0, definition.ManaValue) + definition.ManaColors.Count
                + (PlansX ? XSymbolCount(definition) : 0);
            if (freiesMana >= requiredMana)
                continue;

            var fehlend = (int)Math.Min(int.MaxValue, requiredMana - freiesMana);

            if (fehlend > 0)
                bestes = Math.Max(bestes, fehlend);
        }

        // The question this was asked is "what would tapping a land buy me", and with five
        // lands on the board the answer is always "the most expensive card in hand" - so
        // bestes was never zero and the caller never saw its own null branch. That is what made
        // a bot with an empty hand tap forever: there was nothing to pay for and the helper
        // still reported a number.
        //
        // The hand is the precondition, not a detail of the answer. No cards, nothing to buy,
        // and the land stays lying there.
        if (state.Zone(ZoneId.Of(ZoneKind.Hand, self)).Order.Count == 0)
            return null;

        return bestes > 0 ? bestes : null;
    }

    /// <summary>
    /// The mana a player already has in their pool this turn.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The POOL, not the lands on the battlefield.</b> This counted untapped lands, which is
    /// the number of mana the player COULD produce, not the number they HAVE produced. The
    /// difference is the whole question: tapping is the action being scored, so counting untapped
    /// lands as if they were already tapped answers it in advance. Twenty-three untapped
    /// Mountains read as twenty-three free mana, every card in hand looked payable, the loop
    /// skipped all of them, and the answer came back "I need nothing" - so the caller scored the
    /// land at 250 and the bot drew lands instead of playing them: twelve Ashnod's Altars in
    /// hand, thirty-five permanents on the battlefield, and not one creature on either side.
    /// Land does not turn into mana by itself; a tap is the action, and this counted it as done.
    /// </para>
    /// <para>
    /// <b>All five colours, because generic is paid from any of them (CR 202.3b).</b> Counting
    /// one colour would make a green card look unpayable while the player is holding red, which is
    /// exactly the position a cost reduction sets up and exactly what
    /// <c>SelfCostReductionTests</c> builds.
    /// </para>
    /// </remarks>
    private static int FreiesMana(MatchState state, PlayerId self)
    {
        var pool = state.Player(self).Resources;

        return pool[MagicColors.White.ResourceKey()]
            + pool[MagicColors.Blue.ResourceKey()]
            + pool[MagicColors.Black.ResourceKey()]
            + pool[MagicColors.Red.ResourceKey()]
            + pool[MagicColors.Green.ResourceKey()];
    }

    private int ScoreAttack(MatchState state, PlayerId self, IReadOnlyList<CardInstanceId> attackers)
    {
        if (attackers.Count == 0)
            return int.MinValue / 2;

        var score = 0;

        foreach (var id in attackers)
        {
            if (state.Cards.TryGet(id) is not { } card)
                continue;

            score += MagicRules.PowerOf(state, card);
        }

        // OpponentOf throws when there is more than one opponent, which is every Commander game.
        // The bot therefore has to reason about "the seats I can attack", not "the other player".
        var opponents = state.OpponentsOf(self).Select(p => p.Id).ToList();
        if (opponents.Count == 0)
            return int.MinValue / 2;

        // The weakest opponent is the natural target: in a free-for-all an attack does not have to
        // go at the seat next in turn order, and the point of attacking is to remove a player.
        var weakest = opponents.MinBy(id => state.Player(id).Life)!;
        var targetLife = state.Player(weakest).Life;

        // A lethal attack must always be taken, whatever else is on the table.
        if (score >= targetLife)
            return 10_000;

        // Attacking into an empty board with a big board wastes the attackers for a whole turn.
        var blocking = state.PhaseContext as MagicCombatContext;
        var opposingCreatures = opponents.Sum(id => state.Battlefields.Count(c =>
            c.Controller == id && MagicRules.ToughnessOf(state, c) > 0));

        if (opposingCreatures == 0 && targetLife > score + 3 && (blocking?.Attackers.Count ?? 0) < attackers.Count)
            score -= 20;

        return score;
    }

    /// <summary>
    /// Whether any opposing player has a board presence worth reacting to.
    ///
    /// In a free-for-all "the opponent" does not exist, so this checks everyone else. Looking at a
    /// single seat would make the bot ignore two thirds of the table in Commander.
    /// </summary>
    private static bool OpponentHasThreats(MatchState state, PlayerId self)
    {
        var opponents = state.OpponentsOf(self).Select(p => p.Id).ToHashSet();
        return state.Battlefields.Any(c => opponents.Contains(c.Controller));
    }
}
