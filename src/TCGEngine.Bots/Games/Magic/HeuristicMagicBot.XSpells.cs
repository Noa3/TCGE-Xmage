// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// X spells: how much mana goes into X, and which of a card's X offers is cast.
/// </summary>
/// <remarks>
/// <para>
/// <b>What went wrong.</b> The view publishes no funding price for a card with {X} in its cost (the rules cannot price it
/// before X is announced), so the planner never tapped for one; its cast was only offered once other mana happened to
/// float, and then only up to that pool, and the first offer, X = 0, was taken. Stumpsquall Hydra entered as a 0/0 and
/// died, Genesis Wave and Exsanguinate did nothing: 11 of 11 X cards measured were wasted that way.
/// </para>
/// <para>
/// <b>What this does.</b> For every X card in the seat's own hand (or command zone) it reckons the largest X the seat can
/// still make this step (its pool plus the best offered production of each untapped source; {X}{X} counts twice; a
/// "spend only ... mana on X" colour is counted on its own), decides the X the card is worth and publishes that as the
/// card's price to the unchanged planner: fixed part plus X times the X symbols. Its other X offers are withdrawn, so the
/// cast the planner reaches is exactly the chosen one. Cheaper cards in hand are still funded first (the planner takes
/// goals cheapest first), so the X card gets what the turn leaves. A card whose useful X cannot be paid is held: no
/// X = 0 cast, no tap for it.
/// </para>
/// <para>
/// <b>What a card does is read from its registered recipe</b>: a spell aimed at a damage target (a single target or a
/// divided one) deals X damage and is sized to a kill; every other X card (creatures entering with X counters, drains,
/// searches, board spells) is worth most at the largest X. Only this seat's view and offers are read.
/// </para>
/// </remarks>
public sealed partial class HeuristicMagicBot
{
    /// <summary>
    /// Whether X spells are funded and sized (the default). False is the policy from before, which cast every X spell
    /// that happened to be offered for X = 0; it exists as the yardstick of the strength measurement.
    /// </summary>
    public bool PlansX { get; init; } = true;

    /// <summary>Face damage below this is not worth an X burn spell, unless it kills.</summary>
    private const int XFaceDamageFloor = 3;

    /// <summary>How many X values are tried for funding below the largest one before falling back to the least useful one.</summary>
    private const int XFundingTries = 4;

    private static readonly Regex SpendOnlyOnX = new(@"Spend only (?<colors>[a-z]+(?: and/or [a-z]+)?) mana on X\.",
        RegexOptions.CultureInvariant);

    private static readonly IReadOnlyList<string> XSpendableTypes =
        Array.AsReadOnly(PlanningManaTypes.Select(color => color.ResourceKey()).ToArray());

    /// <summary>The X decisions of one priority window.</summary>
    /// <param name="Cards">The observed cards, X cards repriced at their chosen X.</param>
    /// <param name="Offers">The ready offers, other X offers of a planned card and every X offer of a held card withdrawn.</param>
    /// <param name="Held">X cards not worth casting now: no goal, no offer.</param>
    /// <param name="Planned">X cards being funded at their chosen X.</param>
    private sealed record XWindow(Dictionary<CardInstanceId, CardView> Cards, List<LegalAction> Offers,
        HashSet<CardInstanceId> Held, HashSet<CardInstanceId> Planned);

    /// <summary>The number of {X} symbols in a printed cost; zero for a card without X.</summary>
    private static int XSymbolCount(CardDefinition definition) =>
        definition.PrintedManaCost is { Length: > 0 } printed
            ? Regex.Matches(printed, @"\{X\}", RegexOptions.CultureInvariant).Count
            : 0;

    /// <summary>
    /// A cast offered before its X is chosen (the rules ask for X afterwards and pay from untapped lands). Never taken by
    /// the bot: it chooses X itself from the per-X offers, and the old policy never saw this offer.
    /// </summary>
    private static bool IsAskedXOffer(GameAction action) =>
        action is PlayCardAction play && play.ChosenModes.Contains("magic.ask-x");

    /// <summary>The announced X of a cast offer, or null when it announces none.</summary>
    private static int? OfferedX(GameAction action)
    {
        if (action is not PlayCardAction play) return null;
        foreach (var mode in play.ChosenModes)
            if (mode.StartsWith("x:", StringComparison.Ordinal)
                && int.TryParse(mode.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                return value;
        return null;
    }

    private static string OfferTargets(PlayCardAction play) =>
        string.Join(",", play.Targets.Select(id => "c" + id.Value)) + "|" + string.Join(",", play.PlayerTargets.Select(id => "p" + id.Value))
        + "|" + string.Join(",", play.StackTargets.Select(id => "s" + id.Value));

    /// <summary>Whether the registered recipe deals its X as damage to what it targets.</summary>
    private bool IsXDamageRecipe(CardDefinition definition) =>
        !definition.HasType(MagicCardTypes.Creature) && _planningPool.HasSpell(definition.Id)
        && _planningPool.AsSpellAbility(definition).Targets is [var target]
        && target is DamageTargetSpec or EvenDivideTargetsSpec;

    private static IReadOnlyList<string>? SpendOnlyXColours(CardDefinition definition)
    {
        if (SpendOnlyOnX.Match(definition.OracleText ?? "") is not { Success: true } match) return null;
        var colours = new List<string>();
        foreach (var word in match.Groups["colors"].Value.Split(" and/or ", StringSplitOptions.None))
        {
            MagicColors? colour = word switch
            {
                "white" => MagicColors.White, "blue" => MagicColors.Blue, "black" => MagicColors.Black,
                "red" => MagicColors.Red, "green" => MagicColors.Green, _ => null,
            };
            if (colour is null) return null;
            colours.Add(colour.Value.ResourceKey());
        }
        return colours;
    }

    /// <summary>
    /// Decides every X card of this window, or null when the seat holds none (the window is then exactly as before).
    /// </summary>
    private XWindow? PlanXSpells(PlayerView view, PlayerViewEntry self, IReadOnlyList<LegalAction> readyOffers,
        Dictionary<CardInstanceId, CardView> cards, IReadOnlyDictionary<CardInstanceId, CardDefinition> definitions,
        Func<CardView, bool> goal)
    {
        if (!PlansX) return null;
        var own = view.Zones.Where(zone => zone.Zone.Owner == view.Viewer && zone.Zone.Kind is ZoneKind.Hand or ZoneKind.CommandZone)
            .SelectMany(zone => zone.Cards).Where(card => card.Revealed).Select(card => card.Id).ToHashSet();
        var xCards = own.Where(id => cards.TryGetValue(id, out var card) && !card.Types.Contains(MagicCardTypes.Land)
                && definitions.TryGetValue(id, out var definition) && XSymbolCount(definition) > 0
                && MagicPrintedManaCost.IsSupported(definition))
            .OrderBy(id => id.Value).ToList();
        if (xCards.Count == 0) return null;

        // What this seat can still make this step: its pool plus the best offered production of each untapped source.
        var untapped = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield).SelectMany(zone => zone.Cards)
            .Where(card => card.Revealed && !card.IsTapped).Select(card => card.Id).ToHashSet();
        var sources = readyOffers.Where(offer => offer.Action is ActivateAbilityAction activation && activation.Player == view.Viewer
                && untapped.Contains(activation.Card) && offer.ResourceGain is { Count: > 0 }
                && offer.ResourceGain.All(pair => pair.Value > 0 && XSpendableTypes.Contains(pair.Key)))
            .GroupBy(offer => ((ActivateAbilityAction)offer.Action).Card)
            .Select(group => group.Select(offer => offer.ResourceGain!).ToArray()).ToArray();
        var pools = (self.PrivatePools ?? []).Where(pool => XSpendableTypes.Contains(pool.Key)).ToArray();
        long poolTotal = pools.Sum(pool => (long)Math.Max(0, pool.Amount));
        long capacity = poolTotal + sources.Sum(source => (long)source.Max(gain => gain.Values.Sum()));
        long Capacity(IReadOnlyList<string> colours) =>
            pools.Where(pool => colours.Contains(pool.Key)).Sum(pool => (long)Math.Max(0, pool.Amount))
            + sources.Sum(source => (long)source.Max(gain => gain.Where(pair => colours.Contains(pair.Key)).Sum(pair => pair.Value)));

        var units = HardUnits(view);
        var window = new XWindow(new Dictionary<CardInstanceId, CardView>(cards), readyOffers.ToList(), [], []);
        // Whether mana has another use this step: another own spell that may be paid for now.
        bool OtherUse(CardInstanceId self) => own.Any(id => id != self && cards.TryGetValue(id, out var card)
            && !card.Types.Contains(MagicCardTypes.Land) && (card.ResourceCost is not null || xCards.Contains(id)) && goal(card));

        foreach (var id in xCards)
        {
            var card = cards[id];
            var definition = definitions[id];
            var xOffers = window.Offers.Where(offer => offer.Action is PlayCardAction play && play.Card == id
                && play.ChosenCostCards.Count == 0 && OfferedX(play) is not null).ToArray();
            if (!goal(card))
            {
                // Not a goal in this window (a sorcery outside the own main phase, a useless target): no X cast either.
                Hold(window, id, xOffers);
                continue;
            }
            MagicMana.ManaCost printed;
            try { printed = _planningPool.GetManaCost(definition); }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException) { Hold(window, id, xOffers); continue; }
            if (printed.Colors.Any(colour => !PlanningManaTypes.Contains(colour))) { Hold(window, id, xOffers); continue; }
            var symbols = XSymbolCount(definition);
            var specific = printed.Colors.GroupBy(colour => colour.ResourceKey()).ToDictionary(group => group.Key, group => group.Count());
            long fixedTotal = printed.Value + printed.Colors.Count;
            var xMax = (capacity - fixedTotal) / symbols;
            var spendOnly = SpendOnlyXColours(definition);
            if (spendOnly is not null)
                xMax = Math.Min(xMax, (Capacity(spendOnly) - spendOnly.Sum(colour => (long)specific.GetValueOrDefault(colour))) / symbols);
            xMax = Math.Min(xMax, 62);

            // The target and the X the card is worth; null holds it.
            (string? Targets, int X, int Least)? choice = IsXDamageRecipe(definition)
                ? ChooseXDamage(view, units, cards, (int)Math.Max(0, xMax), OtherUse(id))
                : xMax >= 1 ? (null, (int)xMax, 1) : null;
            if (choice is not { } chosen) { Hold(window, id, xOffers); continue; }

            // The largest X this seat can actually fund (colours of the fixed part included), down to the least useful one.
            int? funded = null;
            var tries = Enumerable.Range(0, XFundingTries).Select(step => chosen.X - step).Append(chosen.Least)
                .Where(x => x >= chosen.Least && x <= chosen.X).Distinct();
            foreach (var x in tries)
            {
                var priced = Priced(card, printed, specific, symbols, x, spendOnly);
                if (xOffers.Any(offer => OfferedX(offer.Action) == x
                        && (chosen.Targets is null || OfferTargets((PlayCardAction)offer.Action) == chosen.Targets)))
                {
                    funded = x;
                    break;
                }
                var probeCards = new Dictionary<CardInstanceId, CardView>(window.Cards) { [id] = priced };
                var probeOffers = window.Offers.Where(offer => !(offer.Action is PlayCardAction play
                    && (play.Card == id || probeCards.TryGetValue(play.Card, out var other) && other.Types.Contains(MagicCardTypes.Land)))).ToArray();
                if (ObservedResourceFundingPolicy.ChooseBotOrdinary(ReducedView(view, probeCards, probeOffers),
                        candidate => candidate.Id == id) is not null)
                {
                    funded = x;
                    break;
                }
            }
            if (funded is not { } fundedX) { Hold(window, id, xOffers); continue; }

            window.Cards[id] = Priced(card, printed, specific, symbols, fundedX, spendOnly);
            window.Planned.Add(id);
            var keep = xOffers.FirstOrDefault(offer => OfferedX(offer.Action) == fundedX
                && (chosen.Targets is null || OfferTargets((PlayCardAction)offer.Action) == chosen.Targets));
            Withdraw(window, xOffers.Where(offer => !ReferenceEquals(offer, keep)));
        }
        return window;
    }

    private static void Hold(XWindow window, CardInstanceId id, IEnumerable<LegalAction> xOffers)
    {
        window.Held.Add(id);
        Withdraw(window, xOffers);
    }

    private static void Withdraw(XWindow window, IEnumerable<LegalAction> offers)
    {
        var gone = offers.ToHashSet(ReferenceEqualityComparer.Instance);
        if (gone.Count > 0) window.Offers.RemoveAll(offer => gone.Contains(offer));
    }

    /// <summary>The card as the planner should price it: the fixed part plus X for every {X}.</summary>
    private static CardView Priced(CardView card, MagicMana.ManaCost printed, IReadOnlyDictionary<string, int> specific,
        int symbols, int x, IReadOnlyList<string>? spendOnly)
    {
        var amounts = new Dictionary<string, int>(specific);
        var generic = printed.Value;
        if (spendOnly is [var colour]) amounts[colour] = amounts.GetValueOrDefault(colour) + x * symbols;
        else generic += x * symbols;
        return card with { ResourceCost = new ResourceFundingCost(generic, new ReadOnlyDictionary<string, int>(amounts), XSpendableTypes) };
    }

    /// <summary>
    /// An X damage spell: a kill first (an opponent, then the most valuable opposing creature), else the face of the
    /// weakest opponent for at least <see cref="XFaceDamageFloor"/>; null holds the card.
    /// </summary>
    /// <remarks>
    /// Hard and Ultra pay exactly the kill when other spells in hand can use the rest; the lower levels put everything
    /// they have into it. Only single-target offers are considered; a target the seat controls never is.
    /// </remarks>
    private (string? Targets, int X, int Least)? ChooseXDamage(PlayerView view, IReadOnlyDictionary<CardInstanceId, HardUnit> units,
        IReadOnlyDictionary<CardInstanceId, CardView> cards, int xMax, bool manaHasOtherUse)
    {
        if (xMax < 1) return null;
        // The targets come from the view, not from the offers: before the pool holds X, X = 0 may not be offered at all.
        // The keys are those of a single-target offer (OfferTargets), so the cast is matched once it is offered.
        var targets = view.Players.Where(player => IsObservedOpponent(view, player.Id))
            .Select(player => (Key: "|p" + player.Id.Value + "|", Player: player.Id, Card: default(CardInstanceId), IsPlayer: true))
            .Concat(units.Values.Where(unit => cards.TryGetValue(unit.Id, out var card)
                    && !HardHas(card, MagicKeywords.Shroud) && !HardHas(card, MagicKeywords.Hexproof))
                .Select(unit => (Key: "c" + unit.Id.Value + "||", Player: default(PlayerId), Card: unit.Id, IsPlayer: false)))
            .ToArray();
        int Sized(int need) => PlaysHard && manaHasOtherUse ? need : xMax;

        var players = targets.Where(entry => entry.IsPlayer && IsObservedOpponent(view, entry.Player))
            .Select(entry => (entry.Key, Life: view.Players.First(player => player.Id == entry.Player).Life))
            .Where(entry => entry.Life > 0).OrderBy(entry => entry.Life).ThenBy(entry => entry.Key, StringComparer.Ordinal).ToArray();
        if (players.FirstOrDefault(entry => entry.Life <= xMax) is { Key: not null } kill)
            return (kill.Key, Sized(kill.Life), kill.Life);

        var creatures = targets.Where(entry => !entry.IsPlayer && units.TryGetValue(entry.Card, out var unit)
                && unit.Controller != view.Viewer && IsObservedOpponent(view, unit.Controller) && unit.Lethal <= xMax)
            .Select(entry => (entry.Key, Unit: units[entry.Card]))
            .OrderByDescending(entry => entry.Unit.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal).ToArray();
        if (creatures.Length > 0 && (PlaysHard ? creatures[0].Unit.Value >= 2.5 || players.Length == 0 || xMax < XFaceDamageFloor : true))
            return (creatures[0].Key, Sized(creatures[0].Unit.Lethal), creatures[0].Unit.Lethal);

        if (players.Length > 0 && xMax >= XFaceDamageFloor) return (players[0].Key, xMax, XFaceDamageFloor);
        return creatures.Length > 0 ? (creatures[0].Key, Sized(creatures[0].Unit.Lethal), creatures[0].Unit.Lethal) : null;
    }

    /// <summary>
    /// The full-state entry point (<see cref="Decide"/>): an X cast is taken only for X of at least one and only at the
    /// largest X offered for the same card and targets. Its funding asks for X = 1 at least (BestAvailableMove); the
    /// finer choice lives in the view policy above, which every driver of this bot uses.
    /// </summary>
    private bool ConsiderXOffer(MatchState state, GameAction action, IReadOnlyList<LegalAction> legalActions)
    {
        if (IsAskedXOffer(action)) return false;
        if (!PlansX || action is not PlayCardAction play || play.ChosenCostCards.Count != 0 || OfferedX(play) is not { } x) return true;
        if (x < 1) return false;
        var targets = OfferTargets(play);
        return !legalActions.Any(offer => offer.Action is PlayCardAction other && other.Card == play.Card
            && other.ChosenCostCards.Count == 0 && OfferedX(other) > x && OfferTargets(other) == targets);
    }
}
