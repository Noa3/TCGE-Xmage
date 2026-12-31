// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The schemes of the second scheme round (CR 314, 701.32, 701.33, 904): their programs, the static abilities of the
/// face-up ongoing schemes among them, and the conditions their triggered abilities print.
/// </summary>
/// <remarks>
/// <para>
/// Which schemes run is <see cref="ArchenemySchemes"/>'s list. Every program quotes the Oracle text it runs and the
/// rulings that decide it; a question is asked of the player the text names, in APNAP order where several choose
/// (CR 101.4), and its state rides in the question's step like the first round's programs, so a snapshot taken while
/// it is open restores it.
/// </para>
/// <para>
/// Groups move as one event: a group destroyed together goes through <see cref="IEffectRuntime.DestroyPermanentsTogether"/>
/// inside the module's simultaneous-departure batch (CR 701.8a, 603.10a), and the cards that reach one graveyard together
/// may be arranged by their owner (CR 404.3) through the module's graveyard-order question.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    private const string RunningIsUselessName = "Running Is Useless";
    private const string BeholdThePowerOfDestructionName = "Behold the Power of Destruction";
    private const string FearMyAuthorityName = "Fear My Authority";
    private const string TheVerySoilShallShakeName = "The Very Soil Shall Shake";
    private const string MyTendrilsRunDeepName = "My Tendrils Run Deep";
    private const string BeholdMyGrandeurName = "Behold My Grandeur";

    // The instruction carries the slug; the programs read the printed name.
    private static readonly Lazy<IReadOnlyDictionary<string, string>> SchemeNamesBySlug = new(() =>
        SchemeCatalogue.All.ToDictionary(card => ArchenemySchemes.Slug(card.Name), card => card.Name, StringComparer.Ordinal));

    /// <summary>Runs one program of this file: true while it waits for an answer, null when the instruction is not one of them.</summary>
    private bool? ContinueAddedScheme(EffectContext ctx, SchemeInstruction instruction, string step,
        (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        if (!SchemeNamesBySlug.Value.TryGetValue(instruction.Scheme, out var name)) return null;
        return (name, instruction.Part) switch
        {
            (BeholdThePowerOfDestructionName, SchemePart.Motion) => BeholdThePowerOfDestruction(ctx),
            (RunningIsUselessName, SchemePart.Motion) => RunningIsUseless(ctx, step, answer),
            ("Every Dream a Nightmare", SchemePart.Motion) => EveryDreamANightmare(ctx, step, answer),
            ("Every Hope Shall Vanish", SchemePart.Motion) => EveryHopeShallVanish(ctx, step, answer),
            ("Your Nightmares Are Delicious", SchemePart.Motion) => YourNightmaresAreDelicious(ctx, step, answer),
            ("You Are Unworthy of Mercy", SchemePart.Motion) => YouAreUnworthyOfMercy(ctx, step, answer),
            ("My Wealth Will Bury You", SchemePart.Motion) => MyWealthWillBuryYou(ctx),
            ("Rot Like the Scum You Are", SchemePart.Motion) => RotLikeTheScumYouAre(ctx),
            ("My Followers Ascend", SchemePart.Motion) => MyFollowersAscend(ctx, answer),
            ("There Is No Refuge", SchemePart.Motion) => ThereIsNoRefuge(ctx),
            ("Realms Befitting My Majesty", SchemePart.Motion) => RealmsBefittingMyMajesty(ctx, answer),
            ("Perhaps You've Met My Cohort", SchemePart.Motion) => PerhapsYouveMetMyCohort(ctx, answer),
            ("I Call on the Ancient Magics", SchemePart.Motion) => ICallOnTheAncientMagics(ctx, step, answer),
            ("A Reckoning Approaches", SchemePart.Motion) => AReckoningApproaches(ctx, step, answer),
            ("Dance, Pathetic Marionette", SchemePart.Motion) => DancePatheticMarionette(ctx, step, answer),
            ("Drench the Soil in Their Blood", SchemePart.Motion) => DrenchTheSoilInTheirBlood(ctx),
            (BeholdMyGrandeurName, SchemePart.Motion) => BeholdMyGrandeurMana(ctx),
            (BeholdMyGrandeurName, SchemePart.SecondMotion) => BeholdMyGrandeurSearch(ctx, step, answer),
            (TheVerySoilShallShakeName, SchemePart.CreatureYouControlDies) => AbandonThisScheme(ctx),
            (FearMyAuthorityName, SchemePart.YourUpkeep) => FearMyAuthority(ctx, step, answer),
            (MyTendrilsRunDeepName, SchemePart.YourEndStep) => MyTendrilsRunDeep(ctx),
            ("Tooth, Claw, and Tail", SchemePart.Motion) => DestroySchemeTargets(ctx, "Tooth, Claw, and Tail"),
            ("All Shall Smolder in My Wake", SchemePart.Motion) => DestroySchemeTargets(ctx, "All Shall Smolder in My Wake"),
            ("Into the Earthen Maw", SchemePart.Motion) => IntoTheEarthenMaw(ctx),
            ("Kneel Before My Legions", SchemePart.Motion) => KneelBeforeMyLegions(ctx),
            ("Introductions Are in Order", SchemePart.Motion) => IntroductionsAreInOrder(ctx, step, answer),
            ("All in Good Time", SchemePart.Motion) => ScheduleSchemeExtraTurn(ctx, ExtraTurnWithoutSchemes),
            ("Time Bends to My Will", SchemePart.Motion) => ScheduleSchemeExtraTurn(ctx, ExtraTurnWithoutUntapStep),
            ("Delight in the Hunt", SchemePart.Motion) => DelightInTheHunt(ctx),
            ("Nature Demands an Offering", SchemePart.Motion) => NatureDemandsAnOffering(ctx, step, answer),
            ("Your Plans Mean Nothing", SchemePart.Motion) => YourPlansMeanNothing(ctx),
            _ => null,
        };
    }

    // ------------------------------------------------------------------------------------- trigger conditions

    /// <summary>
    /// An intervening "if" a scheme's triggered ability prints (CR 603.4): checked as the ability triggers, and again by its
    /// program as it resolves.
    /// </summary>
    private static bool SchemeTriggerConditionHolds(MatchState state, string scheme, SchemePart part, PlayerId controller) =>
        (scheme, part) switch
        {
            // "When you set this scheme in motion, if you control six or more lands, ..."
            (BeholdMyGrandeurName, SchemePart.SecondMotion) => LandsControlledBy(state, controller) >= 6,
            // "At the beginning of your end step, if you control six or more lands, ..."
            (MyTendrilsRunDeepName, SchemePart.YourEndStep) => LandsControlledBy(state, controller) >= 6,
            _ => true,
        };

    /// <summary>The "at the beginning of your upkeep" abilities of the active player's face-up schemes (CR 904.8).</summary>
    private void CollectSchemeUpkeepTriggers(MatchState state, IEffectRuntime runtime)
    {
        foreach (var owner in state.ActivePlayers)
        {
            if (!IsArchenemy(state, owner) || state.Player(owner).HasLost) continue;
            foreach (var scheme in FaceUpSchemesOf(state, owner).ToArray())
                if (ArchenemySchemes.AbilityOf(state.Cards.GetDefinition(scheme.Id), SchemePart.YourUpkeep) is { } upkeep)
                    QueueSchemeTrigger(state, runtime, upkeep, scheme.Id, owner, "the beginning of your upkeep");
        }
    }

    /// <summary>
    /// "When a creature you control dies, ..." of a face-up scheme (The Very Soil Shall Shake), at the dying creature's
    /// graveyard arrival: "you control" is the controller the creature had as it left (CR 603.10a).
    /// </summary>
    private void CollectSchemeCreatureDeath(MatchState state, CardInstanceId card, IEffectRuntime runtime)
    {
        if (!IsArchenemyGame || !_movingDeaths.TryGetValue(card, out var death) || !death.WasCreature
            || !IsArchenemy(state, death.Controller)) return;
        foreach (var scheme in FaceUpSchemesOf(state, death.Controller).ToArray())
            if (ArchenemySchemes.AbilityOf(state.Cards.GetDefinition(scheme.Id), SchemePart.CreatureYouControlDies) is { } dies)
                QueueSchemeTrigger(state, runtime, dies, scheme.Id, scheme.Owner, "a creature you control died");
    }

    // ------------------------------------------------------------------------------------- static abilities of face-up schemes

    /// <summary>The face-up schemes in one player's command zone, oldest first (CR 314.2, 904.8).</summary>
    private static IEnumerable<CardInstance> FaceUpSchemesOf(MatchState state, PlayerId owner)
    {
        if (!state.TryGetZone(ZoneId.Of(ZoneKind.CommandZone, owner), out var zone)) yield break;
        foreach (var id in zone.Order.OrderBy(id => id.Value))
            if (state.Cards.TryGet(id) is { } card && ArchenemySchemes.IsSchemeDefinitionId(card.DefinitionId))
                yield return card;
    }

    /// <summary>Whether any seat is an archenemy: every static reader below answers nothing in any other game.</summary>
    private static bool HasArchenemy(MatchState state)
    {
        foreach (var player in state.Players)
            if (player.Resources[MagicArchenemy.ArchenemyResource] == 1) return true;
        return false;
    }

    private static IEnumerable<string> FaceUpSchemeNamesOf(MatchState state, PlayerId owner) =>
        FaceUpSchemesOf(state, owner).Select(card => state.Cards.GetDefinition(card.Id).Name);

    /// <summary>
    /// "Creatures you control get +2/+2 ..." (The Very Soil Shall Shake, Fear My Authority): a face-up scheme's static
    /// ability (CR 314.4) in the same layer as the other additive bonuses (CR 613.4c).
    /// </summary>
    internal static int SchemeStatBonus(MatchState state, CardInstanceId creature, bool toughness)
    {
        if (!HasArchenemy(state) || state.Cards.TryGet(creature) is not { Zone.Kind: ZoneKind.Battlefield } card
            || !IsArchenemy(state, card.Controller) || !HasCurrentType(state, creature, MagicCardTypes.Creature)) return 0;
        var bonus = 0;
        foreach (var name in FaceUpSchemeNamesOf(state, card.Controller))
            if (name is TheVerySoilShallShakeName or FearMyAuthorityName) bonus += 2;
        return bonus;
    }

    /// <summary>"... and have trample" (The Very Soil Shall Shake), "... and have fear" (Fear My Authority).</summary>
    internal static IEnumerable<string> SchemeKeywordsFor(MatchState state, CardInstance recipient)
    {
        if (!HasArchenemy(state) || recipient.Zone.Kind != ZoneKind.Battlefield || !IsArchenemy(state, recipient.Controller)
            || !HasCurrentType(state, recipient.Id, MagicCardTypes.Creature)) yield break;
        foreach (var name in FaceUpSchemeNamesOf(state, recipient.Controller))
        {
            if (name == TheVerySoilShallShakeName) yield return MagicKeywords.Trample;
            if (name == FearMyAuthorityName) yield return MagicKeywords.Fear;
        }
    }

    internal static bool SchemeGrantsKeyword(MatchState state, CardInstance recipient, string keyword) =>
        SchemeKeywordsFor(state, recipient).Contains(keyword, StringComparer.OrdinalIgnoreCase);

    /// <summary>"You may play an additional land on each of your turns." (My Tendrils Run Deep; cumulative, ruling 2024-09-20.)</summary>
    private static long OngoingSchemeLandPlays(MatchState state, PlayerId player) =>
        !HasArchenemy(state) || !IsArchenemy(state, player) || !state.IsActivePlayer(player) ? 0
            : FaceUpSchemeNamesOf(state, player).Count(name => name == MyTendrilsRunDeepName);

    // ------------------------------------------------------------------------------------- shared steps

    private static string CardLabel(MatchState state, CardInstance card) =>
        card.IsFaceDown && card.Zone.Kind == ZoneKind.Battlefield ? "Face-down creature" : state.Cards.GetDefinition(card.Id).Name;

    private static DecisionOption[] CardOptions(MatchState state, IEnumerable<CardInstanceId> cards) =>
        cards.Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture), CardLabel(state, state.Cards.Get(id)), id)).ToArray();

    /// <summary>Cards from a hidden pile as options in name order, so the list never tells the pile's order.</summary>
    private static DecisionOption[] HiddenPileOptions(MatchState state, IEnumerable<CardInstanceId> cards) =>
        CardOptions(state, cards.OrderBy(id => state.Cards.GetDefinition(id).Name, StringComparer.Ordinal).ThenBy(id => id.Value));

    private static CardInstanceId[] AsCards(IEnumerable<long> ids) => ids.Select(id => new CardInstanceId(id)).ToArray();

    private static string JoinedNames(MatchState state, IEnumerable<CardInstanceId> cards) =>
        string.Join(", ", cards.Select(id => state.Cards.GetDefinition(id).Name));

    private static Dictionary<PlayerId, HashSet<CardInstanceId>> GraveyardContents(MatchState state) =>
        state.Players.ToDictionary(player => player.Id, player =>
            state.TryGetZone(ZoneId.Of(ZoneKind.Graveyard, player.Id), out var zone) ? zone.Order.ToHashSet() : new HashSet<CardInstanceId>());

    /// <summary>CR 404.3: the owner may arrange the cards one event put into their graveyard together (asked before priority).</summary>
    private void RecordSchemeGraveyardArrivals(MatchState state, IEnumerable<(CardInstanceId Id, PlayerId Owner)> cards) =>
        RecordGraveyardArrivals(state, cards.Where(card => !_graveyardOrders.ContainsKey(card.Owner)).ToArray());

    /// <summary>The cards that reached a graveyard since <paramref name="before"/>: one event's arrivals (CR 404.3).</summary>
    private void RecordNewGraveyardArrivals(MatchState state, Dictionary<PlayerId, HashSet<CardInstanceId>> before) =>
        RecordSchemeGraveyardArrivals(state, before.SelectMany(pair =>
            state.TryGetZone(ZoneId.Of(ZoneKind.Graveyard, pair.Key), out var zone)
                ? zone.Order.Where(id => !pair.Value.Contains(id)).Select(id => (id, pair.Key))
                : []));

    /// <summary>
    /// Destroys a group as one event (CR 701.8a): the runtime's group destruction inside the module's simultaneous-departure
    /// batch, so every death watcher, Soul Net and leaves-the-battlefield look-back sees the whole group die together
    /// (CR 603.10a); then each owner may arrange the cards that reached their graveyard (CR 404.3).
    /// </summary>
    private void DestroySchemeGroup(EffectContext ctx, IReadOnlyCollection<CardInstanceId> ids, string source)
    {
        var state = ctx.State;
        var group = ids.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).Distinct().ToArray();
        if (group.Length == 0) return;
        var owners = group.Select(id => (id, state.Cards.Get(id).Owner)).ToArray();
        WithSweepDepartureSources(state, () => WithDeathObservationBatch(state, () =>
        {
            using (BeginEggLandBatch(state)) ctx.Runtime.DestroyPermanentsTogether(group, source);
        }));
        RecordSchemeGraveyardArrivals(state, owners);
    }

    /// <summary>
    /// Each listed player, in order (CR 101.4), chooses cards from their own hand: <paramref name="count"/> of them, or every card
    /// when they hold no more. The choices so far ride in the step; the result is every chosen card once all have chosen, or null
    /// while a player is being asked.
    /// </summary>
    private static List<long>? HandChoices(EffectContext ctx, string tag, IReadOnlyList<PlayerId> players, Func<PlayerId, int> count,
        Func<int, string> prompt, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var chosen = new List<long>();
        var start = 0;
        if (answer is { } a)
        {
            var round = Round.Parse(step);
            chosen = round.Chosen;
            chosen.AddRange(Chosen(a.Request, a.Answer));
            start = players.ToList().IndexOf(round.Last) + 1;
        }
        for (var index = start; index < players.Count; index++)
        {
            var player = players[index];
            if (ctx.State.Player(player).HasLost) continue;
            var hand = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray();
            var n = Math.Min(count(player), hand.Length);
            if (n <= 0) continue;
            if (hand.Length <= n)
            {
                chosen.AddRange(hand.Select(id => id.Value));
                continue;
            }
            AskScheme(ctx, player, DecisionKind.ChooseCard, prompt(n), CardOptions(ctx.State, hand), n, n,
                new Round(tag, player, chosen, string.Empty).Encode());
            return null;
        }
        return chosen;
    }

    private static CardInstanceId[] StillInHand(MatchState state, IEnumerable<long> ids) =>
        AsCards(ids).Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand }).ToArray();

    // ------------------------------------------------------------------------------------- programs

    /// <summary>"When you set this scheme in motion, destroy all nonland permanents target opponent controls."</summary>
    private bool BeholdThePowerOfDestruction(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } target) return false;
        var state = ctx.State;
        var victims = state.Battlefields.Where(card => card.Controller == target.Id && !Land(state, card))
            .OrderBy(card => card.Id.Value).Select(card => card.Id).ToArray();
        DestroySchemeGroup(ctx, victims, BeholdThePowerOfDestructionName);
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, choose any number of creatures with different mana values. Destroy those
    /// creatures." Ruling (2024-09-20): the creatures are chosen as the ability resolves. The archenemy picks them one at a
    /// time, each pick offering only creatures whose mana value no earlier pick has, and an empty pick ends the choice.
    /// </summary>
    private bool RunningIsUseless(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        var chosen = answer is null ? new List<long>() : ParseIds(step[(step.IndexOf('|') + 1)..]);
        if (answer is { } a)
        {
            var pick = Chosen(a.Request, a.Answer).ToArray();
            if (pick.Length == 0)
            {
                DestroySchemeGroup(ctx, AsCards(chosen), RunningIsUselessName);
                return false;
            }
            chosen.Add(pick[0]);
        }
        var values = chosen.Select(id => MagicPermanentManaValue.Of(state, state.Cards.Get(new CardInstanceId(id)))).ToHashSet();
        var candidates = state.Battlefields.Where(card => Creature(state, card) && !chosen.Contains(card.Id.Value)
            && !values.Contains(MagicPermanentManaValue.Of(state, card))).OrderBy(card => card.Id.Value).Select(card => card.Id).ToArray();
        if (candidates.Length == 0)
        {
            DestroySchemeGroup(ctx, AsCards(chosen), RunningIsUselessName);
            return false;
        }
        AskScheme(ctx, ctx.Controller, DecisionKind.ChooseCard,
            chosen.Count == 0
                ? "Choose a creature to destroy, or choose none."
                : "Choose another creature with a different mana value to destroy, or choose none.",
            CardOptions(state, candidates), 0, 1, "running|" + Ids(chosen));
        return true;
    }

    /// <summary>
    /// "When you set this scheme in motion, each opponent discards a card. You draw a card for each land card discarded this
    /// way." Ruling (2017-06-13): in turn order each opponent chooses a card without revealing it, then all are discarded together.
    /// </summary>
    private bool EveryDreamANightmare(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        if (HandChoices(ctx, "dream", OpponentsInApnapOrder(ctx), _ => 1, _ => "Choose a card to discard.", step, answer) is not { } chosen)
            return true;
        var state = ctx.State;
        var cards = StillInHand(state, chosen);
        var lands = cards.Count(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land));
        if (cards.Length > 0) ctx.Runtime.DiscardCardsTogether(cards);
        if (lands > 0) ctx.Runtime.DrawCard(ctx.Controller, lands);
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, each opponent reveals their hand. Choose a nonland card from each of those hands.
    /// Those players discard those cards." Ruling (2010-06-15): you choose a nonland card in each opponent's hand (if they have
    /// any), then all the chosen cards are discarded at the same time.
    /// </summary>
    private bool EveryHopeShallVanish(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        var opponents = OpponentsInApnapOrder(ctx);
        var chosen = new List<long>();
        var start = 0;
        if (answer is { } a)
        {
            var round = Round.Parse(step);
            chosen = round.Chosen;
            chosen.AddRange(Chosen(a.Request, a.Answer));
            start = opponents.ToList().IndexOf(round.Last) + 1;
        }
        else
            foreach (var opponent in opponents)
            {
                var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, opponent)).Order;
                var who = state.Player(opponent).DisplayName;
                if (hand.Count == 0) ctx.Runtime.Log($"{who} reveals an empty hand.");
                else ctx.Runtime.Log($"{who} reveals {JoinedNames(state, hand)}.");
            }
        for (var index = start; index < opponents.Length; index++)
        {
            var opponent = opponents[index];
            var nonland = state.Zone(ZoneId.Of(ZoneKind.Hand, opponent)).Order
                .Where(id => !state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land)).ToArray();
            if (nonland.Length == 0) continue;
            if (nonland.Length == 1)
            {
                chosen.Add(nonland[0].Value);
                continue;
            }
            AskScheme(ctx, ctx.Controller, DecisionKind.ChooseCard,
                $"Choose a nonland card from {state.Player(opponent).DisplayName}'s hand for that player to discard.",
                CardOptions(state, nonland), 1, 1, new Round("hope", opponent, chosen, string.Empty).Encode());
            return true;
        }
        var cards = StillInHand(state, chosen);
        if (cards.Length > 0) ctx.Runtime.DiscardCardsTogether(cards);
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, each opponent who has more than five cards in hand discards cards equal to the
    /// difference. Then if fewer than three cards were discarded this way, you draw three cards."
    /// </summary>
    private bool YourNightmaresAreDelicious(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        int Excess(PlayerId player) => Math.Max(0, state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Count - 5);
        if (HandChoices(ctx, "nightmares", OpponentsInApnapOrder(ctx), Excess,
                n => n == 1 ? "Choose a card to discard." : $"Choose {n} cards to discard.", step, answer) is not { } chosen)
            return true;
        var before = GraveyardContents(state);
        var cards = StillInHand(state, chosen);
        if (cards.Length > 0) ctx.Runtime.DiscardCardsTogether(cards);
        RecordNewGraveyardArrivals(state, before);
        if (cards.Length < 3) ctx.Runtime.DrawCard(ctx.Controller, 3);
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, each opponent sacrifices a nonland permanent of their choice. If you control six or
    /// more lands, each opponent sacrifices three nonland permanents of their choice instead." Ruling (2024-09-20): the opponents
    /// choose in turn order, then everything chosen is sacrificed together. The lands are counted once, as the ability resolves.
    /// </summary>
    private bool YouAreUnworthyOfMercy(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        var resume = answer is { } a ? (Round.Parse(step), a.Request, a.Answer) : ((Round, DecisionRequest, DecisionAnswer)?)null;
        var three = resume is { } back ? back.Item1.Tag == "mercy3" : LandsControlledBy(state, ctx.Controller) >= 6;
        var before = GraveyardContents(state);
        var asked = three
            ? Edict(ctx, "mercy3", OpponentsInApnapOrder(ctx), 3, NonlandPermanent, "Sacrifice three nonland permanents.", resume)
            : Edict(ctx, "mercy1", OpponentsInApnapOrder(ctx), 1, NonlandPermanent, "Sacrifice a nonland permanent.", resume);
        if (!asked) RecordNewGraveyardArrivals(state, before);
        return asked;
    }

    private static bool NonlandPermanent(MatchState state, CardInstance card) => !Land(state, card);

    /// <summary>
    /// "When you set this scheme in motion, create a number of Treasure tokens equal to the number of artifacts and enchantments
    /// your opponents control. If they control fewer than four artifacts and enchantments, create four Treasure tokens instead."
    /// </summary>
    private bool MyWealthWillBuryYou(EffectContext ctx)
    {
        var state = ctx.State;
        var opponents = ctx.Runtime.OpponentsOf(ctx.Controller);
        var count = state.Battlefields.Count(card => opponents.Contains(card.Controller)
            && (HasCurrentType(state, card.Id, MagicCardTypes.Artifact) || HasCurrentType(state, card.Id, MagicCardTypes.Enchantment)));
        CreateSchemeTokens(ctx, ArchenemySchemes.Treasure, Math.Max(4, count));
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, create a 2/2 green Ooze creature token, then put a number of +1/+1 counters on it
    /// equal to the number of lands your opponents control."
    /// </summary>
    private bool RotLikeTheScumYouAre(EffectContext ctx)
    {
        var state = ctx.State;
        var ooze = ctx.Runtime.CreateToken(ArchenemySchemes.Ooze.DefinitionId, ctx.Controller, ZoneId.Battlefield);
        ctx.Log($"Create a {ArchenemySchemes.Ooze.Name} token.");
        var opponents = ctx.Runtime.OpponentsOf(ctx.Controller);
        var lands = state.Battlefields.Count(card => opponents.Contains(card.Controller) && Land(state, card));
        if (lands > 0 && state.Cards.TryGet(ooze.Id) is { Zone.Kind: ZoneKind.Battlefield })
            ctx.Runtime.AddCounter(ooze.Id, MagicCounters.PlusOnePlusOne, lands);
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, put five +1/+1 counters on a creature you control and it gains flying and vigilance
    /// until end of turn. If you control no creatures, instead create a 4/4 colorless Scarecrow artifact creature token with
    /// vigilance." The creature is chosen as the ability resolves (it is not a target).
    /// </summary>
    private bool MyFollowersAscend(EffectContext ctx, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        if (answer is { } a)
        {
            FollowerAscends(ctx, new CardInstanceId(Chosen(a.Request, a.Answer).Single()));
            return false;
        }
        var creatures = state.Battlefields.Where(card => card.Controller == ctx.Controller && Creature(state, card))
            .OrderBy(card => card.Id.Value).Select(card => card.Id).ToArray();
        if (creatures.Length == 0)
        {
            CreateSchemeTokens(ctx, ArchenemySchemes.Scarecrow, 1);
            return false;
        }
        if (creatures.Length == 1)
        {
            FollowerAscends(ctx, creatures[0]);
            return false;
        }
        AskScheme(ctx, ctx.Controller, DecisionKind.ChooseCard, "Choose a creature you control to put five +1/+1 counters on.",
            CardOptions(state, creatures), 1, 1, "ascend");
        return true;
    }

    private static void FollowerAscends(EffectContext ctx, CardInstanceId creature)
    {
        if (ctx.State.Cards.TryGet(creature) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        ctx.Runtime.AddCounter(creature, MagicCounters.PlusOnePlusOne, 5);
        GrantKeywordUntilEndOfTurnEffect.TryGrant(card, MagicKeywords.Flying, ctx.State.TurnNumber);
        GrantKeywordUntilEndOfTurnEffect.TryGrant(card, MagicKeywords.Vigilance, ctx.State.TurnNumber);
        if (card.IsFaceDown) ctx.Log("A face-down creature gains flying and vigilance until end of turn.");
        else ctx.Log($"{ctx.State.Cards.GetDefinition(card.Id).Name} gains flying and vigilance until end of turn.");
    }

    /// <summary>
    /// "When you set this scheme in motion, it deals 3 damage to up to one target creature. Create a 3/3 black Horror creature
    /// token." Rulings (2017-06-13): with no target the Horror is still created; a chosen target that became illegal makes the
    /// whole ability not resolve, which the stack's single-target check does before this program runs (CR 608.2b).
    /// </summary>
    private bool ThereIsNoRefuge(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is { Zone.Kind: ZoneKind.Battlefield } target)
            DealSourceDamageToPermanent(ctx.State, ctx.Runtime, ctx.Resolution.Source, target.Id, 3, "There Is No Refuge");
        CreateSchemeTokens(ctx, ArchenemySchemes.Horror, 1);
        return false;
    }

    // Cards a search puts onto the battlefield tapped, read by ShouldEnterTapped for that one synchronous group move.
    private HashSet<CardInstanceId>? _schemeTappedArrivals;

    private bool SchemeEntersTapped(CardInstanceId id) => _schemeTappedArrivals?.Contains(id) == true;

    /// <summary>
    /// "When you set this scheme in motion, search your library for up to two basic land cards, put them onto the battlefield
    /// tapped, then shuffle."
    /// </summary>
    private bool RealmsBefittingMyMajesty(EffectContext ctx, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        var library = ZoneId.Of(ZoneKind.Library, ctx.Controller);
        if (answer is { } a)
        {
            var lands = AsCards(Chosen(a.Request, a.Answer)).Where(id => state.Cards.Get(id).Zone == library).ToArray();
            if (lands.Length > 0)
            {
                _schemeTappedArrivals = lands.ToHashSet();
                try { ctx.Runtime.MoveCardsToBattlefieldTogether(lands); }
                finally { _schemeTappedArrivals = null; }
            }
            ctx.Runtime.Shuffle(library);
            return false;
        }
        var basics = state.Zone(library).Order.Where(id => MagicBasicLands.Is(state.Cards.GetDefinition(id))).ToArray();
        if (basics.Length == 0)
        {
            ctx.Runtime.Shuffle(library);
            return false;
        }
        AskScheme(ctx, ctx.Controller, DecisionKind.ChooseCard, "Search your library for up to two basic land cards.",
            HiddenPileOptions(state, basics), 0, Math.Min(2, basics.Length), "realms");
        return true;
    }

    /// <summary>
    /// "When you set this scheme in motion, search your library for a planeswalker card, put it onto the battlefield, then
    /// shuffle your library." A search for a card with a stated quality may find nothing (CR 701.23b).
    /// </summary>
    private bool PerhapsYouveMetMyCohort(EffectContext ctx, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        var library = ZoneId.Of(ZoneKind.Library, ctx.Controller);
        if (answer is { } a)
        {
            foreach (var id in AsCards(Chosen(a.Request, a.Answer)).Where(id => state.Cards.Get(id).Zone == library))
                ctx.Runtime.MoveCard(id, ZoneId.Battlefield);
            ctx.Runtime.Shuffle(library);
            return false;
        }
        var walkers = state.Zone(library).Order.Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Planeswalker)).ToArray();
        if (walkers.Length == 0)
        {
            ctx.Runtime.Shuffle(library);
            return false;
        }
        AskScheme(ctx, ctx.Controller, DecisionKind.ChooseCard, "Search your library for a planeswalker card.",
            HiddenPileOptions(state, walkers), 0, 1, "cohort");
        return true;
    }

    /// <summary>
    /// "When you set this scheme in motion, each other player searches their library for a card, reveals it, and puts it into
    /// their hand. Then you search your library for two cards and put them into your hand. Each player shuffles." Rulings
    /// (2010-06-15): the other players find their cards (here in turn order) before you search, and you know what they found;
    /// you don't reveal yours. A search for "a card" finds one whenever the library has one (CR 701.23b).
    /// </summary>
    private bool ICallOnTheAncientMagics(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        var you = ctx.Controller;
        var others = TurnOrderFromActive(state).Where(player => player != you && !state.Player(player).HasLost).ToArray();
        if (answer is { } mine && step == "magics-you")
        {
            foreach (var id in AsCards(Chosen(mine.Request, mine.Answer)).Where(id => state.Cards.Get(id).Zone == ZoneId.Of(ZoneKind.Library, you)))
                ctx.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, you));
            ShuffleEachLibrary(ctx);
            return false;
        }
        var chosen = new List<long>();
        var start = 0;
        if (answer is { } a)
        {
            var round = Round.Parse(step);
            chosen = round.Chosen;
            chosen.AddRange(Chosen(a.Request, a.Answer));
            start = others.ToList().IndexOf(round.Last) + 1;
        }
        for (var index = start; index < others.Length; index++)
        {
            var player = others[index];
            var library = state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.ToArray();
            if (library.Length == 0) continue;
            AskScheme(ctx, player, DecisionKind.ChooseCard, "Search your library for a card to reveal and put into your hand.",
                HiddenPileOptions(state, library), 1, 1, new Round("magics", player, chosen, string.Empty).Encode());
            return true;
        }
        // Every other player found their card: they reveal it and put it into their hand.
        foreach (var id in AsCards(chosen).Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Library }))
        {
            var card = state.Cards.Get(id);
            ctx.Runtime.Log($"{state.Player(card.Owner).DisplayName} reveals {state.Cards.GetDefinition(id).Name}.");
            ctx.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, card.Owner));
        }
        var own = state.Zone(ZoneId.Of(ZoneKind.Library, you)).Order.ToArray();
        if (own.Length == 0 || state.Player(you).HasLost)
        {
            ShuffleEachLibrary(ctx);
            return false;
        }
        var find = Math.Min(2, own.Length);
        AskScheme(ctx, you, DecisionKind.ChooseCard,
            find == 2 ? "Search your library for two cards to put into your hand." : "Search your library for a card to put into your hand.",
            HiddenPileOptions(state, own), find, find, "magics-you");
        return true;
    }

    private static void ShuffleEachLibrary(EffectContext ctx)
    {
        foreach (var player in TurnOrderFromActive(ctx.State).Where(player => !ctx.State.Player(player).HasLost).ToArray())
            if (ctx.State.TryGetZone(ZoneId.Of(ZoneKind.Library, player), out var library))
                ctx.Runtime.Shuffle(library.Id);
    }

    /// <summary>
    /// "When you set this scheme in motion, look at the top six cards of your library. You may put a creature card from among
    /// them onto the battlefield. Put the rest on the bottom of your library in any order."
    /// </summary>
    private bool AReckoningApproaches(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        var you = ctx.Controller;
        var library = ZoneId.Of(ZoneKind.Library, you);
        if (answer is { } ordered && step.StartsWith("reckoning-order|", StringComparison.Ordinal))
        {
            var rest = AsCards(ParseIds(step["reckoning-order|".Length..]));
            var bottom = ordered.Answer.SelectedOptionIds.Select(id => ordered.Request.Options.Single(option => option.Id == id).Card!.Value).ToArray();
            ctx.Runtime.ReorderLibraryPrefix(you, rest, [], bottom);
            return false;
        }
        CardInstanceId[] looked;
        if (answer is { } a)
        {
            looked = AsCards(ParseIds(step["reckoning|".Length..]));
            var creature = AsCards(Chosen(a.Request, a.Answer)).FirstOrDefault(id => state.Cards.Get(id).Zone == library);
            if (creature.IsValid) ctx.Runtime.MoveCard(creature, ZoneId.Battlefield);
        }
        else
        {
            looked = state.Zone(library).Order.Take(6).ToArray();
            if (looked.Length == 0) return false;
            var creatures = looked.Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature)).ToHashSet();
            if (creatures.Count > 0)
            {
                // Every looked-at card is shown; only the creature cards can be chosen.
                AskScheme(ctx, you, DecisionKind.ChooseCard, "You may put a creature card from among the top six cards of your library onto the battlefield.",
                    looked.Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture), state.Cards.GetDefinition(id).Name, id,
                        Enabled: creatures.Contains(id))).ToArray(), 0, 1, "reckoning|" + Ids(looked.Select(id => id.Value)));
                return true;
            }
        }
        var remaining = looked.Where(id => state.Cards.TryGet(id)?.Zone == library).ToArray();
        if (remaining.Length == 0) return false;
        if (remaining.Length == 1)
        {
            ctx.Runtime.ReorderLibraryPrefix(you, remaining, [], remaining);
            return false;
        }
        var order = remaining.Select(card => new DecisionOption(card.Value.ToString(CultureInfo.InvariantCulture), state.Cards.GetDefinition(card).Name, card)).ToArray();
        var question = ctx.Runtime.NewDecisionId();
        ctx.Resolution.SuspendForDecision(question);
        ctx.Runtime.CreateDecision(new DecisionRequest(question, you, DecisionKind.OrderCards,
            "Put these cards on the bottom of your library in any order, top first.", order, order.Length, order.Length,
            SchemeQuestionKey(ctx.Resolution, "reckoning-order|" + Ids(remaining.Select(card => card.Value)))) { RequiresOrdering = true });
        return true;
    }

    /// <summary>
    /// "When you set this scheme in motion, each opponent reveals cards from the top of their library until they reveal a
    /// creature card. Choose one of the revealed creature cards and put it onto the battlefield under your control. Put all
    /// other cards revealed this way into their owners' graveyards." Rulings (2010-06-15): one creature card is put onto the
    /// battlefield; an opponent without a creature card reveals their whole library.
    /// </summary>
    private bool DancePatheticMarionette(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        CardInstanceId[] revealed;
        CardInstanceId chosen;
        if (answer is { } a)
        {
            revealed = AsCards(ParseIds(step["dance|".Length..]));
            chosen = new CardInstanceId(Chosen(a.Request, a.Answer).Single());
        }
        else
        {
            var all = new List<CardInstanceId>();
            foreach (var opponent in OpponentsInApnapOrder(ctx))
            {
                var library = state.Zone(ZoneId.Of(ZoneKind.Library, opponent)).Order;
                var shown = new List<CardInstanceId>();
                foreach (var id in library)
                {
                    shown.Add(id);
                    if (state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature)) break;
                }
                if (shown.Count == 0) continue;
                ctx.Runtime.Log($"{state.Player(opponent).DisplayName} reveals {JoinedNames(state, shown)}.");
                all.AddRange(shown);
            }
            revealed = all.ToArray();
            var creatures = revealed.Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature)).ToArray();
            if (creatures.Length > 1)
            {
                AskScheme(ctx, ctx.Controller, DecisionKind.ChooseCard, "Choose a revealed creature card to put onto the battlefield under your control.",
                    CardOptions(state, creatures), 1, 1, "dance|" + Ids(revealed.Select(id => id.Value)));
                return true;
            }
            chosen = creatures.FirstOrDefault();
        }
        if (chosen.IsValid && state.Cards.TryGet(chosen) is { Zone.Kind: ZoneKind.Library } creature)
        {
            creature.Controller = ctx.Controller;
            ctx.Runtime.MoveCard(chosen, ZoneId.Battlefield);
            if (creature.Zone.Kind != ZoneKind.Battlefield) creature.Controller = creature.Owner;
        }
        var before = GraveyardContents(state);
        foreach (var group in revealed.Where(id => id != chosen && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Library })
                     .GroupBy(id => state.Cards.Get(id).Owner).ToArray())
            ctx.Runtime.MoveLibraryCardsToGraveyardTogether(group.Key, group.ToArray());
        RecordNewGraveyardArrivals(state, before);
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, after this main phase, there is an additional combat phase followed by an
    /// additional main phase. Creatures you control gain vigilance until end of turn." (AdditionalCombat: the turn gets one more
    /// combat phase and main phase; CR 505.1a makes every main phase after the first a postcombat one.)
    /// </summary>
    private static bool DrenchTheSoilInTheirBlood(EffectContext ctx)
    {
        new AdditionalCombatEffect().Resolve(ctx);
        new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.ControlledCreatures, 0, MagicKeywords.Vigilance).Resolve(ctx);
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, add {U}{B}{R}." Ruling (2017-06-13): not a mana ability; it resolves on the stack
    /// and the mana empties as the main phase ends.
    /// </summary>
    private static bool BeholdMyGrandeurMana(EffectContext ctx)
    {
        MagicMana.Add(ctx.State, ctx.Controller, MagicColors.Blue, 1, ctx.Runtime);
        MagicMana.Add(ctx.State, ctx.Controller, MagicColors.Black, 1, ctx.Runtime);
        MagicMana.Add(ctx.State, ctx.Controller, MagicColors.Red, 1, ctx.Runtime);
        ctx.Log($"{ctx.Controller} adds {{U}}{{B}}{{R}}.");
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, if you control six or more lands, you may search your library for a card with mana
    /// value 6 or greater, reveal it, put it into your hand, then shuffle." Ruling (2017-06-13): the lands are counted as the
    /// scheme is set in motion and again as this ability resolves (CR 603.4). Declining the search leaves the library unshuffled.
    /// </summary>
    private bool BeholdMyGrandeurSearch(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        var library = ZoneId.Of(ZoneKind.Library, ctx.Controller);
        if (answer is null)
        {
            if (!SchemeTriggerConditionHolds(state, BeholdMyGrandeurName, SchemePart.SecondMotion, ctx.Controller)) return false;
            AskScheme(ctx, ctx.Controller, DecisionKind.ChooseOne, "Search your library for a card with mana value 6 or greater?",
                [new DecisionOption("search", "Search your library."), new DecisionOption("decline", "Don't search.")], 1, 1, "grandeur-may");
            return true;
        }
        var a = answer.Value;
        if (step == "grandeur-may")
        {
            if (a.Answer.SelectedOptionIds[0] != "search") return false;
            var big = state.Zone(library).Order.Where(id => MagicPermanentManaValue.OfDefinition(state.Cards.GetDefinition(id)) >= 6).ToArray();
            if (big.Length == 0)
            {
                ctx.Runtime.Shuffle(library);
                return false;
            }
            AskScheme(ctx, ctx.Controller, DecisionKind.ChooseCard, "Search your library for a card with mana value 6 or greater.",
                HiddenPileOptions(state, big), 0, 1, "grandeur-find");
            return true;
        }
        foreach (var id in AsCards(Chosen(a.Request, a.Answer)).Where(id => state.Cards.Get(id).Zone == library))
        {
            ctx.Runtime.Log($"{state.Player(ctx.Controller).DisplayName} reveals {state.Cards.GetDefinition(id).Name}.");
            ctx.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, ctx.Controller));
        }
        ctx.Runtime.Shuffle(library);
        return false;
    }

    /// <summary>"When a creature you control dies, abandon this scheme." (The Very Soil Shall Shake.)</summary>
    private bool AbandonThisScheme(EffectContext ctx)
    {
        AbandonScheme(ctx.State, ctx.Resolution.Source, ctx.Runtime);
        return false;
    }

    /// <summary>
    /// "At the beginning of your upkeep, abandon this scheme unless you discard a card or pay 3 life." A player may pay life
    /// only up to their life total (CR 119.4) and discard only a card they hold.
    /// </summary>
    private bool FearMyAuthority(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        var you = ctx.Controller;
        var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, you)).Order.ToArray();
        if (answer is null)
        {
            AskScheme(ctx, you, DecisionKind.ChooseOne, "Discard a card or pay 3 life, or Fear My Authority is abandoned.",
            [
                new DecisionOption("discard", "Discard a card.", Enabled: hand.Length > 0),
                new DecisionOption("life", "Pay 3 life.", Enabled: state.Player(you).Life >= 3),
                new DecisionOption("abandon", "Abandon Fear My Authority."),
            ], 1, 1, "fear");
            return true;
        }
        var a = answer.Value;
        if (step == "fear-discard")
        {
            var card = StillInHand(state, Chosen(a.Request, a.Answer));
            if (card.Length > 0) ctx.Runtime.DiscardCardsTogether(card);
            return false;
        }
        switch (a.Answer.SelectedOptionIds[0])
        {
            case "discard" when hand.Length == 1:
                ctx.Runtime.DiscardCardsTogether(hand);
                return false;
            case "discard":
                AskScheme(ctx, you, DecisionKind.ChooseCard, "Choose a card to discard.", CardOptions(state, hand), 1, 1, "fear-discard");
                return true;
            case "life":
                ctx.Runtime.LoseLife(you, 3);
                ctx.Runtime.Log($"{state.Player(you).DisplayName} pays 3 life.");
                return false;
            default:
                AbandonScheme(state, ctx.Resolution.Source, ctx.Runtime);
                return false;
        }
    }

    /// <summary>
    /// "At the beginning of your end step, if you control six or more lands, draw two cards, then abandon this scheme."
    /// The intervening "if" is checked again as the ability resolves (CR 603.4).
    /// </summary>
    private bool MyTendrilsRunDeep(EffectContext ctx)
    {
        if (!SchemeTriggerConditionHolds(ctx.State, MyTendrilsRunDeepName, SchemePart.YourEndStep, ctx.Controller)) return false;
        ctx.Runtime.DrawCard(ctx.Controller, 2);
        AbandonScheme(ctx.State, ctx.Resolution.Source, ctx.Runtime);
        return false;
    }

    // ------------------------------------------------------------------------------------- several target words

    /// <summary>Card state that binds the chosen targets of a scheme ability to their target words (see SchemeTargetSlots).</summary>
    private const string SchemeTargetsKind = "magic.scheme.targets";

    /// <summary>
    /// A scheme with several or "up to N" target words asks for none to all of them in one question, never for more than are
    /// offered; a modal scheme asks for one mode.
    /// </summary>
    private static (int Min, int Max) EntryTargetSelections(ICardAbility ability, int offered) =>
        ability.Targets is [SchemeTargetSlots slots] ? slots.Modes.Count > 0 ? (1, 1) : (0, Math.Max(1, Math.Min(slots.Capacity, offered))) : (1, 1);

    /// <summary>Card state that binds the chosen mode of a modal scheme ability to its resolution.</summary>
    private const string SchemeModeKind = "magic.scheme.mode";

    private static int? ParseSchemeModeOption(string id) =>
        id.StartsWith("mode:", StringComparison.Ordinal)
        && int.TryParse(id["mode:".Length..], System.Globalization.NumberStyles.None, CultureInfo.InvariantCulture, out var mode) ? mode : null;

    /// <summary>The selection bounds a saved target question must have: a scheme's several target words, or one target.</summary>
    private static (int Min, int Max) SavedEntryTargetSelections(string? abilityId, IEnumerable<TriggerEngine.Pending> waiting, int offered) =>
        new[] { TargetedEntryPrograms.SchemeTargets, TargetedEntryPrograms.SchemeMode }
            .FirstOrDefault(protocol => abilityId?.StartsWith(protocol.TargetPrefix, StringComparison.Ordinal) == true) is { } scheme
        && waiting.FirstOrDefault(pending => abilityId == scheme.TargetPrefix + pending.Id) is { } bound
            ? EntryTargetSelections(bound.Ability, offered) : (1, 1);

    /// <summary>How many options a saved question offers (0 when its JSON is not an array).</summary>
    private static int SavedOptionCount(string? json)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(json ?? "[]");
            return document.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array ? document.RootElement.GetArrayLength() : 0;
        }
        catch (System.Text.Json.JsonException)
        {
            return 0;
        }
    }

    private static (int Slot, CardInstanceId? Card, PlayerId? Player)? ParseSchemeTargetOption(string id)
    {
        var parts = id.Split(':');
        if (parts is not ["slot", var slot, var kind, var value]
            || !int.TryParse(slot, System.Globalization.NumberStyles.None, CultureInfo.InvariantCulture, out var index)) return null;
        return kind switch
        {
            "target" when long.TryParse(value, System.Globalization.NumberStyles.None, CultureInfo.InvariantCulture, out var card)
                => (index, new CardInstanceId(card), null),
            "player" when int.TryParse(value, System.Globalization.NumberStyles.None, CultureInfo.InvariantCulture, out var player)
                => (index, null, new PlayerId(player)),
            _ => null,
        };
    }

    /// <summary>Whether a permanent is a legal choice for one target word of a scheme ability (CR 115, 702.11, 702.18, 702.16).</summary>
    /// <remarks>Protection from the source's colours is checked when the source is given; placement checks it itself.</remarks>
    private bool SchemeCardTargetLegal(MatchState state, PlayerId controller, CardInstanceId? source, SchemeTargetSlot slot, CardInstanceId id) =>
        slot.Card is { } matches && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && matches(state, id)
        && CanTargetByShroudAndHexproof(state, controller, id, Teams)
        && (source is not { IsValid: true } from || !HasColorProtectedSpellTarget(state, from, [id]));

    private bool SchemePlayerTargetLegal(MatchState state, PlayerId controller, SchemeTargetSlot slot, PlayerId player) =>
        slot.Player is { } spec && spec.GetLegalPlayerTargets(state, controller, Teams).Contains(player);

    /// <summary>One option per target word and legal object or player; no option at all puts the ability on the stack without targets.</summary>
    private DecisionOption[] SchemeTargetOptions(MatchState state, TriggerEngine.Pending pending, SchemeTargetSlots slots)
    {
        // A modal ability: one option per printed mode, its text the label (CR 700.2a).
        if (slots.Modes.Count > 0)
            return slots.Modes.Select((mode, index) => new DecisionOption("mode:" + index.ToString(CultureInfo.InvariantCulture), mode)).ToArray();
        var options = new List<DecisionOption>();
        for (var index = 0; index < slots.Slots.Count; index++)
        {
            var slot = slots.Slots[index];
            var key = "slot:" + index.ToString(CultureInfo.InvariantCulture);
            if (slot.Player is { } players)
                options.AddRange(players.GetLegalPlayerTargets(state, pending.Controller, Teams).Select(player =>
                    new DecisionOption($"{key}:player:{player.Value.ToString(CultureInfo.InvariantCulture)}", state.Player(player).DisplayName,
                        Group: slot.Text)));
            else
                options.AddRange(state.Battlefields.OrderBy(card => card.Id.Value)
                    .Where(card => SchemeCardTargetLegal(state, pending.Controller, pending.Source, slot, card.Id))
                    .Select(card => new DecisionOption($"{key}:target:{card.Id.Value.ToString(CultureInfo.InvariantCulture)}",
                        CardLabel(state, card), card.Id, Group: slot.Text)));
        }
        return options.Count == 0 ? [new DecisionOption(NoTargetOption, "Choose no target")] : options.ToArray();
    }

    /// <summary>Each target word names at most its printed number of objects (CR 115.3); every option is a known one.</summary>
    private static bool SchemeTargetSelectionFits(SchemeTargetSlots slots, DecisionRequest request, DecisionAnswer answer)
    {
        if (slots.Modes.Count > 0)
            return answer.SelectedOptionIds.All(id => ParseSchemeModeOption(id) is { } mode && mode < slots.Modes.Count);
        var counts = new int[slots.Slots.Count];
        foreach (var id in answer.SelectedOptionIds)
        {
            if (id == NoTargetOption) continue;
            if (ParseSchemeTargetOption(id) is not { } parsed || parsed.Slot < 0 || parsed.Slot >= counts.Length) return false;
            if (++counts[parsed.Slot] > slots.Slots[parsed.Slot].Max) return false;
        }
        return true;
    }

    /// <summary>
    /// Puts the ability on the stack with the chosen targets, in target-word order, and binds each card target to its word on the
    /// scheme (the module's single-target lock is not used: one illegal target never stops the others, CR 608.2b).
    /// </summary>
    private void PlaceSchemeTargetedTrigger(MatchState state, IEffectRuntime runtime, TriggerEngine.Pending pending, SchemeTargetSlots slots,
        DecisionRequest request, DecisionAnswer answer)
    {
        if (slots.Modes.Count > 0)
        {
            var mode = ParseSchemeModeOption(answer.SelectedOptionIds[0])!.Value;
            PlaceEntryTrigger(state, runtime, pending, [], []);
            var stacked = state.Stack.Last();
            runtime.Log($"{state.Player(pending.Controller).DisplayName} chooses mode {mode + 1} of {stacked.Resolution.Ability.Name}.");
            if (state.Cards.TryGet(pending.Source) is { } modal)
                modal.TurnBound.Add(new TurnBoundEffect(SchemeModeKind,
                    FormattableString.Invariant($"{stacked.Resolution.Id.Value}|{mode}"), null));
            return;
        }
        var chosen = answer.SelectedOptionIds.Where(id => id != NoTargetOption)
            .OrderBy(id => request.Options.ToList().FindIndex(option => option.Id == id))
            .Select(id => ParseSchemeTargetOption(id)!.Value).ToArray();
        var cards = chosen.Where(pick => pick.Card is not null).ToArray();
        var players = chosen.Where(pick => pick.Player is not null).Select(pick => pick.Player!.Value).ToArray();
        // Every object that leaves a zone after this gets a later incarnation (CR 400.7): the epoch tells the new objects apart.
        var epoch = _auraIncarnationSequence;
        PlaceEntryTrigger(state, runtime, pending, cards.Select(pick => pick.Card!.Value).ToArray(), players);
        var entry = state.Stack.Last();
        _auraTargetLocks.Remove(entry.Resolution.Id);
        if (state.Cards.TryGet(pending.Source) is { } scheme)
            scheme.TurnBound.Add(new TurnBoundEffect(SchemeTargetsKind, FormattableString.Invariant(
                $"{entry.Resolution.Id.Value}|{epoch}|{string.Join(',', cards.Select(pick => pick.Slot))}"), null));
    }

    /// <summary>The placement check of the chosen targets (MagicRules.ValidateTargets): each legal for some target word.</summary>
    private ActionResult ValidateSchemeTargets(MatchState state, SchemeTargetSlots slots, IReadOnlyList<CardInstanceId> targets,
        IReadOnlyList<StackItemId> stackTargets, PlayerId chooser, IReadOnlyList<PlayerId> playerTargets)
    {
        if (stackTargets.Count != 0
            || targets.Count > slots.Slots.Where(slot => slot.Card is not null).Sum(slot => (long)slot.Max)
            || playerTargets.Count > slots.Slots.Where(slot => slot.Player is not null).Sum(slot => (long)slot.Max))
            return ActionResult.Rejected("These targets do not fit the scheme's target words.");
        return targets.All(id => slots.Slots.Any(slot => SchemeCardTargetLegal(state, chooser, null, slot, id)))
            && playerTargets.All(player => slots.Slots.Any(slot => SchemePlayerTargetLegal(state, chooser, slot, player)))
            ? ActionResult.AcceptedResult
            : ActionResult.Rejected("A selected object is not a legal target.");
    }

    /// <summary>
    /// The chosen targets that are still legal as the ability resolves (CR 608.2b): still the same object (CR 400.7), still what
    /// its target word names, still targetable. The binding on the scheme is consumed.
    /// </summary>
    private (List<CardInstanceId> Cards, List<PlayerId> Players, bool HadTargets) LegalSchemeTargets(EffectContext ctx)
    {
        var state = ctx.State;
        var resolution = ctx.Resolution;
        var slots = (SchemeTargetSlots)resolution.Ability.Targets[0];
        var cards = new List<CardInstanceId>();
        var players = new List<PlayerId>();
        var hadTargets = resolution.Targets.Count + resolution.PlayerTargets.Count > 0;
        var prefix = resolution.Id.Value.ToString(CultureInfo.InvariantCulture) + "|";
        var binding = state.Cards.TryGet(resolution.Source)?.TurnBound
            .FirstOrDefault(effect => effect.Kind == SchemeTargetsKind && effect.Keyword?.StartsWith(prefix, StringComparison.Ordinal) == true);
        if (binding is { } found) state.Cards.Get(resolution.Source).TurnBound.Remove(found);
        var parts = binding?.Keyword?.Split('|');
        var epoch = parts is [_, var saved, _] ? long.Parse(saved, CultureInfo.InvariantCulture) : -1;
        var words = parts is [_, _, var list] && list.Length > 0
            ? list.Split(',').Select(word => int.Parse(word, CultureInfo.InvariantCulture)).ToArray() : [];
        for (var index = 0; index < resolution.Targets.Count && index < words.Length; index++)
        {
            var card = resolution.Targets[index];
            if (IncarnationOf(card) <= epoch && words[index] < slots.Slots.Count
                && SchemeCardTargetLegal(state, ctx.Controller, resolution.Source, slots.Slots[words[index]], card) && !cards.Contains(card))
                cards.Add(card);
        }
        foreach (var player in resolution.PlayerTargets)
            if (slots.Slots.Any(slot => SchemePlayerTargetLegal(state, ctx.Controller, slot, player)) && !players.Contains(player))
                players.Add(player);
        return (cards, players, hadTargets);
    }

    /// <summary>
    /// Tooth, Claw, and Tail: "When you set this scheme in motion, destroy up to three target nonland permanents."
    /// All Shall Smolder in My Wake: "When you set this scheme in motion, destroy up to one target artifact, up to one target
    /// enchantment, and up to one target nonbasic land." Rulings (2010-06-15): zero to three targets. The legal ones are
    /// destroyed together (CR 701.8a).
    /// </summary>
    private bool DestroySchemeTargets(EffectContext ctx, string scheme)
    {
        var (cards, _, _) = LegalSchemeTargets(ctx);
        DestroySchemeGroup(ctx, cards, scheme);
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, exile up to one target creature with flying, up to one target creature without
    /// flying, and all cards from up to one target opponent's graveyard." Ruling (2010-06-15): zero to three targets. Everything
    /// is exiled in one event.
    /// </summary>
    private bool IntoTheEarthenMaw(EffectContext ctx)
    {
        var state = ctx.State;
        var (cards, players, _) = LegalSchemeTargets(ctx);
        var group = cards.Concat(players.SelectMany(player => state.TryGetZone(ZoneId.Of(ZoneKind.Graveyard, player), out var graveyard)
            ? graveyard.Order.Where(id => !state.Cards.Get(id).IsToken) : [])).ToArray();
        if (group.Length > 0) ctx.Runtime.ExileCardsTogether(group);
        return false;
    }

    /// <summary>The mode chosen for this resolution of a modal scheme ability (consumed), or -1.</summary>
    private static int SchemeModeOf(EffectContext ctx)
    {
        var prefix = ctx.Resolution.Id.Value.ToString(CultureInfo.InvariantCulture) + "|";
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } scheme) return -1;
        var index = scheme.TurnBound.FindIndex(effect => effect.Kind == SchemeModeKind && effect.Keyword?.StartsWith(prefix, StringComparison.Ordinal) == true);
        if (index < 0) return -1;
        var mode = int.Parse(scheme.TurnBound[index].Keyword![prefix.Length..], CultureInfo.InvariantCulture);
        scheme.TurnBound.RemoveAt(index);
        return mode;
    }

    /// <summary>
    /// "When you set this scheme in motion, choose one — • Create a 4/4 colorless Scarecrow artifact creature token with vigilance.
    /// • Creatures you control get +3/+3 and gain vigilance and trample until end of turn." Ruling (2024-09-20): the second mode
    /// affects only the creatures you control as it resolves (CR 611.2c).
    /// </summary>
    private static bool KneelBeforeMyLegions(EffectContext ctx)
    {
        switch (SchemeModeOf(ctx))
        {
            case 0:
                CreateSchemeTokens(ctx, ArchenemySchemes.Scarecrow, 1);
                break;
            case 1:
                new ModifyControlledCreatureStatsEffect(3, 3, ControlledCreatureStatFilter.All, [MagicKeywords.Vigilance, MagicKeywords.Trample],
                    excludeOriginal: false).Resolve(ctx);
                break;
        }
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, choose one — • Search your library for a creature card, reveal it, put it into your
    /// hand, then shuffle. • You may put a creature card from your hand onto the battlefield." Ruling (2010-06-15): the mode is
    /// chosen as the ability is put on the stack. A search for a creature card may find nothing (CR 701.23b).
    /// </summary>
    private bool IntroductionsAreInOrder(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        var you = ctx.Controller;
        var library = ZoneId.Of(ZoneKind.Library, you);
        var hand = ZoneId.Of(ZoneKind.Hand, you);
        if (answer is { } a)
        {
            foreach (var id in AsCards(Chosen(a.Request, a.Answer)))
            {
                if (step == "intro-search" && state.Cards.Get(id).Zone == library)
                {
                    ctx.Runtime.Log($"{state.Player(you).DisplayName} reveals {state.Cards.GetDefinition(id).Name}.");
                    ctx.Runtime.MoveCard(id, hand);
                }
                if (step == "intro-put" && state.Cards.Get(id).Zone == hand) ctx.Runtime.MoveCard(id, ZoneId.Battlefield);
            }
            if (step == "intro-search") ctx.Runtime.Shuffle(library);
            return false;
        }
        switch (SchemeModeOf(ctx))
        {
            case 0:
            {
                var creatures = state.Zone(library).Order.Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature)).ToArray();
                if (creatures.Length == 0)
                {
                    ctx.Runtime.Shuffle(library);
                    return false;
                }
                AskScheme(ctx, you, DecisionKind.ChooseCard, "Search your library for a creature card.", HiddenPileOptions(state, creatures),
                    0, 1, "intro-search");
                return true;
            }
            case 1:
            {
                var creatures = state.Zone(hand).Order.Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature)).ToArray();
                if (creatures.Length == 0) return false;
                AskScheme(ctx, you, DecisionKind.ChooseCard, "You may put a creature card from your hand onto the battlefield.",
                    CardOptions(state, creatures), 0, 1, "intro-put");
                return true;
            }
            default:
                return false;
        }
    }

    // ------------------------------------------------------------------------------------- extra turns and damage prevention

    private const int ExtraTurnWithoutSchemes = 1;
    private const int ExtraTurnWithoutUntapStep = 2;
    private const string ExtraTurnMarkerPrefix = "magic.archenemy.extra-turn:";

    /// <summary>Player resource: the turn whose untap step a scheme skips (Time Bends to My Will).</summary>
    internal const string SkipUntapTurnResource = "magic.archenemy.skip-untap-turn";

    /// <summary>Player resource: the turn in which damage to this player's creatures is prevented (Delight in the Hunt).</summary>
    internal const string CreatureDamagePreventedTurnResource = "magic.archenemy.creature-damage-prevented-turn";

    // The extra turn BeginNextTurn is starting: its player, and its place among that player's queued extra turns (set by
    // TakeNextTurn and read in the same synchronous step, so no snapshot sees it).
    private (PlayerId Player, int Ordinal)? _takenExtraTurn;

    // A marker names a queued extra turn by its place among its player's queued extra turns: CR 500.7 takes the newest first,
    // and a player leaving the game removes only that player's entries, so the place of another player's entry never shifts.
    private static string ExtraTurnMarkerKey(int ordinal) => ExtraTurnMarkerPrefix + ordinal.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// All in Good Time: "When you set this scheme in motion, take an extra turn after this one. Schemes can't be set in motion
    /// that turn." Time Bends to My Will: "... take an extra turn after this one. Skip the untap step of that turn." "That turn"
    /// is this queue entry's turn, whichever extra turns are added after it (CR 500.7): the entry is marked.
    /// </summary>
    private bool ScheduleSchemeExtraTurn(EffectContext ctx, int marker)
    {
        if (ctx.State.Player(ctx.Controller).HasLost) return false;
        ScheduleExtraTurn(ctx);
        var ordinal = _extraTurns.Count(seat => seat == ctx.Controller) - 1;
        ctx.State.Player(ctx.Controller).Resources.Set(ExtraTurnMarkerKey(ordinal), marker);
        return false;
    }

    /// <summary>As a turn begins: a marked extra turn gets its restriction; markers of entries no longer queued are cleared.</summary>
    private void BeginSchemeExtraTurn(MatchState state)
    {
        if (!IsArchenemyGame) return;
        if (_takenExtraTurn is { } taken)
        {
            var resources = state.Player(taken.Player).Resources;
            switch (resources[ExtraTurnMarkerKey(taken.Ordinal)])
            {
                case ExtraTurnWithoutSchemes:
                    resources.Set(MagicArchenemy.NoSchemesTurnResource, state.TurnNumber);
                    break;
                case ExtraTurnWithoutUntapStep:
                    resources.Set(SkipUntapTurnResource, state.TurnNumber);
                    break;
            }
        }
        foreach (var player in state.Players)
        {
            var queued = _extraTurns.Count(seat => seat == player.Id);
            foreach (var key in player.Resources.Amounts
                         .Where(pair => pair.Value != 0 && pair.Key.StartsWith(ExtraTurnMarkerPrefix, StringComparison.Ordinal)
                             && int.Parse(pair.Key[ExtraTurnMarkerPrefix.Length..], CultureInfo.InvariantCulture) >= queued)
                         .Select(pair => pair.Key).ToArray())
                player.Resources.Set(key, 0);
        }
        _takenExtraTurn = null;
    }

    /// <summary>"Skip the untap step of that turn." (Time Bends to My Will.)</summary>
    private bool SchemeSkipsUntapStep(MatchState state) =>
        IsArchenemyGame && state.Player(state.ActivePlayer).Resources[SkipUntapTurnResource] == state.TurnNumber;

    /// <summary>
    /// A skipped untap step is passed as though it didn't exist (CR 500.11): nothing untaps, and an effect waiting for a "next"
    /// untap step waits for the first one not skipped (CR 614.10a). The turn still began, so continuous control since its start
    /// ends summoning sickness (CR 302.6).
    /// </summary>
    private bool SkipSchemeUntapStep(MatchState state, IReadOnlyList<PlayerId> actives)
    {
        if (!SchemeSkipsUntapStep(state)) return false;
        foreach (var card in state.Battlefields.Where(card => actives.Contains(card.Controller)))
            card.HasSummoningSickness = false;
        return true;
    }

    /// <summary>
    /// "When you set this scheme in motion, create a 3/3 black Horror creature token and prevent all damage that would be dealt
    /// to creatures you control this turn." Ruling (2017-06-13): also to creatures that come under your control later that turn.
    /// </summary>
    private static bool DelightInTheHunt(EffectContext ctx)
    {
        CreateSchemeTokens(ctx, ArchenemySchemes.Horror, 1);
        var you = ctx.State.Player(ctx.Controller);
        you.Resources.Set(CreatureDamagePreventedTurnResource, ctx.State.TurnNumber);
        ctx.Runtime.Log($"All damage that would be dealt to creatures {you.DisplayName} controls is prevented this turn.");
        return false;
    }

    /// <summary>Whether a scheme prevents all damage that would be dealt to this permanent now (Delight in the Hunt).</summary>
    internal static bool SchemePreventsDamageTo(MatchState state, CardInstance card) =>
        card.Zone.Kind == ZoneKind.Battlefield && state.TryGetPlayer(card.Controller, out var controller)
        && controller.Resources[MagicArchenemy.ArchenemyResource] == 1
        && controller.Resources[CreatureDamagePreventedTurnResource] == state.TurnNumber
        && HasCurrentType(state, card.Id, MagicCardTypes.Creature);

    // ------------------------------------------------------------------------------------- offerings and wheels

    private static readonly string[] OfferingTypes = [MagicCardTypes.Creature, MagicCardTypes.Artifact, MagicCardTypes.Enchantment, MagicCardTypes.Land];

    private static string OfferingPrompt(int type, string archenemy) => type switch
    {
        0 => $"Choose a creature {archenemy} doesn't control to put on top of its owner's library.",
        1 => $"Choose an artifact {archenemy} doesn't control to put on top of its owner's library.",
        2 => $"Choose an enchantment {archenemy} doesn't control to put on top of its owner's library.",
        _ => $"Choose a land {archenemy} doesn't control to put on top of its owner's library.",
    };

    /// <summary>
    /// "When you set this scheme in motion, target opponent chooses a creature you don't control and puts it on top of its owner's
    /// library, then repeats this process for an artifact, an enchantment, and a land. Then the owner of each permanent chosen this
    /// way shuffles." Rulings (2010-06-15): any permanent you don't control may be chosen, also another opponent's; the four are put
    /// on top one at a time, so one artifact creature can't be both; a type with nothing to choose is skipped; each owner shuffles
    /// once, also the owner of a token, also you.
    /// </summary>
    private bool NatureDemandsAnOffering(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        PlayerId chooser;
        List<long> owners;
        int next;
        if (answer is { } a)
        {
            var round = Round.Parse(step);
            (chooser, owners, next) = (round.Last, round.Chosen, int.Parse(round.Rest, CultureInfo.InvariantCulture));
            var card = new CardInstanceId(Chosen(a.Request, a.Answer).Single());
            if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Battlefield } offered && offered.Controller != ctx.Controller)
            {
                if (!owners.Contains(offered.Owner.Value)) owners.Add(offered.Owner.Value);
                ctx.Runtime.MoveCardToLibraryTop(card, offered.Owner);
            }
            next++;
        }
        else
        {
            if (ctx.PlayerTargetOrNull(0) is not { } target) return false;
            (chooser, owners, next) = (target.Id, [], 0);
        }
        for (; next < OfferingTypes.Length; next++)
        {
            if (state.Player(chooser).HasLost) break;
            var candidates = state.Battlefields.Where(card => card.Controller != ctx.Controller && HasCurrentType(state, card.Id, OfferingTypes[next]))
                .OrderBy(card => card.Id.Value).Select(card => card.Id).ToArray();
            if (candidates.Length == 0) continue;
            AskScheme(ctx, chooser, DecisionKind.ChooseCard, OfferingPrompt(next, state.Player(ctx.Controller).DisplayName),
                CardOptions(state, candidates), 1, 1, new Round("offering", chooser, owners, next.ToString(CultureInfo.InvariantCulture)).Encode());
            return true;
        }
        foreach (var owner in owners.Select(value => new PlayerId((int)value)).Where(owner => !state.Player(owner).HasLost))
            ctx.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, owner));
        return false;
    }

    /// <summary>
    /// "When you set this scheme in motion, any number of target players each discard their hands. Each opponent draws cards equal
    /// to the number of cards that player discarded minus one. Then if you discarded a card this way, draw seven cards." The hands
    /// are discarded together; each owner may arrange their discarded cards (CR 404.3). Ruling (2024-09-20): a player who
    /// discarded nothing draws nothing.
    /// </summary>
    private bool YourPlansMeanNothing(EffectContext ctx)
    {
        var state = ctx.State;
        var (_, players, _) = LegalSchemeTargets(ctx);
        var discarding = TurnOrderFromActive(state).Where(players.Contains).Where(player => !state.Player(player).HasLost).ToArray();
        var discarded = discarding.ToDictionary(player => player, player => state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray());
        var cards = discarding.SelectMany(player => discarded[player]).ToArray();
        if (cards.Length > 0)
        {
            var before = GraveyardContents(state);
            ctx.Runtime.DiscardCardsTogether(cards);
            RecordNewGraveyardArrivals(state, before);
        }
        foreach (var opponent in OpponentsInApnapOrder(ctx))
            if (discarded.TryGetValue(opponent, out var theirs) && theirs.Length > 1 && !state.Player(opponent).HasLost)
                ctx.Runtime.DrawCard(opponent, theirs.Length - 1);
        if (discarded.TryGetValue(ctx.Controller, out var yours) && yours.Length > 0) ctx.Runtime.DrawCard(ctx.Controller, 7);
        return false;
    }
}
