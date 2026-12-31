// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// Hard's instant timing: when a counter, an instant draw spell, a combat trick or a burn spell in the
/// seat's own hand is worth casting, and at what.
/// </summary>
/// <remarks>
/// <para>
/// <b>Public information and the own hand only.</b> Everything here reads the seat's own
/// <see cref="PlayerView"/>: the cards in its own hand, the public stack (controller, description,
/// disclosed targets and the disclosed spell cards in the stack zone), the disclosed battlefield and the
/// public life totals and hand counts. It never reads an opponent's hand or a library.
/// </para>
/// <para>
/// <b>Only a filter over offers.</b> The timing never builds an action. It names the own hand cards that
/// wait for a better window (<see cref="HardTiming.Held"/>), the single target a targeted card is kept for
/// (<see cref="HardTiming.Chosen"/>: the target, picked from the board because the cast offers appear only once
/// the mana is in the pool) and the mana the own main phase leaves open
/// (<see cref="HardTiming.Reserve"/>); the shared planner still funds and casts.
/// </para>
/// <para>
/// <b>Hard with its own deck list only.</b> <see cref="PlaysOwnDeckPlan"/> guards the one call site, so
/// Casual and Normal never run this code.
/// </para>
/// </remarks>
public sealed partial class HeuristicMagicBot
{
    // A spell worth less than this is let through rather than countered: a 2/2 for two (4.0) is not
    // worth a card and the mana held all turn; a 3/3 (5.5), a 2/2 flyer (5.0) or a creature aimed at by
    // removal worth that much is. Units are HardUnit.Value ("life points").
    private const double CounterMinWorth = 4.5;
    // With a second counter in hand the seat can afford to answer a little less: one copy is left.
    private const double CounterMinWorthWithSpare = 4.0;
    // A non-creature spell without an own target is worth its mana value plus the card itself.
    private const double SpellCardWorth = 1.0;
    // A combat trick is cast when it wins or saves at least this much in the fight it changes: about a
    // two-power creature, so a pump that only adds two damage to an unblocked attacker at high life waits.
    private const double TrickMinGain = 2.5;
    // Burn kills a creature only when the creature is worth at least this much (a 1/1 is 2.5).
    private const double BurnCreatureMinValue = 3.0;

    /// <summary>What the instant timing decided for one priority window.</summary>
    private sealed class HardTiming
    {
        /// <summary>Own hand cards that wait for a later window; neither funded nor cast now.</summary>
        public HashSet<CardInstanceId> Held { get; } = [];

        /// <summary>
        /// The one target a targeted card may be cast at now; offers of it at anything else are dropped. The
        /// cast offers appear only once the mana is in the pool, so the target is chosen from the board.
        /// </summary>
        public Dictionary<CardInstanceId, HardTarget> Chosen { get; } = [];

        /// <summary>Mana the own main phase leaves untapped for a held response.</summary>
        public int Reserve { get; set; }

        /// <summary>Whether this offer survives the timing.</summary>
        public bool Keeps(LegalAction offer) => offer.Action is not PlayCardAction play
            || !Held.Contains(play.Card) && (!Chosen.TryGetValue(play.Card, out var target) || target.Matches(play));
    }

    /// <summary>One target: a permanent, a player or a stack entry.</summary>
    private sealed record HardTarget(CardInstanceId? Card = null, PlayerId? Player = null, StackItemId? Stack = null)
    {
        public bool Matches(PlayCardAction play) =>
            Card is { } card ? play.Targets.Count == 1 && play.Targets[0] == card && play.PlayerTargets.Count == 0 && play.StackTargets.Count == 0
            : Player is { } player ? play.PlayerTargets.Count == 1 && play.PlayerTargets[0] == player && play.Targets.Count == 0 && play.StackTargets.Count == 0
            : Stack is { } stack && play.StackTargets.Count == 1 && play.StackTargets[0] == stack;
    }

    /// <summary>The timing role of a registered card in the own hand.</summary>
    private enum HardInstantRole { None, Counter, InstantDraw, Trick, Burn }

    private HardInstantRole HardRoleOf(CardDefinition definition)
    {
        if (IsPlainCounter(definition)) return HardInstantRole.Counter;
        if (!_planningPool.HasSpell(definition.Id)) return HardInstantRole.None;
        if (IsPlainPositiveDamageRecipe(definition) && !IsCreatureSelfPowerDamageSpell(_planningPool.AsSpellAbility(definition)))
            return HardInstantRole.Burn;
        if (!definition.HasType(MagicCardTypes.Instant)) return HardInstantRole.None;
        if (IsPlainPositiveStatRecipe(definition)) return HardInstantRole.Trick;
        // Draw without a creature target (Opt, Consider, Vision Skeins, Revitalize): a harmful spell that
        // also draws (Repulse) keeps its removal timing.
        if (!HardHarmfulCreatureSpell(definition) && PlanDrawSpell(definition)
            && _planningPool.AsSpellAbility(definition).Targets.All(target => target is PlayerTargetSpec))
            return HardInstantRole.InstantDraw;
        return HardInstantRole.None;
    }

    /// <summary>The fixed damage of a registered plain damage spell, or 0.</summary>
    private int HardBurnAmount(CardDefinition definition) =>
        _planningPool.HasSpell(definition.Id) && _planningPool.AsSpellAbility(definition).Effects is [DamageTargetEffect { Amount: StaticValue { Value: > 0 } amount }, ..]
            ? amount.Value : 0;

    /// <summary>The cost of a hand card as the view prices it, or -1 when it is not priced.</summary>
    private static int HardCostOf(CardView card) =>
        card.ResourceCost is { Specific: not null } cost ? cost.AnyAmount + cost.Specific.Values.Sum() : -1;

    /// <summary>Decides the instant timing of the own hand for this priority window.</summary>
    private HardTiming HardInstantTiming(PlayerView view, IReadOnlyDictionary<CardInstanceId, CardView> cards,
        IReadOnlyDictionary<CardInstanceId, CardDefinition> definitions, IReadOnlyDictionary<CardInstanceId, HardUnit> units)
    {
        var timing = new HardTiming();
        var opponent = HardSingleOpponent(view);
        var me = view.Players.FirstOrDefault(player => player.Id == view.Viewer);
        // A table this model cannot describe keeps today's behaviour.
        if (opponent is null || me is null) return timing;
        var plan = _ownDeckPlan!;

        var ownMain = view.ActivePlayer == view.Viewer && view.Stack.Count == 0 && view.Phase is "PrecombatMain" or "PostcombatMain";
        var opponentsEnd = view.ActivePlayer == opponent.Id && view.Stack.Count == 0 && view.Phase == "End";
        var afterBlocks = view.Stack.Count == 0 && view.Phase == "Combat" && view.PhaseStep == "BeforeDamagePriority";
        var top = view.Stack.Count > 0 ? view.Stack[^1] : null;
        var answerable = top is not null && top.Controller == opponent.Id;

        var hand = view.Zones.Where(zone => zone.Zone.Owner == view.Viewer && zone.Zone.Kind == ZoneKind.Hand)
            .SelectMany(zone => zone.Cards).Where(card => card.Revealed).Select(card => card.Id).Distinct().ToArray();
        var roles = hand.Where(id => definitions.ContainsKey(id) && cards.ContainsKey(id))
            .Select(id => (Id: id, Role: HardRoleOf(definitions[id]))).Where(entry => entry.Role != HardInstantRole.None).ToArray();
        if (roles.Length == 0) return timing;
        var counters = roles.Count(entry => entry.Role == HardInstantRole.Counter);

        foreach (var (id, role) in roles)
        {
            switch (role)
            {
                case HardInstantRole.Counter:
                {
                    // Only the opponent's spell on top is answered; anything below it is already answered
                    // by whatever sits above it, possibly an own counter.
                    var threshold = counters >= 2 ? CounterMinWorthWithSpare : CounterMinWorth;
                    var spell = answerable ? HardStackSpell(top!) : null;
                    if (spell is not null && HardCounterFits(definitions[id], spell)
                        && HardStackWorth(view, top!, spell, units) >= threshold) timing.Chosen[id] = new HardTarget(Stack: top!.Id);
                    else timing.Held.Add(id);
                    break;
                }
                case HardInstantRole.InstantDraw:
                    // Drawn at the end of the opponent's turn with mana that was held and not needed.
                    if (!opponentsEnd) timing.Held.Add(id);
                    break;
                case HardInstantRole.Trick:
                {
                    var best = afterBlocks ? HardBestTrick(view, cards, definitions[id], units, me, opponent) : null;
                    if (best is not null) timing.Chosen[id] = best; else timing.Held.Add(id);
                    break;
                }
                case HardInstantRole.Burn:
                {
                    var best = HardBestBurn(view, HardBurnAmount(definitions[id]), cards, units, opponent, plan);
                    if (best is not null) timing.Chosen[id] = best; else timing.Held.Add(id);
                    break;
                }
            }
        }

        // No mana is held for a counterspell in the own main phase. The held mana was spent on nothing: a counter only
        // answers a spell worth CounterMinWorth, which most early spells are not, and the creatures left in hand cost a
        // turn each (measured on BlueCounter: 100 of 155 own turns ended with a castable creature in hand). A counter
        // still answers a spell when mana is left over after the main phase's casts.
        // Before combat the cheapest trick's mana stays open while an own creature can attack, so the trick
        // can be cast after blockers; the second main phase spends it.
        if (ownMain && view.Phase == "PrecombatMain"
            && units.Values.Any(unit => unit.Controller == view.Viewer && !unit.Tapped && !unit.Defender && unit.Power > 0))
            timing.Reserve += roles.Where(entry => entry.Role == HardInstantRole.Trick)
                .Select(entry => HardCostOf(cards[entry.Id])).Where(cost => cost > 0).DefaultIfEmpty(0).Min();
        return timing;
    }

    /// <summary>
    /// The printed card behind an opposing stack entry, from the entry's public description ("Cast Name")
    /// looked up in the planning pool. Null for an ability, a face-down spell or a name the pool does not know.
    /// </summary>
    /// <remarks>
    /// The view discloses a spell on the stack only through that description, and the name announced on
    /// casting is public. Only printed characteristics are read: the spell's current state is not known.
    /// </remarks>
    private CardDefinition? HardStackSpell(StackView entry)
    {
        const string cast = "Cast ";
        if (!entry.Description.StartsWith(cast, StringComparison.Ordinal)) return null;
        var definition = _planningPool.Find(entry.Description[cast.Length..]);
        return definition is not null && string.Equals(definition.Name, entry.Description[cast.Length..], StringComparison.Ordinal)
            ? definition : null;
    }

    /// <summary>
    /// Whether the counter's registered target text admits this spell: "target spell", or a creature /
    /// noncreature restriction the spell's printed types meet. Any other restriction is not guessed at.
    /// </summary>
    private bool HardCounterFits(CardDefinition counter, CardDefinition spell)
    {
        var text = _planningPool.AsSpellAbility(counter).Targets is [StackTargetSpec target] ? target.Describe() : "";
        var creature = spell.HasType(MagicCardTypes.Creature);
        return text switch
        {
            "target spell" => true,
            "target creature spell" => creature,
            "target noncreature spell" => !creature,
            _ => false,
        };
    }

    /// <summary>
    /// How much an opposing spell is worth answering: the own creatures it aims at, or the spell itself as
    /// its printed card shows it (a creature by its combat value, anything else by its mana value).
    /// </summary>
    private static double HardStackWorth(PlayerView view, StackView entry, CardDefinition spell,
        IReadOnlyDictionary<CardInstanceId, HardUnit> units)
    {
        var aimed = entry.Targets.Select(target => units.GetValueOrDefault(target.Id))
            .Where(unit => unit is not null && unit.Controller == view.Viewer).Sum(unit => unit!.Value);
        bool Has(string keyword) => spell.HasKeyword(keyword);
        var own = spell.HasType(MagicCardTypes.Creature)
            ? new HardUnit(CardInstanceId.None, entry.Controller, spell.Stats.Power, spell.Stats.Toughness, 0, false,
                Has(MagicKeywords.Flying), Has(MagicKeywords.Reach), Has(MagicKeywords.Trample), Has(MagicKeywords.FirstStrike),
                Has(MagicKeywords.DoubleStrike), Has(MagicKeywords.Deathtouch), Has(MagicKeywords.Indestructible),
                Has(MagicKeywords.Vigilance), Has(MagicKeywords.Defender), Has(MagicKeywords.Menace), Has(MagicKeywords.Lifelink)).Value
            : SpellCardWorth + spell.ManaValue + spell.ManaColors.Count;
        return Math.Max(aimed, own);
    }

    /// <summary>
    /// The own creature whose pump changes the declared combat most, or null when none is worth the card.
    /// </summary>
    /// <remarks>
    /// Each own creature is judged on the fight it is in: an own attacker against its declared blockers, an
    /// own blocker in the group that blocks one attacker. The gain is the value of the creatures it kills or
    /// saves plus the extra damage it pushes through; damage that makes an unblocked attack lethal wins.
    /// </remarks>
    private HardTarget? HardBestTrick(PlayerView view, IReadOnlyDictionary<CardInstanceId, CardView> cards, CardDefinition definition,
        IReadOnlyDictionary<CardInstanceId, HardUnit> units, PlayerViewEntry me, PlayerViewEntry opponent)
    {
        if (_planningPool.AsSpellAbility(definition).Effects is not [ModifyStatsEffect stats]) return null;
        var onBattlefield = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield).SelectMany(zone => zone.Cards)
            .Select(card => card.Id).ToHashSet();
        var attacking = view.AllKnownCards.Where(card => card.DefendingPlayer is not null && onBattlefield.Contains(card.Id)
                && units.ContainsKey(card.Id))
            .GroupBy(card => card.Id).Where(group => group.Count() == 1).Select(group => group.Single()).ToList();
        if (attacking.Count == 0) return null;
        List<HardUnit> BlockersOf(CardView attacker) =>
            attacker.BlockedBy.Select(id => units.GetValueOrDefault(id)).Where(unit => unit is not null).Select(unit => unit!).ToList();
        var unblockedDamage = attacking.Where(card => card.Controller == view.Viewer && card.DefendingPlayer == opponent.Id
            && card.BlockedBy.Count == 0).Sum(card => units[card.Id].Hit);

        HardTarget? best = null; var bestGain = TrickMinGain - 1e-9;
        foreach (var target in units.Values.Where(unit => unit.Controller == view.Viewer).OrderBy(unit => unit.Id.Value))
        {
            if (!cards.TryGetValue(target.Id, out var targetCard) || HardHas(targetCard, MagicKeywords.Shroud)) continue;
            var pumped = target with { Power = target.Power + stats.Power, Toughness = target.Toughness + stats.Toughness };
            double gain = 0;
            if (attacking.FirstOrDefault(card => card.Id == target.Id) is { } own && own.Controller == view.Viewer)
            {
                var blockers = BlockersOf(own);
                if (blockers.Count == 0)
                {
                    var extra = pumped.Hit - target.Hit;
                    gain = own.DefendingPlayer == opponent.Id && unblockedDamage < opponent.Life && unblockedDamage + extra >= opponent.Life
                        ? HardWin : extra * HardLifeWeight(opponent.Life - unblockedDamage);
                }
                else
                {
                    var before = HardFight(target, blockers); var after = HardFight(pumped, blockers);
                    gain = after.BlockersDead.Sum(unit => unit.Value) - before.BlockersDead.Sum(unit => unit.Value)
                        + (before.AttackerDies && !after.AttackerDies ? target.Value : 0)
                        + (after.Through - before.Through) * HardLifeWeight(opponent.Life);
                }
            }
            else if (attacking.FirstOrDefault(card => card.BlockedBy.Contains(target.Id) && card.Controller == opponent.Id) is { } theirs)
            {
                var attacker = units[theirs.Id];
                var group = BlockersOf(theirs);
                var pumpedGroup = group.Select(unit => unit.Id == target.Id ? pumped : unit).ToList();
                var before = HardFight(attacker, group); var after = HardFight(attacker, pumpedGroup);
                gain = (after.AttackerDies && !before.AttackerDies ? attacker.Value : 0)
                    + (before.BlockersDead.Any(unit => unit.Id == target.Id) && !after.BlockersDead.Any(unit => unit.Id == target.Id) ? target.Value : 0)
                    + (before.Through - after.Through) * HardLifeWeight(me.Life);
            }
            if (gain > bestGain) { best = new HardTarget(Card: target.Id); bestGain = gain; }
        }
        return best;
    }

    /// <summary>
    /// Where a plain damage spell goes: the opponent's face when that is lethal or wins the race, else the
    /// most valuable opposing creature it actually kills; null holds it.
    /// </summary>
    /// <remarks>
    /// The race is won when the damage plus what the own creatures can swing for next turn reaches the
    /// opponent's life, or when an aggro plan finds no creature worth the card. A creature the damage cannot
    /// kill (toughness left above the damage, or indestructible) is never a target.
    /// </remarks>
    private static HardTarget? HardBestBurn(PlayerView view, int amount,
        IReadOnlyDictionary<CardInstanceId, CardView> cards, IReadOnlyDictionary<CardInstanceId, HardUnit> units,
        PlayerViewEntry opponent, MagicDeckPlan plan)
    {
        if (amount <= 0) return null;
        var face = new HardTarget(Player: opponent.Id);
        if (amount >= opponent.Life) return face;
        var kill = units.Values.Where(unit => unit.Controller == opponent.Id && !unit.Indestructible && unit.Lethal <= amount
                && cards.TryGetValue(unit.Id, out var card) && HardUsefulVictim(view, unit, card))
            .OrderByDescending(unit => unit.Value).ThenBy(unit => unit.Id.Value).FirstOrDefault();
        var killValue = kill?.Value ?? 0;
        var swing = units.Values.Where(unit => unit.Controller == view.Viewer && !unit.Defender && unit.Power > 0).Sum(unit => unit.Hit);
        var theirBlockers = units.Values.Count(unit => unit.Controller == opponent.Id && !unit.Defender);
        // Unblockable in practice: no opposing creature to block the swing that follows.
        if (theirBlockers == 0 && amount + swing >= opponent.Life) return face;
        if (plan.Kind == MagicDeckPlanKind.Aggro && killValue < BurnCreatureMinValue) return face;
        return killValue >= BurnCreatureMinValue ? new HardTarget(Card: kill!.Id) : null;
    }

    /// <summary>
    /// In the own empty main phase with mana held back: the castable hand cards that use the most of the
    /// mana left after the reserve. Empty when nothing fits.
    /// </summary>
    private static HashSet<CardInstanceId> HardReservedManaPlan(PlayerView view, PlayerViewEntry self,
        IReadOnlyList<LegalAction> offers, Func<CardView, bool> goal, int reserve)
    {
        var hand = view.Zones.Where(zone => zone.Zone.Owner == view.Viewer && zone.Zone.Kind == ZoneKind.Hand)
            .SelectMany(zone => zone.Cards).Where(card => card.Revealed).Select(card => card.Id).ToHashSet();
        var castable = view.AllKnownCards.Where(card => hand.Contains(card.Id) && !card.Types.Contains(MagicCardTypes.Land)
                && card.ResourceCost is { Specific: not null, SpendableTypes: not null } && goal(card))
            .DistinctBy(card => card.Id)
            .Select(card => (card.Id, Cost: HardCostOf(card), Creature: card.Types.Contains(MagicCardTypes.Creature),
                Types: card.ResourceCost!.SpendableTypes))
            .Where(entry => entry.Cost >= 0).Take(14).ToList();
        if (castable.Count == 0) return [];
        var types = castable.SelectMany(entry => entry.Types).ToHashSet(StringComparer.Ordinal);
        var pool = (self.PrivatePools ?? []).Where(entry => types.Contains(entry.Key)).Sum(entry => Math.Max(0, entry.Amount));
        var untapped = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield).SelectMany(zone => zone.Cards)
            .Where(card => card.Revealed && !card.IsTapped).Select(card => card.Id).ToHashSet();
        var sources = offers.Where(offer => offer.Action is ActivateAbilityAction activation && activation.Player == view.Viewer
                && untapped.Contains(activation.Card) && offer.ResourceGain is { Count: > 0 }
                && offer.ResourceGain.All(pair => pair.Value > 0 && types.Contains(pair.Key)))
            .GroupBy(offer => ((ActivateAbilityAction)offer.Action).Card)
            .Sum(group => group.Max(offer => offer.ResourceGain!.Values.Sum()));
        var mana = pool + sources - reserve;
        if (mana <= 0) return [];

        var bestMask = 0; var bestSpent = 0; var bestTop = -1; var bestCreatures = -1;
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
        return Enumerable.Range(0, castable.Count).Where(i => (bestMask & (1 << i)) != 0).Select(i => castable[i].Id).ToHashSet();
    }
}
