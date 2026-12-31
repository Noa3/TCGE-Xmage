// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The planes and phenomena implemented after the first fifteen (<see cref="PlanechaseImplementation.Names"/>):
/// their printed triggered abilities, each written from its Oracle sentence, and the instructions only they use.
/// </summary>
/// <remarks>
/// <para>
/// None of these abilities is classified for shared team turns (<see cref="PlanarAbility.Team"/> stays
/// <see cref="PlanarTeamUse.Refused"/>), so none of these cards is dealt or accepted when teams share their turns
/// (CR 901.12c); <see cref="PlaysWithTeams"/> reads that from the abilities.
/// </para>
/// <para>
/// Static field initializers of one file run in their textual order, so every field <see cref="Added"/> reads is
/// declared above it.
/// </para>
/// </remarks>
internal static partial class PlanechaseRules
{
    internal const string TenWizardsMountain = "Ten Wizards Mountain";
    internal const string StairsToInfinity = "Stairs to Infinity";
    internal const string ChaoticAether = "Chaotic Aether";
    internal const string SanctumOfSerra = "Sanctum of Serra";
    internal const string RiptideIsland = "Riptide Island";
    internal const string ThePyramidOfMars = "The Pyramid of Mars";
    internal const string Nephalia = "Nephalia";
    internal const string InysHaen = "Inys Haen";
    internal const string GroveOfTheDreampods = "Grove of the Dreampods";

    /// <summary>The step name of a lasting planar effect in its creator's delayed list: it never fires at a step.</summary>
    internal const string Lasting = AbilityPrefix + "lasting";

    /// <summary>Chaotic Aether's effect, as the kind of its <see cref="Lasting"/> entry.</summary>
    internal const string BlankRollsAreChaosKind = AbilityPrefix + "blank-rolls-are-chaos";

    private const string RiptideTokens =
        "When you planeswalk to Riptide Island and at the beginning of your upkeep, create two 1/1 colorless Sliver creature tokens.";

    private const string PyramidSurveil =
        "When you planeswalk to The Pyramid of Mars and at the beginning of your upkeep, surveil 2. (Look at the top two cards of your library, then put any number of them into your graveyard and the rest on top of your library in any order.)";

    private const string InysHaenMill = "When you planeswalk to Inys Haen and at the beginning of your upkeep, mill three cards.";

    private const string GroveReveal =
        "When you planeswalk to Grove of the Dreampods and at the beginning of your upkeep, reveal cards from the top of your library until you reveal a creature card. Put that card onto the battlefield and the rest on the bottom of your library in a random order.";

    private const string ReturnCreatureToBattlefield = "Whenever chaos ensues, return target creature card from your graveyard to the battlefield.";

    internal static readonly TokenDefinitionSpec Sliver = new(1, 1, [], [MagicCardTypes.Creature, "Sliver"], "Sliver")
        { UseDefaultCreatureName = true };

    /// <summary>The target specs that name a card in a graveyard, so the target question lists graveyard cards.</summary>
    private static readonly HashSet<ITargetSpec> GraveyardTargets = new(ReferenceEqualityComparer.Instance);

    /// <summary>"target ... card from your graveyard": a card in the graveyard of the player choosing (CR 115.1, 404).</summary>
    private static TargetSpec YourGraveyardCard(string description, Func<CardDefinition, bool> matches)
    {
        var spec = new TargetSpec(description, (state, chooser, id) => state.Cards.TryGet(id) is { } card
            && card.Zone == ZoneId.Of(ZoneKind.Graveyard, chooser) && matches(state.Cards.GetDefinition(id)));
        GraveyardTargets.Add(spec);
        return spec;
    }

    internal static bool IsGraveyardTarget(ITargetSpec spec) => GraveyardTargets.Contains(spec);

    private static bool IsCreatureCard(CardDefinition definition) => definition.HasType(MagicCardTypes.Creature);

    /// <summary>The triggered abilities of the cards added after the first fifteen, in catalogue order.</summary>
    private static readonly PlanarAbility[] Added =
    [
        new(TenWizardsMountain, PlanarTrigger.Roll, "Whenever you roll the planar die, put a +1/+1 counter on up to one target creature.",
            [UpToOneTarget.Mark(TargetCreature())], new CounterOnUpToOneTargetEffect()),
        new(TenWizardsMountain, PlanarTrigger.Chaos, "Whenever chaos ensues, creatures you control gain flying until end of turn.", [],
            new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.ControlledCreatures, 0, MagicKeywords.Flying)),

        new(StairsToInfinity, PlanarTrigger.Roll, "Whenever you roll the planar die, draw a card.", [], new DrawCardsEffect(1)),
        new(StairsToInfinity, PlanarTrigger.Chaos,
            "Whenever chaos ensues, reveal the top card of your planar deck. You may put it on the bottom of your planar deck.", [],
            new RevealPlanarTopMayBottomEffect()),

        new(ChaoticAether, PlanarTrigger.Encounter,
            "When you encounter Chaotic Aether, each blank roll of the planar die is a {CHAOS} roll until a player planeswalks away from a plane. (Then planeswalk away from this phenomenon.)",
            [], new BlankRollsAreChaosEffect()),

        new(SanctumOfSerra, PlanarTrigger.PlaneswalkAway, "When you planeswalk away from Sanctum of Serra, destroy all nonland permanents.", [],
            new FilteredPermanentSweepEffect(PermanentSweepRestriction.Nonland)),
        new(SanctumOfSerra, PlanarTrigger.Chaos, "Whenever chaos ensues, you may have your life total become 20.", [],
            new MayLifeTotalBecomeEffect(20)),

        new(RiptideIsland, PlanarTrigger.PlaneswalkTo, RiptideTokens, [], new CreateTokenEffect(Sliver.DefinitionId, 2)),
        new(RiptideIsland, PlanarTrigger.Upkeep, RiptideTokens, [], new CreateTokenEffect(Sliver.DefinitionId, 2)),
        new(RiptideIsland, PlanarTrigger.Chaos,
            "Whenever chaos ensues, Slivers you control gain haste and get +X/+X until end of turn, where X is the number of Slivers you control.", [],
            new SliversGainHasteAndCountEffect()),

        new(ThePyramidOfMars, PlanarTrigger.PlaneswalkTo, PyramidSurveil, [], new SurveilEffect(2)),
        new(ThePyramidOfMars, PlanarTrigger.Upkeep, PyramidSurveil, [], new SurveilEffect(2)),
        new(ThePyramidOfMars, PlanarTrigger.Chaos, ReturnCreatureToBattlefield,
            [YourGraveyardCard("target creature card from your graveyard", IsCreatureCard)], new ReturnGraveyardCreatureToBattlefieldEffect()),

        new(Nephalia, PlanarTrigger.EndStep,
            "At the beginning of your end step, mill seven cards. Then return a card at random from your graveyard to your hand.", [],
            new MillThenReturnAtRandomEffect(7)),
        new(Nephalia, PlanarTrigger.Chaos, "Whenever chaos ensues, return target card from your graveyard to your hand.",
            [YourGraveyardCard("target card from your graveyard", _ => true)], new ReturnGraveyardCardToHandEffect()),

        new(InysHaen, PlanarTrigger.PlaneswalkTo, InysHaenMill, [], new MillSelfEffect(3)),
        new(InysHaen, PlanarTrigger.Upkeep, InysHaenMill, [], new MillSelfEffect(3)),
        new(InysHaen, PlanarTrigger.PlaneswalkAway,
            "When you planeswalk away from Inys Haen, each player returns all land cards from their graveyard to the battlefield tapped.", [],
            new LandsFromEveryGraveyardTappedEffect()),
        new(InysHaen, PlanarTrigger.Chaos, "Whenever chaos ensues, return target nonland card from your graveyard to your hand.",
            [YourGraveyardCard("target nonland card from your graveyard", definition => !definition.HasType(MagicCardTypes.Land))],
            new ReturnGraveyardCardToHandEffect()),

        new(GroveOfTheDreampods, PlanarTrigger.PlaneswalkTo, GroveReveal, [], new RevealUntilCreatureOntoBattlefieldEffect()),
        new(GroveOfTheDreampods, PlanarTrigger.Upkeep, GroveReveal, [], new RevealUntilCreatureOntoBattlefieldEffect()),
        new(GroveOfTheDreampods, PlanarTrigger.Chaos, ReturnCreatureToBattlefield,
            [YourGraveyardCard("target creature card from your graveyard", IsCreatureCard)], new ReturnGraveyardCreatureToBattlefieldEffect()),
    ];

    // ------------------------------------------------------------------ static abilities (CR 311.4)

    /// <summary>Stairs to Infinity: "Players have no maximum hand size." (CR 402.2).</summary>
    internal static bool NoMaximumHandSize(MatchState state) => IsFaceUp(state, StairsToInfinity);

    // ------------------------------------------------------------------ Chaotic Aether's lasting effect

    /// <summary>Whether Chaotic Aether's effect applies: a blank roll of the planar die is a chaos roll (CR 311.7, 901.9b).</summary>
    internal static bool BlankRollsAreChaos(MatchState state) => state.Players.Any(player => player.Delayed.Any(IsBlankRollsAreChaos));

    internal static bool IsBlankRollsAreChaos(DelayedEffect effect) =>
        effect.Step == Lasting && effect.Kind == BlankRollsAreChaosKind;

    /// <summary>"... until a player planeswalks away from a plane": every such effect ends at once.</summary>
    internal static bool EndBlankRollsAreChaos(MatchState state)
    {
        var ended = false;
        foreach (var player in state.Players)
            ended |= player.Delayed.RemoveAll(IsBlankRollsAreChaos) > 0;
        return ended;
    }

    // ------------------------------------------------------------------ effects

    /// <summary>Ten Wizards Mountain: "put a +1/+1 counter on up to one target creature" - with no target chosen, nothing happens.</summary>
    private sealed class CounterOnUpToOneTargetEffect : EffectComponent
    {
        public override string Id => AbilityPrefix + "plus-one-counter-on-up-to-one-target";
        public override string Describe() => "put a +1/+1 counter on up to one target creature";

        public override void Resolve(EffectContext ctx)
        {
            if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
                || !MagicRules.HasCurrentType(ctx.State, target.Id, MagicCardTypes.Creature)) return;
            ctx.Runtime.AddCounter(target.Id, MagicCounters.PlusOnePlusOne, 1);
        }
    }

    /// <summary>
    /// Stairs to Infinity: the top card of its controller's planar deck is revealed to every player (the log names it), and
    /// the controller chooses whether it goes to the bottom. It stays face down in the planar deck either way.
    /// </summary>
    internal sealed class RevealPlanarTopMayBottomEffect : ResolutionChoiceEffect
    {
        internal const string Bottom = "bottom";
        internal const string Keep = "keep";

        public override string Id => AbilityPrefix + "reveal-planar-top-may-bottom";
        public override string Describe() => "reveal the top card of your planar deck; you may put it on the bottom of your planar deck";
        internal override DecisionKind Kind => DecisionKind.ChooseOne;

        private static CardInstance? Top(MatchState state, PlayerId player) =>
            state.TryGetZone(ZoneId.Of(ZoneKind.PlanarDeck, player), out var deck) && deck.Order.Count > 0 ? state.Cards.Get(deck.Order[0]) : null;

        public override void Resolve(EffectContext context)
        {
            if (Top(context.State, context.Controller) is not { } top) return;
            context.Runtime.Log($"{context.State.Player(context.Controller).DisplayName} reveals {NameOf(top)} from the top of their planar deck.");
            base.Resolve(context);
        }

        internal override string Prompt(MatchState state, PlayerId controller) =>
            $"Do you want to put {(Top(state, controller) is { } top ? NameOf(top) : string.Empty)} on the bottom of your planar deck?";

        internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
            Top(state, controller) is { } top
                ?
                [
                    new DecisionOption(Bottom, $"Put {NameOf(top)} on the bottom of your planar deck."),
                    new DecisionOption(Keep, $"Leave {NameOf(top)} on top of your planar deck."),
                ]
                : [];

        internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
        {
            if (selected is not [Bottom] || Top(state, controller) is not { } top) return;
            var deck = state.Zone(ZoneId.Of(ZoneKind.PlanarDeck, controller));
            deck.Remove(top.Id);
            deck.InsertAtBottom(top.Id);
            runtime.Log($"{state.Player(controller).DisplayName} puts {NameOf(top)} on the bottom of their planar deck.");
        }
    }

    /// <summary>
    /// Chaotic Aether: the effect is public game state - a <see cref="Lasting"/> entry in its controller's delayed list, so a
    /// snapshot carries it - and it ends when a player planeswalks away from a plane, not from a phenomenon (ruling
    /// 2012-06-01; <see cref="MagicRules"/> ends it).
    /// </summary>
    private sealed class BlankRollsAreChaosEffect : EffectComponent
    {
        public override string Id => BlankRollsAreChaosKind;
        public override string Describe() => "each blank roll of the planar die is a chaos roll until a player planeswalks away from a plane";

        public override void Resolve(EffectContext ctx)
        {
            if (!BlankRollsAreChaos(ctx.State))
                ctx.State.Player(ctx.Controller).Delayed.Add(new DelayedEffect(Lasting, null, BlankRollsAreChaosKind, 0, string.Empty));
            ctx.Runtime.Log("Each blank roll of the planar die is a chaos roll until a player planeswalks away from a plane.");
        }
    }

    /// <summary>Sanctum of Serra: "you may have your life total become 20" - the player gains or loses the difference (CR 119.5).</summary>
    internal sealed class MayLifeTotalBecomeEffect(int total) : ResolutionChoiceEffect
    {
        internal const string Yes = "yes";
        internal const string No = "no";

        public override string Id => AbilityPrefix + "may-life-total-become:" + total.ToString(CultureInfo.InvariantCulture);
        public override string Describe() => $"you may have your life total become {total}";
        internal override DecisionKind Kind => DecisionKind.ChooseOne;

        internal override string Prompt(MatchState state, PlayerId controller) => $"Do you want to have your life total become {total}?";

        internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
            [new DecisionOption(Yes, $"Have your life total become {total}."), new DecisionOption(No, "Keep your life total.")];

        internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
        {
            if (selected is not [Yes]) return;
            var life = state.Player(controller).Life;
            if (life < total) runtime.GainLife(controller, total - life);
            else if (life > total) runtime.LoseLife(controller, life - total);
        }
    }

    /// <summary>
    /// Riptide Island: X is the number of Slivers its controller controls as the ability resolves, and the Slivers that gain
    /// haste and get +X/+X are the ones they control then (CR 608.2h, 611.2c; ruling 2023-04-14).
    /// </summary>
    private sealed class SliversGainHasteAndCountEffect : EffectComponent
    {
        public override string Id => AbilityPrefix + "slivers-gain-haste-and-count";
        public override string Describe() => "Slivers you control gain haste and get +X/+X until end of turn, where X is the number of Slivers you control";

        public override void Resolve(EffectContext ctx)
        {
            var slivers = ctx.State.Battlefields.Where(card => card.Controller == ctx.Controller
                && CountSubtypePermanents.MatchesSubtype(card, ctx.State.Cards.GetDefinition(card.Id), "Sliver", ctx.State)).ToArray();
            var x = slivers.Length;
            var source = ctx.Resolution.Source.IsValid ? ctx.Resolution.Source.ToString() : "effect";
            foreach (var sliver in slivers)
            {
                GrantKeywordUntilEndOfTurnEffect.TryGrant(sliver, MagicKeywords.Haste, ctx.State.TurnNumber);
                ctx.Runtime.AddCounterModifier(sliver.Id, new StatModifier("power", x, source, ctx.State.TurnNumber));
                ctx.Runtime.AddCounterModifier(sliver.Id, new StatModifier("toughness", x, source, ctx.State.TurnNumber));
            }
        }
    }

    /// <summary>
    /// Nephalia: the mill and the random return are one instruction, with no priority in between (ruling 2012-06-01); the
    /// card is drawn at random, with the match's random source, from the whole graveyard after the mill.
    /// </summary>
    private sealed class MillThenReturnAtRandomEffect(int count) : EffectComponent
    {
        public override string Id => AbilityPrefix + "mill-then-return-at-random:" + count.ToString(CultureInfo.InvariantCulture);
        public override string Describe() => $"mill {count} cards, then return a card at random from your graveyard to your hand";

        public override void Resolve(EffectContext ctx)
        {
            var milled = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller)).Order.Take(count).ToArray();
            if (milled.Length > 0) ctx.Runtime.MillCardsTogether(ctx.Controller, milled);
            var graveyard = ctx.State.Zone(ZoneId.Of(ZoneKind.Graveyard, ctx.Controller)).Order.ToArray();
            if (graveyard.Length == 0) return;
            var chosen = graveyard[ctx.Runtime.Rng.NextUnbiasedInt(graveyard.Length)];
            ctx.Runtime.Log($"{ctx.State.Player(ctx.Controller).DisplayName} returns {ctx.State.Cards.GetDefinition(chosen).Name} at random from their graveyard to their hand.");
            ctx.Runtime.MoveCard(chosen, ZoneId.Of(ZoneKind.Hand, ctx.Controller));
        }
    }

    /// <summary>
    /// "return target [nonland] card from your graveyard to your hand": the target is checked again as the ability resolves
    /// (CR 608.2b) - still a legal card in the controller's graveyard.
    /// </summary>
    private sealed class ReturnGraveyardCardToHandEffect : EffectComponent
    {
        public override string Id => AbilityPrefix + "return-graveyard-card-to-hand";
        public override string Describe() => "return target card from your graveyard to your hand";

        public override void Resolve(EffectContext ctx)
        {
            if (ctx.TargetOrNull(0) is not { } card || ctx.Resolution.Ability.Targets is not [TargetSpec spec]
                || !spec.IsLegalTarget(ctx.State, card.Id, ctx.Controller)) return;
            ctx.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, ctx.Controller));
        }
    }

    /// <summary>
    /// Inys Haen: every land card in the graveyard of every player still in the game enters the battlefield tapped at once,
    /// each under its owner's control - the player whose graveyard it was in.
    /// </summary>
    private sealed class LandsFromEveryGraveyardTappedEffect : EffectComponent
    {
        public override string Id => AbilityPrefix + "lands-from-every-graveyard-tapped";
        public override string Describe() => "each player returns all land cards from their graveyard to the battlefield tapped";

        public override void Resolve(EffectContext ctx)
        {
            var lands = new List<CardInstanceId>();
            foreach (var player in ctx.State.Players.Where(player => !player.HasLost))
                foreach (var id in ctx.State.Zone(ZoneId.Of(ZoneKind.Graveyard, player.Id)).Order)
                    if (ctx.State.Cards.GetDefinition(id).HasType(MagicCardTypes.Land))
                        lands.Add(id);
            if (lands.Count == 0) return;
            foreach (var id in lands)
            {
                var card = ctx.State.Cards.Get(id);
                card.Controller = card.Owner;
            }
            ctx.Runtime.MoveCardsToBattlefieldTappedTogether(lands);
        }
    }

    /// <summary>
    /// Grove of the Dreampods: the revealed cards are shown to every player (the log names them); the creature card enters
    /// under its owner's control - the controller's, from their own library - and the other revealed cards go to the bottom
    /// in an order drawn with the match's random source. With no creature card every card is revealed and all go to the bottom.
    /// </summary>
    private sealed class RevealUntilCreatureOntoBattlefieldEffect : EffectComponent
    {
        public override string Id => AbilityPrefix + "reveal-until-creature-onto-battlefield";
        public override string Describe() => "reveal cards from the top of your library until you reveal a creature card; put it onto the battlefield";

        public override void Resolve(EffectContext ctx)
        {
            var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller));
            var revealed = new List<CardInstanceId>();
            CardInstanceId? creature = null;
            foreach (var id in library.Order)
            {
                revealed.Add(id);
                if (ctx.State.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature))
                {
                    creature = id;
                    break;
                }
            }
            if (revealed.Count == 0) return;
            ctx.Runtime.Log($"{ctx.State.Player(ctx.Controller).DisplayName} reveals {string.Join(", ", revealed.Select(id => ctx.State.Cards.GetDefinition(id).Name))} from the top of their library.");
            var rest = revealed.Where(id => id != creature).ToArray();
            for (var i = rest.Length - 1; i > 0; i--)
            {
                var j = ctx.Runtime.Rng.NextUnbiasedInt(i + 1);
                (rest[i], rest[j]) = (rest[j], rest[i]);
            }
            if (creature is { } found) ctx.Runtime.MoveCard(found, ZoneId.Battlefield);
            if (rest.Length == 0) return;
            var bottom = rest.ToHashSet();
            library.Reorder(library.Order.Where(id => !bottom.Contains(id)).Concat(rest).ToArray());
        }
    }
}
