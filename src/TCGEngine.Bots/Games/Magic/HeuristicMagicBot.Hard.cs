// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// The <see cref="BotDifficulty.Hard"/> policies. The action entry point is reached only through a
/// branch guarded by <c>PlaysHard</c> (Hard, and Ultra where its lookahead does not decide); the combat entry points
/// (<see cref="DecideHardAttacks"/>, <see cref="DecideHardBlocks"/>) also serve Normal
/// (<see cref="UsesHardCombat"/>). Casual never runs this code and never consumes randomness
/// differently because of it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Public information only.</b> Everything below reads the seat's own <see cref="PlayerView"/>:
/// its own hand, the disclosed battlefield (power, toughness, damage, keywords, tapped state),
/// public life totals and the offers the engine produced. Nothing reads a <see cref="MatchState"/>,
/// an opponent's hand, a library order or a face-down card, and nothing simulates the engine.
/// </para>
/// <para>
/// <b>One reply ahead, on the public board.</b> An attack is judged against the opponent's best
/// block from the blocks the engine actually allows (none, one blocker on one attacker, or every
/// eligible blocker on one attacker), and then against the opponent's swing back on the following
/// turn with whatever creatures would survive. A block is judged by the combat it produces and by
/// the life it leaves. Removal is pointed at the most valuable visible opposing creature, and in the
/// seat's own main phase the mana is spent on the set of castable cards that uses the most of it.
/// </para>
/// <para>
/// <b>Only offered actions.</b> Each policy ranks the exact offers in the view and returns one of
/// them; when it cannot judge a position (unknown cards, more than one opponent) it returns null and
/// the Normal policy decides instead.
/// </para>
/// </remarks>
public sealed partial class HeuristicMagicBot
{
    /// <summary>
    /// Whether attacks and blocks are judged one reply ahead (<see cref="DecideHardAttacks"/>,
    /// <see cref="DecideHardBlocks"/>).
    /// </summary>
    /// <remarks>
    /// Hard and Normal. Normal used to attack with the most power regardless of blockers and scored a
    /// block whose blocker survives without killing above one that kills the attacker; the owner gave it
    /// Hard's combat judgement instead. Both entry points return null at a table of more than two
    /// players, where Normal's older scores still decide. Casual keeps its own scores.
    /// </remarks>
    private bool UsesHardCombat => _difficulty is BotDifficulty.Hard or BotDifficulty.Normal or BotDifficulty.Ultra;

    private const double HardWin = 1_000_000;
    // A swing back the seat could not survive is worse than any material loss this turn.
    private const double HardDeathPenalty = 5_000;

    /// <summary>A creature as the public battlefield shows it.</summary>
    private sealed record HardUnit(CardInstanceId Id, PlayerId Controller, int Power, int Toughness, int Damage, bool Tapped,
        bool Flying, bool Reach, bool Trample, bool FirstStrike, bool DoubleStrike, bool Deathtouch, bool Indestructible,
        bool Vigilance, bool Defender, bool Menace, bool Lifelink)
    {
        /// <summary>Damage that destroys it this turn; int.MaxValue when damage cannot.</summary>
        public int Lethal => Indestructible ? int.MaxValue : Math.Max(1, Toughness - Damage);

        /// <summary>Damage it deals to a player when unblocked.</summary>
        public int Hit => Math.Max(0, Power) * (DoubleStrike ? 2 : 1);

        /// <summary>A board value in "life points": a card is worth one, power counts more than toughness.</summary>
        public double Value => 1.0 + Math.Max(0, Power) + 0.5 * Math.Max(0, Toughness)
            + (Flying ? 1.0 : 0) + (Deathtouch ? 1.0 : 0) + (FirstStrike ? 1.0 : 0) + (DoubleStrike ? 2.0 : 0)
            + (Trample ? 0.5 : 0) + (Lifelink ? 0.5 : 0) + (Indestructible ? 2.0 : 0);
    }

    private static bool HardHas(CardView card, string keyword) =>
        card.Keywords.Any(entry => string.Equals(entry, keyword, StringComparison.OrdinalIgnoreCase));

    /// <summary>The disclosed creatures on the battlefield, one unambiguous description each.</summary>
    private static Dictionary<CardInstanceId, HardUnit> HardUnits(PlayerView view)
    {
        var references = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield).SelectMany(zone => zone.Cards)
            .GroupBy(card => card.Id).Where(group => group.Count() == 1 && group.Single().Revealed)
            .ToDictionary(group => group.Key, group => group.Single());
        var units = new Dictionary<CardInstanceId, HardUnit>();
        foreach (var group in view.AllKnownCards.GroupBy(card => card.Id))
        {
            if (group.Count() != 1 || !references.TryGetValue(group.Key, out var reference)) continue;
            var card = group.Single();
            if (card.Controller is not { } controller || !card.Types.Contains(MagicCardTypes.Creature)) continue;
            units[card.Id] = new HardUnit(card.Id, controller, card.Power, card.Toughness, card.Damage,
                card.IsTapped || reference.IsTapped,
                HardHas(card, MagicKeywords.Flying), HardHas(card, MagicKeywords.Reach), HardHas(card, MagicKeywords.Trample),
                HardHas(card, MagicKeywords.FirstStrike), HardHas(card, MagicKeywords.DoubleStrike),
                HardHas(card, MagicKeywords.Deathtouch), HardHas(card, MagicKeywords.Indestructible),
                HardHas(card, MagicKeywords.Vigilance), HardHas(card, MagicKeywords.Defender), HardHas(card, MagicKeywords.Menace),
                HardHas(card, MagicKeywords.Lifelink));
        }
        return units;
    }

    /// <summary>Whether the public keywords let this creature block that attacker (evasion only).</summary>
    private static bool HardCanBlock(HardUnit blocker, HardUnit attacker) =>
        !blocker.Tapped && (!attacker.Flying || blocker.Flying || blocker.Reach);

    /// <summary>
    /// One attacker against its blockers, from public power, toughness, damage and combat keywords.
    /// </summary>
    /// <remarks>
    /// A visible-value model, not a rules interpreter: first strike and double strike split the
    /// damage into two steps, deathtouch makes one point lethal, trample carries the excess over the
    /// blockers' lethal damage. The attacker spends its damage on the blockers it can kill, most
    /// valuable first.
    /// </remarks>
    private static (bool AttackerDies, List<HardUnit> BlockersDead, int Through) HardFight(HardUnit attacker, IReadOnlyList<HardUnit> blockers)
    {
        if (blockers.Count == 0) return (false, [], attacker.Hit);
        var remaining = blockers.Select(blocker => blocker.Lethal).ToArray();
        var dead = new bool[blockers.Count];
        var attackerDamage = 0;
        var attackerDead = false;
        var through = 0;
        var order = Enumerable.Range(0, blockers.Count)
            .OrderByDescending(i => blockers[i].Value / Math.Max(1, Math.Min(remaining[i], 1000))).ThenBy(i => i).ToArray();
        var anyFirst = attacker.FirstStrike || attacker.DoubleStrike || blockers.Any(b => b.FirstStrike || b.DoubleStrike);
        foreach (var firstStep in anyFirst ? new[] { true, false } : new[] { false })
        {
            bool Strikes(HardUnit unit) => firstStep ? unit.FirstStrike || unit.DoubleStrike : !unit.FirstStrike || unit.DoubleStrike;
            var incoming = 0;
            var deadly = false;
            for (var i = 0; i < blockers.Count; i++)
            {
                if (dead[i] || !Strikes(blockers[i])) continue;
                incoming += Math.Max(0, blockers[i].Power);
                deadly |= blockers[i].Deathtouch && blockers[i].Power > 0;
            }
            if (!attackerDead && Strikes(attacker))
            {
                var damage = Math.Max(0, attacker.Power);
                foreach (var i in order)
                {
                    if (dead[i] || damage <= 0) continue;
                    var need = attacker.Deathtouch && !blockers[i].Indestructible ? 1 : remaining[i];
                    if (need > damage) continue;
                    damage -= need; remaining[i] -= need; dead[i] = !blockers[i].Indestructible;
                }
                if (damage > 0)
                {
                    if (attacker.Trample && order.All(i => dead[i] || blockers[i].Indestructible && remaining[i] <= 0)) through += damage;
                    else if (attacker.Trample)
                    {
                        // Lethal damage must be assigned to every blocker before any tramples over.
                        foreach (var i in order.Where(i => !dead[i]))
                        {
                            var need = Math.Min(damage, blockers[i].Indestructible ? Math.Max(1, blockers[i].Toughness - blockers[i].Damage) : remaining[i]);
                            damage -= need; remaining[i] -= need;
                        }
                        through += damage;
                    }
                    else if (order.FirstOrDefault(i => !dead[i]) is var first && !dead[first]) remaining[first] -= damage;
                }
            }
            attackerDamage += incoming;
            if (!attacker.Indestructible && incoming > 0 && (deadly || attackerDamage >= attacker.Lethal)) attackerDead = true;
        }
        return (attackerDead, Enumerable.Range(0, blockers.Count).Where(i => dead[i]).Select(i => blockers[i]).ToList(), through);
    }

    /// <summary>How much one point of life is worth to a player at this life total.</summary>
    /// <remarks>A point is cheap at twenty and dear near zero; a creature trade is weighed in the same units.</remarks>
    private static double HardLifeWeight(int life) => 0.5 + Math.Max(0, 14 - life) / 6.0;

    /// <summary>
    /// The damage the opponent's surviving creatures could deal on their next turn, after the one
    /// block the engine lets this seat declare (one blocker on one attacker).
    /// </summary>
    private static int HardSwingBack(IEnumerable<HardUnit> theirAttackers, IReadOnlyList<HardUnit> myBlockers)
    {
        var attackers = theirAttackers.Where(unit => !unit.Defender && unit.Power > 0).ToList();
        var total = attackers.Sum(unit => unit.Hit);
        var prevented = 0;
        foreach (var attacker in attackers.Where(unit => !unit.Menace))
        foreach (var blocker in myBlockers)
        {
            if (!HardCanBlock(blocker with { Tapped = false }, attacker)) continue;
            var stopped = attacker.Trample ? Math.Min(attacker.Hit, blocker.Lethal) : attacker.Hit;
            prevented = Math.Max(prevented, stopped);
        }
        return total - prevented;
    }

    /// <summary>The opponent in a two-player game, or null when the table has another shape.</summary>
    private static PlayerViewEntry? HardSingleOpponent(PlayerView view)
    {
        var others = view.Players.Where(player => player.Id != view.Viewer && !player.HasLost).ToArray();
        return others.Length == 1 && view.Players.Count(player => player.Id == view.Viewer) == 1 ? others[0] : null;
    }

    /// <summary>
    /// Chooses among the offered attacks by the opponent's best public block and the swing back.
    /// </summary>
    private GameAction? DecideHardAttacks(PlayerView view)
    {
        var opponent = HardSingleOpponent(view);
        var me = view.Players.FirstOrDefault(player => player.Id == view.Viewer);
        if (opponent is null || me is null) return null;
        var candidates = view.LegalActions.Where(offer => offer.Action is DeclareAttackersAction attack
            && attack.Player == view.Viewer && attack.Attackers is not null
            && attack.Attackers.All(id => id.IsValid) && attack.Attackers.Distinct().Count() == attack.Attackers.Count
            && (attack.AttackedPlayers is null || attack.AttackedPlayers.Count == 0)
            && attack.SaddleTaps is not { Count: > 0 } && attack.EnlistTaps is not { Count: > 0 }
            && (attack.Attackers.Count == 0 || attack.Defender == opponent.Id)).ToArray();
        if (candidates.Length == 0) return null;
        var units = HardUnits(view);
        // An attacker this view cannot describe cannot be judged; leave the position to Normal.
        if (candidates.Any(offer => ((DeclareAttackersAction)offer.Action).Attackers.Any(id => !units.ContainsKey(id)))) return null;
        var mine = units.Values.Where(unit => unit.Controller == view.Viewer).ToList();
        var theirs = units.Values.Where(unit => unit.Controller == opponent.Id).ToList();
        var blockers = theirs.Where(unit => !unit.Tapped).ToList();
        var weightThem = HardLifeWeight(opponent.Life);
        var weightMe = HardLifeWeight(me.Life);
        // Hard with its own deck plan weighs the race (HeuristicMagicBot.Race.cs); everyone else keeps 1, 1, 1.
        var race = PlaysOwnDeckPlan ? HardRaceWeights(mine, theirs, me, opponent) : HardRace.Neutral;

        (double Value, int Damage) Judge(DeclareAttackersAction attack)
        {
            var attackers = attack.Attackers.Select(id => units[id]).ToList();
            var outcomes = new List<(double Value, int Damage, HashSet<CardInstanceId> Dead)>();
            void Add(IReadOnlyDictionary<CardInstanceId, List<HardUnit>> blocks)
            {
                var damage = 0; double value = 0; var deadIds = new HashSet<CardInstanceId>();
                var gained = 0;
                foreach (var attacker in attackers)
                {
                    var fight = HardFight(attacker, blocks.TryGetValue(attacker.Id, out var group) ? group : []);
                    damage += fight.Through;
                    if (attacker.Lifelink) gained += fight.Through;
                    if (fight.AttackerDies) { value -= attacker.Value * race.Loss; deadIds.Add(attacker.Id); }
                    foreach (var blocker in fight.BlockersDead) { value += blocker.Value; deadIds.Add(blocker.Id); }
                }
                value += damage >= opponent.Life ? HardWin : damage * weightThem * race.Damage + gained * weightMe * 0.5;
                outcomes.Add((value, damage, deadIds));
            }
            Add(new Dictionary<CardInstanceId, List<HardUnit>>());
            foreach (var attacker in attackers)
            {
                var legal = blockers.Where(blocker => HardCanBlock(blocker, attacker)).ToList();
                if (!attacker.Menace)
                    foreach (var blocker in legal) Add(new Dictionary<CardInstanceId, List<HardUnit>> { [attacker.Id] = [blocker] });
                if (legal.Count >= 2) Add(new Dictionary<CardInstanceId, List<HardUnit>> { [attacker.Id] = legal });
            }
            // The defender answers with the block that is worst for this seat (one reply ahead).
            var answer = outcomes.OrderBy(outcome => outcome.Value).ThenBy(outcome => outcome.Damage).First();
            if (answer.Value >= HardWin) return (answer.Value, answer.Damage);
            var attacking = attack.Attackers.ToHashSet();
            var keptBack = mine.Where(unit => !answer.Dead.Contains(unit.Id) && !unit.Tapped
                && (!attacking.Contains(unit.Id) || unit.Vigilance)).ToList();
            var swing = HardSwingBack(theirs.Where(unit => !answer.Dead.Contains(unit.Id)), keptBack);
            var value = answer.Value - swing * weightMe * 0.5 * race.Swing;
            if (swing >= me.Life) value -= HardDeathPenalty;
            return (value, answer.Damage);
        }

        var judged = candidates.Select((offer, index) => (Offer: offer, Index: index, Score: Judge((DeclareAttackersAction)offer.Action)))
            .OrderByDescending(entry => entry.Score.Value).ThenByDescending(entry => entry.Score.Damage)
            .ThenByDescending(entry => ((DeclareAttackersAction)entry.Offer.Action).Attackers.Count).ThenBy(entry => entry.Index)
            .ToArray();
        return judged[0].Offer.Action;
    }

    /// <summary>Chooses among the offered blocks by the combat they produce and the life they leave.</summary>
    private GameAction? DecideHardBlocks(PlayerView view)
    {
        var opponent = HardSingleOpponent(view);
        var me = view.Players.FirstOrDefault(player => player.Id == view.Viewer);
        if (opponent is null || me is null) return null;
        var candidates = view.LegalActions.Where(offer => offer.Action is DeclareBlockersAction block
            && block.Player == view.Viewer && block.Assignments is not null
            && block.Assignments.All(pair => pair is not null && pair.Blocker.IsValid && pair.Attacker.IsValid)
            && block.Assignments.Select(pair => pair.Blocker).Distinct().Count() == block.Assignments.Count).ToArray();
        if (candidates.Length == 0) return null;
        var units = HardUnits(view);
        // Only a creature on the battlefield attacks: a value elsewhere in the view (a private or stale entry) is not
        // an attacker and must not change the choice. An attacker on the battlefield that Hard cannot describe leaves
        // the decision to Normal below.
        var onBattlefield = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield).SelectMany(zone => zone.Cards)
            .Select(card => card.Id).ToHashSet();
        var attackers = view.AllKnownCards.Where(card => card.DefendingPlayer == view.Viewer && onBattlefield.Contains(card.Id))
            .Select(card => card.Id).Distinct().ToList();
        if (attackers.Any(id => !units.ContainsKey(id))) return null;
        if (candidates.Any(offer => ((DeclareBlockersAction)offer.Action).Assignments
                .Any(pair => !units.ContainsKey(pair.Blocker) || !units.ContainsKey(pair.Attacker)))) return null;
        var mine = units.Values.Where(unit => unit.Controller == view.Viewer).ToList();
        var weightThem = HardLifeWeight(opponent.Life);

        double Judge(DeclareBlockersAction declaration)
        {
            var groups = declaration.Assignments.GroupBy(pair => pair.Attacker)
                .ToDictionary(group => group.Key, group => group.Select(pair => units[pair.Blocker] with { Tapped = false }).ToList());
            var damage = 0; double value = 0; var dead = new HashSet<CardInstanceId>();
            foreach (var id in attackers)
            {
                var attacker = units[id];
                var fight = HardFight(attacker, groups.TryGetValue(id, out var group) ? group : []);
                damage += fight.Through;
                if (fight.AttackerDies) { value += attacker.Value; dead.Add(id); }
                foreach (var blocker in fight.BlockersDead) { value -= blocker.Value; dead.Add(blocker.Id); }
            }
            var lifeAfter = me.Life - damage;
            if (lifeAfter <= 0) return -HardWin - damage;
            // Life lost is weighed at the total it leaves, so a chump block is taken only when the
            // points it saves are dear.
            value -= damage * HardLifeWeight(lifeAfter);
            // The creatures that survive this combat are the ones that can race back next turn.
            var myAttackersNext = mine.Where(unit => !dead.Contains(unit.Id) && !unit.Defender).Sum(unit => unit.Hit);
            value += Math.Min(myAttackersNext, opponent.Life) * weightThem * 0.1;
            return value;
        }

        var judged = candidates.Select((offer, index) => (Offer: offer, Index: index, Score: Judge((DeclareBlockersAction)offer.Action)))
            .OrderByDescending(entry => entry.Score).ThenBy(entry => ((DeclareBlockersAction)entry.Offer.Action).Assignments.Count)
            .ThenBy(entry => entry.Index).ToArray();
        return judged[0].Offer.Action;
    }

    /// <summary>
    /// A registered spell whose single creature target is harmed: destroyed, exiled or bounced.
    /// </summary>
    private bool HardHarmfulCreatureSpell(CardDefinition definition)
    {
        if (!_planningPool.HasSpell(definition.Id)) return false;
        var recipe = _planningPool.AsSpellAbility(definition);
        return recipe.Targets.Count == 1 && recipe.Targets[0] is TargetSpec && recipe.Targets[0] is not StackTargetSpec
            && recipe.Effects.Count > 0
            && recipe.Effects[0] is DestroyEffect or ExileEffect or ExileCreatureForControllerLifeEffect or ReturnToHandEffect;
    }

    /// <summary>A visible opposing creature a harmful spell may usefully be aimed at.</summary>
    private static bool HardUsefulVictim(PlayerView view, HardUnit? unit, CardView? card) =>
        unit is not null && card is not null && unit.Controller != view.Viewer
        && view.Players.Any(player => player.Id == unit.Controller && !player.HasLost)
        && !HardHas(card, MagicKeywords.Shroud) && !HardHas(card, MagicKeywords.Hexproof);

    /// <summary>The ordinary priority window for Hard: Normal's planner with better targets and a fuller mana plan.</summary>
    private GameAction? DecideHardAction(PlayerView view, IReadOnlyList<LegalAction> offers, PlayerViewEntry self)
    {
        var cards = ObservedCards(view);
        var definitions = ResolveObservedDefinitions(cards);
        var battlefield = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield)
            .SelectMany(zone => zone.Cards).Where(card => card.Revealed).Select(card => card.Id).ToHashSet();
        var units = HardUnits(view);

        var safeOffers = offers.Where(offer => offer.Action is not ConcedeAction)
            .Where(offer => IsSafeObservedOffer(view, offer.Action, cards, definitions, battlefield)).ToList();

        // Harmful creature spells: only at an opposing creature, and only at the most valuable one
        // offered. The planner casts the first offer of a funded card, so the others are removed.
        var harmful = new HashSet<CardInstanceId>();
        foreach (var group in safeOffers.Where(offer => offer.Action is PlayCardAction play
                     && definitions.TryGetValue(play.Card, out var definition) && HardHarmfulCreatureSpell(definition))
                 .GroupBy(offer => ((PlayCardAction)offer.Action).Card).ToList())
        {
            harmful.Add(group.Key);
            var best = group.Where(offer => offer.Action is PlayCardAction { Targets.Count: 1, PlayerTargets.Count: 0, StackTargets.Count: 0 } play
                    && HardUsefulVictim(view, units.GetValueOrDefault(play.Targets[0]), cards.GetValueOrDefault(play.Targets[0])))
                .OrderByDescending(offer => units[((PlayCardAction)offer.Action).Targets[0]].Value)
                .FirstOrDefault();
            safeOffers.RemoveAll(offer => group.Contains(offer) && !ReferenceEquals(offer, best));
        }
        var hasVictim = units.Values.Any(unit => HardUsefulVictim(view, unit, cards.GetValueOrDefault(unit.Id)));

        // With its own deck list Hard also times its instants (HeuristicMagicBot.Instants.cs).
        var timing = PlaysOwnDeckPlan ? HardInstantTiming(view, cards, definitions, units) : null;
        if (timing is not null) safeOffers.RemoveAll(offer => !timing.Keeps(offer));

        var readyOffers = safeOffers.Where(offer => offer.DeferredManaCost is null).ToArray();
        var baseGoal = EligibleGoal(view, definitions, cards, battlefield);
        bool Goal(CardView card) => baseGoal(card)
            && (!definitions.TryGetValue(card.Id, out var definition) || !HardHarmfulCreatureSpell(definition) || hasVictim)
            && (timing is null || !timing.Held.Contains(card.Id));
        // X spells: priced at the X they are worth, or held (HeuristicMagicBot.XSpells.cs). Null without an X card.
        var xWindow = PlanXSpells(view, self, readyOffers, cards, definitions, Goal);
        if (xWindow is not null) { readyOffers = xWindow.Offers.ToArray(); cards = xWindow.Cards; }
        bool XGoal(CardView card) => (xWindow is null || !xWindow.Held.Contains(card.Id)) && Goal(card);
        var chosen = timing is { Reserve: > 0 }
            ? HardReservedManaPlan(view, self, readyOffers, XGoal, timing.Reserve)
            : HardManaPlan(view, self, readyOffers, XGoal);
        var planned = ObservedResourceFundingPolicy.ChooseBotOrdinary(
            ReducedView(view, cards, readyOffers), card => XGoal(card)
                && (chosen is null || chosen.Contains(card.Id) || xWindow?.Planned.Contains(card.Id) == true),
            ObservedAbilityGoals(view, cards, definitions, battlefield),
            EligibleActivation(view, definitions, cards, battlefield));
        if (planned is not null && !offers.Any(offer => ReferenceEquals(offer.Action, planned.Action))) planned = null;

        var candidates = readyOffers
            .Select(offer => (Offer: offer, Score: ObservedScore(offer, planned, cards, definitions, FreePlanarRoll(view, self))))
            .ToArray();
        if (candidates.Length == 0) return OfferedPass(offers);
        var top = candidates.Max(entry => entry.Score);
        if (top <= 0) return ChooseChannelFunding(view, self, safeOffers, cards, definitions, battlefield)
            ?? OfferedPass(offers);
        // Hard takes the deliberate top-ranked offer, exactly as Normal does.
        var ranked = candidates.Where(entry => entry.Score == top).ToArray();
        return ranked[0].Offer.Action;
    }

    /// <summary>
    /// In the seat's own empty main phase: the cards in hand that together use the most of the mana
    /// this seat can make right now. Null keeps Normal's cheapest-first order.
    /// </summary>
    /// <remarks>
    /// Normal funds the cheapest castable card first, so four lands and a hand of a one-drop and a
    /// four-drop cast the one-drop and waste three mana. The mana counted is the seat's own pool plus
    /// one offered activation per untapped source it controls (the best one each source offers);
    /// colours are left to the planner, which still refuses a card it cannot actually fund.
    /// </remarks>
    private static HashSet<CardInstanceId>? HardManaPlan(PlayerView view, PlayerViewEntry self,
        IReadOnlyList<LegalAction> offers, Func<CardView, bool> goal)
    {
        var ownEmptyMain = view.ActivePlayer == view.Viewer && view.Stack.Count == 0
            && view.Phase is "PrecombatMain" or "PostcombatMain";
        if (!ownEmptyMain) return null;
        var hand = view.Zones.Where(zone => zone.Zone.Owner == view.Viewer && zone.Zone.Kind == ZoneKind.Hand)
            .SelectMany(zone => zone.Cards).Where(card => card.Revealed).Select(card => card.Id).ToHashSet();
        var castable = view.AllKnownCards.Where(card => hand.Contains(card.Id) && !card.Types.Contains(MagicCardTypes.Land)
                && card.ResourceCost is { Specific: not null, SpendableTypes: not null } && goal(card))
            .DistinctBy(card => card.Id)
            .Select(card => (card.Id, Cost: card.ResourceCost!.AnyAmount + card.ResourceCost.Specific.Values.Sum(),
                Creature: card.Types.Contains(MagicCardTypes.Creature), Types: card.ResourceCost.SpendableTypes))
            .Where(entry => entry.Cost >= 0)
            .ToList();
        if (castable.Count < 2 || castable.Count > 14) return null;
        var types = castable.SelectMany(entry => entry.Types).ToHashSet(StringComparer.Ordinal);
        var pool = (self.PrivatePools ?? []).Where(entry => types.Contains(entry.Key)).Sum(entry => Math.Max(0, entry.Amount));
        var untapped = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield).SelectMany(zone => zone.Cards)
            .Where(card => card.Revealed && !card.IsTapped).Select(card => card.Id).ToHashSet();
        var sources = offers.Where(offer => offer.Action is ActivateAbilityAction activation && activation.Player == view.Viewer
                && untapped.Contains(activation.Card) && offer.ResourceGain is { Count: > 0 }
                && offer.ResourceGain.All(pair => pair.Value > 0 && types.Contains(pair.Key)))
            .GroupBy(offer => ((ActivateAbilityAction)offer.Action).Card)
            .Sum(group => group.Max(offer => offer.ResourceGain!.Values.Sum()));
        var mana = pool + sources;
        if (mana <= 0) return null;

        var bestMask = 0; var bestSpent = -1; var bestTop = -1; var bestCreatures = -1;
        for (var mask = 1; mask < 1 << castable.Count; mask++)
        {
            int spent = 0, top = 0, creatures = 0;
            for (var i = 0; i < castable.Count; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                spent += castable[i].Cost; top = Math.Max(top, castable[i].Cost); creatures += castable[i].Creature ? 1 : 0;
            }
            if (spent > mana) continue;
            if (spent > bestSpent || spent == bestSpent && (top > bestTop || top == bestTop && creatures > bestCreatures))
            {
                bestMask = mask; bestSpent = spent; bestTop = top; bestCreatures = creatures;
            }
        }
        if (bestSpent <= 0) return null;
        return Enumerable.Range(0, castable.Count).Where(i => (bestMask & (1 << i)) != 0).Select(i => castable[i].Id).ToHashSet();
    }
}
