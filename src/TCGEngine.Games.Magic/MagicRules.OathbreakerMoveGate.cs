// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Oathbreaker 906.10 is a replacement asked before the move (MagicRules.CommanderMoveQuestions.cs). The engine runs an
/// instruction in one piece and cannot pause inside it, so a move is asked only where the module plans it: the instruction
/// classes <see cref="MagicRules.MovesOf"/> lists, run as an instruction of the resolving program, plus the module's own
/// CR 903.9b questions, the countered-spell hand-off and the state-based actions. An Oathbreaker match refuses, before it
/// starts, every card that could move an Oathbreaker any other way (exact or absent).
/// </summary>
/// <remarks>
/// <para>
/// <b>How a card is read.</b> Its spell, activated and triggered programs are walked: each instruction of a program (as
/// <c>ExecuteResolutionEffects</c> orders it) and, through their fields, every instruction nested inside another (a choice,
/// a "may", an "unless", a mode asked at resolution). An instruction is a mover when its class is listed in
/// <see cref="Movers"/> - measured from the sources: every effect class whose body calls a member of the effect runtime that
/// moves a card (or sacrifices, discards, mills, draws), the marker instructions <c>ExecuteResolutionEffects</c> resolves
/// itself, and the draw classes - or when its class name says so (<see cref="MoverWord"/>, for classes added later). A mover
/// passes only as a planned instruction at the top of its program (<see cref="Asked"/>), as a move of the card itself when
/// the card is not the deck's Oathbreaker (<see cref="SelfOnly"/>), or when it only puts cards onto the battlefield
/// (<see cref="BattlefieldOnly"/>). A cost that moves a card - an activated ability's cost, an additional cost to cast,
/// escape, delve, jump-start, retrace, emerge, casualty, bargain, sneak - is paid inside the cast or the activation, which
/// asks every Oathbreaker it would move before it runs (MagicRules.OathbreakerCostMoves.cs), so costs refuse nothing; ward's
/// discard is asked through its held choice. Only exploit's and devour's sacrifices (entry choices, no costs) are read from
/// the rules text, by what an Oathbreaker of the match can be.
/// </para>
/// <para>
/// <b>Programs the module asks itself.</b> A program the CR 903.9b battlefield, library-entry, spellbomb, graveyard-activation
/// or graveyard-return questions own (MagicRules.CommanderHandReturns.cs) passes as a whole.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>Effect classes that move cards (measured from the sources; see the remarks).</summary>
    internal static readonly HashSet<string> Movers = new(StringComparer.Ordinal)
    {
        "ArtifactReanimationEffect", "BounceWithMapEffect", "CascadeBottomEffect", "CascadeEffect", "ChaosWarpEffect",
        "ChooseCreatureTypeDrawEffect", "ChosenTypeTopCardEffect", "CommandBeaconEffect", "ConniveSourceEffect", "CountedGainOrDrawEffect",
        "CounterAndExileSpellEffect", "CounterSpellDestinationEffect", "CounterSpellWithControllerFollowupEffect", "CounterTargetSpellEffect", "CounterUntapLandsEffect",
        "DeclineEntryLandPaymentEffect", "DefendingPlayerEffect", "DefendingPlayerSacrificesEffect", "DelayedDrawEffect", "DepletionManaEffect",
        "DestroyBasiliskCounterpart", "DestroyEffect", "DestroyInstruction", "DestroySameNameEffect", "DestroyWithCharacteristicFollowupEffect",
        "DestroyWithFixedControllerDamageEffect", "DestroyWithLifeGainEffect", "DestroyWithLifeLossEffect", "DestroyWithManaValueLifeLossEffect", "DestroyWithToughnessLifeLossEffect", "DiedCardMoveEffect",
        "DiscardAtRandomEffect", "DiscardEffect", "DiscardHandEffect", "TargetPlayerDiscardHandEffect", "TargetPlayerDiscardCountEffect",
        "TargetPlayerDiscardThenDrawEffect", "EventPlayerDiscardHandEffect", "DrawCardsEffect", "DrawEachPlayerEffect",
        // "Sacrifice / destroy it, return it to its owner's hand at end of combat": the delayed ability it creates moves the source
        // (EndOfCombatActions, EndOfCombatDelayed) - an instruction never planned, so only a card's move of itself passes.
        "EndOfCombatSourceEffect",
        "DrawEventAmountEffect", "DrawInstruction", "DrawOtherPlayersEffect", "DrawPerLandEffect", "DrawStackControllerEffect",
        "DrawTargetPlayerEffect", "EachOpponentDiscardEffect", "EachPlayerDiscardEffect", "EachPlayerSacrificeEffect", "EachPlayerWheelEffect", "EmptyHandDrawEffect",
        "EntryExploreEffect", "EntryLibrarySearchEffect", "EntryPlayerMillEffect", "EntryRummageEffect", "EntrySelfMillEffect",
        "EventObjectActionEffect", "EventPlayerDrawEffect", "EventPlayerExilesTopEffect", "EventPlayerMillsEffect", "ExileAllGraveyardsEffect",
        "ExileBottomGraveyardCardEffect", "ExileEffect", "ExileGraveyardCardWithGrantEffect", "ExileGraveyardCreaturesAndGainLifeEffect", "ExileInstruction", "ExileOpponentGraveyardsEffect",
        "ExilePlayerHandAndGraveyardEffect", "ExileSelfSpellEffect", "ExileTargetGraveyardCreaturesAndGainLifeEffect", "ExileTargetPlayerGraveyardEffect", "ExileUntilSourceLeavesEffect",
        "ExileWithLifeEffect", "ExploreFinish", "ExploreSourceEffect", "ExploreArrivalEffect", "ExploreArrivalFinish", "ExploreTargetEffect", "FilteredPermanentExileEffect",
        "FilteredPermanentSweepEffect", "FlickerEffect", "BlinkEachEffect", "ForetellEffect", "GainLifeAndShuffleGraveyardEffect", "GraveyardReturnSweepEffect",
        "GraveyardTargetToLibraryBottomEffect", "GraveyardTargetToLibraryTopEffect", "HandLibraryTopEffect", "HandPickChoiceEffect", "HandPickDiscardEffect",
        "HandWheelEffect", "ImpulseExileEffect", "Instruction", "LibraryPickBottomEffect", "MadnessEffect",
        "MayDestroyPowerlessEffect", "MayDiscardThenEffect", "MillSelfEffect", "MillStackControllerEffect", "MillTargetPlayerEffect", "MillThenReturnAtRandomEffect",
        "ModalExileSweepEffect", "MyrIncubatorSearchEffect", "NinjutsuEffect", "OptionalGraveyardLibraryTopEffect", "OwnerShufflesGraveyardIntoLibraryEffect", "OwnerShufflesTargetIntoLibraryThenDrawsEffect",
        "PartnerEffect", "PartnerSearchEffect", "PileSplitEffect", "PlayersMillEffect", "PlotEffect",
        "PutAttackerOnLibraryBottomEffect", "PutCreatureOnOwnersLibraryEffect", "PutLandFromHandChoiceEffect", "PutOwnGraveyardCardOnTop", "PutPermanentOnOwnersLibraryEffect",
        "ReanimateTargetEffect", "RelicGraveyardChoiceEffect", "RemoveCounterOrSacrificeEffect", "RemoveWithControllerTokenEffect", "ReturnAllToHandEffect",
        "ReturnCreatureControllerLosesLifeEffect", "ReturnDiedWithCounterEffect", "ReturnGraveyardCardToHandEffect", "ReturnGraveyardCreatureToBattlefieldEffect", "ReturnGraveyardCreatureWithConditionalCounterEffect", "ReturnLinkedExileEffect", "ReturnLinkedExileToHandEffect",
        "ReturnOwnGraveyardCreatureToHandEffect", "ReturnOwnPermanentEffect", "ReturnSourceFromGraveyardEffect", "ReturnSourceToHandEffect", "ReturnSourceToOwnersHandEffect",
        "ReturnSpellToHandEffect", "ReturnSpellOrCreatureToHandEffect", "ReturnToHandEffect", "RevealTakeAllEffect", "RevealTopToHandLoseLifeEffect", "RevealUntilCreatureOntoBattlefieldEffect",
        "SacrificeEffect", "SacrificeInstruction", "SacrificeNonblackEffect", "SacrificeOriginal", "SacrificeOwnPermanentEffect",
        "SacrificeSourceEffect", "SacrificeSpentMiningLandEffect", "SacrificeUnlessCardsEffect", "SacrificeUnlessCastColorEffect", "SacrificeUnlessEscapedEffect", "SacrificedValueEffect",
        "SagaSelfExileEffect", "SchemeInstruction", "SearchLibraryEffect", "SeekSubtypeEffect", "SelfMillTwoEffect",
        "ShuffleArrivedCardIntoLibraryEffect", "ShuffleGraveyardIntoLibraryEffect", "ShuffleTargetGraveyardIntoLibraryEffect", "ShuffleIntoLibraryEffect", "ShuffleSelfIntoOwnersLibraryEffect", "SourceToLibraryTopEffect",
        "SubjectGroupEffect", "SurveilChoiceEffect", "SurveilEffect", "SurveilOneEffect", "SuspendEffect",
        "SweepCreaturesEffect", "SweepSubtypePermanentsEffect", "SweepTypedPermanentsEffect", "ThreeCardLibraryExileEffect", "TopCardsPickEffect",
        "UnityLibraryChoiceEffect", "UpkeepInstruction", "WardCostEffect", "YouAndTargetDrawEffect",
    };

    /// <summary>Instruction classes asked before their move when they run at the top of a resolving program.</summary>
    internal static readonly HashSet<string> Asked = new(StringComparer.Ordinal)
    {
        "ReturnToHandEffect", "ReturnAllToHandEffect", "ReturnTwoPermanentsToOwnersHandsEffect", "PutAllCreaturesOnBottomOfOwnersLibrariesEffect", "PutTwoTargetLandsOnTopOfOwnersLibrariesEffect", "TargetPlayerDiscardHandEffect", "DestroyEffect", "DestroyWithFixedControllerDamageEffect", "DestroyWithLifeGainEffect", "DestroyWithLifeLossEffect",
        "DestroyWithManaValueLifeLossEffect", "DestroyWithToughnessLifeLossEffect", "ExileEffect", "ExileGraveyardCardWithGrantEffect", "ExileWithLifeEffect", "FlickerEffect", "BlinkEachEffect",
        "ExileUntilSourceLeavesEffect", "SweepCreaturesEffect", "FilteredPermanentExileEffect", "ShuffleIntoLibraryEffect", "SacrificeSourceEffect",
        "ReturnSourceToHandEffect", "ReturnSourceToOwnersHandEffect", "CounterTargetSpellEffect", "CounterSpellWithControllerFollowupEffect", "CounterAndExileSpellEffect",
        "ReturnSpellToHandEffect", "ReturnSpellOrCreatureToHandEffect", "MillSelfEffect", "MillStackControllerEffect", "PlayersMillEffect", "ExileTargetPlayerGraveyardEffect", "ExileAllGraveyardsEffect",
        "ExileOpponentGraveyardsEffect", "ShuffleGraveyardIntoLibraryEffect", "ShuffleTargetGraveyardIntoLibraryEffect", "DrawCardsEffect", "DrawTargetPlayerEffect", "DrawEachPlayerEffect",
        "DrawStackControllerEffect", "CounterSpellDestinationEffect", "HandLibraryTopEffect", "CounterUntapLandsEffect",
        // Chaos Warp's target and Elixir of Immortality's graveyard, put into a library (MovesOf).
        "ChaosWarpEffect", "GainLifeAndShuffleGraveyardEffect", "OwnerShufflesTargetIntoLibraryThenDrawsEffect",
    };

    /// <summary>Movers that move only the card whose program it is (its spell, its source permanent).</summary>
    internal static readonly HashSet<string> SelfOnly = new(StringComparer.Ordinal)
    {
        "SacrificeSourceEffect", "ReturnSourceToHandEffect", "ReturnSourceToOwnersHandEffect",
        "ExileSelfSpellEffect", "SagaSelfExileEffect", "ShuffleSelfIntoOwnersLibraryEffect", "SourceToLibraryTopEffect", "ReturnSourceFromGraveyardEffect",
        "RemoveCounterOrSacrificeEffect", "SacrificeUnlessCastColorEffect", "SacrificeUnlessEscapedEffect", "SacrificeSpentMiningLandEffect", "SacrificeOriginal", "PlotEffect",
        "ForetellEffect", "SuspendEffect", "EndOfCombatSourceEffect",
        // The discarded madness card itself, the depletion land itself, the card put into a graveyard itself.
        "MadnessEffect", "DepletionManaEffect", "ShuffleArrivedCardIntoLibraryEffect",
    };

    /// <summary>Movers whose only move is onto the battlefield, a zone 906.10 does not replace.</summary>
    internal static readonly HashSet<string> BattlefieldOnly = new(StringComparer.Ordinal)
    {
        "ReturnGraveyardCreatureToBattlefieldEffect", "ReturnGraveyardCreatureWithConditionalCounterEffect", "ReanimateTargetEffect", "ArtifactReanimationEffect", "ReturnDiedWithCounterEffect", "ReturnInstruction",
        "PutLandFromHandChoiceEffect", "OptionalLandFromHandEffect",
        // "When ~ leaves the battlefield, return the exiled card to the battlefield under its owner's control."
        "ReturnLinkedExileEffect", "ReturnLinkedExileToHandEffect",
        // Batch 28: a land card from a graveyard onto the battlefield tapped.
        "MayPutLandFromGraveyardOntoBattlefieldTappedEffect",
    };

    [GeneratedRegex(@"Destroy|Exile|Sacrific|Discard|Mill|Return|Shuffle|Library|Graveyard|Bounce|Flicker|Wheel|Surveil|Explore|Cascade|Impulse|Seek|Search|Ninjutsu|ChaosWarp|Madness|Connive|Rummage|Draw|Counter(?:Spell|Target|And|Untap)|Hand", RegexOptions.CultureInvariant)]
    private static partial Regex MoverWord();

    // The two keywords whose sacrifices are no costs but entry choices (exploit's trigger, devour's replacement): every cost a
    // cast or an activation pays - an activated ability's cost, an additional cost to cast, escape, delve, jump-start, retrace,
    // emerge, casualty, bargain, sneak, a keyword's cost after its dash - is asked before the payment
    // (MagicRules.OathbreakerCostMoves.cs), and ward's discard through its held choice (WardCostEffect).
    [GeneratedRegex(@"\b(?<cost>exploit|devour)\b", RegexOptions.CultureInvariant)]
    private static partial Regex MovingCost();

    /// <summary>
    /// Why this card could move an Oathbreaker without first asking its owner - the instruction class or the cost phrase -
    /// or null, for an Oathbreaker that is a planeswalker card without another card type in a match where nothing can
    /// animate it (<see cref="OathbreakerReach.Plain"/>; a match reads its own Oathbreakers and decks,
    /// <see cref="RefuseOathbreakerMoveMatch"/>). <paramref name="isOathbreaker"/>: the card is the seat deck's Oathbreaker,
    /// so its own moves count.
    /// </summary>
    public string? OathbreakerUnaskedMove(CardDefinition definition, bool isOathbreaker = false) =>
        OathbreakerUnaskedMoves(definition, isOathbreaker, PlainOathbreakerReach()).FirstOrDefault();

    /// <summary>Every reason <see cref="OathbreakerUnaskedMove(CardDefinition, bool)"/> finds, in the order it finds them (the census).</summary>
    public IReadOnlyList<string> OathbreakerUnaskedMoves(CardDefinition definition, bool isOathbreaker = false) =>
        OathbreakerUnaskedMoves(definition, isOathbreaker, PlainOathbreakerReach()).ToArray();

    private OathbreakerReach? _plainOathbreakerReach;
    private MagicCardPool? _plainOathbreakerReachPool;

    /// <summary>The reach without a match: any planeswalker of the pool without another card type, nothing animating it.</summary>
    private OathbreakerReach PlainOathbreakerReach()
    {
        if (_plainOathbreakerReach is null || !ReferenceEquals(_plainOathbreakerReachPool, _pool))
        {
            _plainOathbreakerReach = OathbreakerReach.Plain(_pool.Definitions);
            _plainOathbreakerReachPool = _pool;
        }
        return _plainOathbreakerReach;
    }

    /// <summary>The reasons this card could move one of the reachable Oathbreakers without first asking its owner.</summary>
    internal IEnumerable<string> OathbreakerUnaskedMoves(CardDefinition definition, bool isOathbreaker, OathbreakerReach reach)
    {
        var text = MagicTeamCardGate.RulesText(definition);
        foreach (Match match in MovingCost().Matches(text))
        {
            var cost = match.Groups["cost"].Value.Trim();
            if (CostCouldMoveAnOathbreaker(cost, text, reach))
                yield return cost;
        }
        // A random discard is picked in advance only when no earlier cost of the same payment changes the hand.
        foreach (var activated in _pool.GetActivatedAbilities(definition))
            if (activated.Costs.Any(cost => cost is RandomDiscardCost) && !PaysPlainRandomDiscard(activated))
                yield return "discard a card at random";
        var abilities = new List<ICardAbility> { _pool.SpellProgramFor(definition) };
        abilities.AddRange(_pool.GetActivatedAbilities(definition));
        abilities.AddRange(_pool.GetTriggeredAbilities(definition));
        foreach (var ability in abilities)
        {
            if (IsAskedCommanderProgram(ability))
                continue;
            var heldNested = HeldNestedInstructions(ability);
            foreach (var (instruction, top) in ProgramInstructions(ability.Effects))
            {
                if (heldNested.Contains(instruction))
                    continue;
                var name = instruction.GetType().Name;
                if (!Movers.Contains(name) && !MoverWord().IsMatch(name) || BattlefieldOnly.Contains(name)
                    || top && IsAskedInstruction(instruction) || IsAskedAnywhere(instruction) || SelfOnly.Contains(name) && !isOathbreaker
                    // "Sacrifice ~ unless you <pay with cards>": the payment is a held choice; the sacrifice moves the card itself.
                    || top && instruction is SacrificeUnlessCardsEffect { AtRandom: false } && !isOathbreaker
                    || CannotMoveAnOathbreaker(instruction, ability, definition, isOathbreaker, reach))
                    continue;
                yield return name;
            }
        }
    }

    /// <summary>
    /// Whether exploit's or devour's sacrifice can move an Oathbreaker: by the creature (or, "devour artifact", the artifact)
    /// an Oathbreaker of the match can be. Every cost proper is asked before it is paid (<see cref="MovingCost"/>).
    /// </summary>
    private static bool CostCouldMoveAnOathbreaker(string cost, string text, OathbreakerReach reach) => cost switch
    {
        "exploit" => reach.CouldBePermanent("creature"),
        "devour" => reach.CouldBePermanent(text.Contains("devour artifact", StringComparison.Ordinal) ? "artifact" : "creature"),
        _ => false,
    };

    /// <summary>A top-level instruction whose moves are planned (<see cref="Asked"/>, a draw by a player the planner reads).</summary>
    private static bool IsAskedInstruction(IEffect instruction) => instruction switch
    {
        DrawCardsEffect draw => IsPlannableDraw(draw),
        TargetPlayerProxyEffect proxy => IsPlannableProxy(proxy),
        // An optional sacrifice is always asked (a mandatory one with one choice is applied unasked, AutoSingle).
        SacrificeOwnPermanentEffect { Optional: true } => true,
        // Only the shuffle is planned: Timetwister's and Winds of Change's draws after it are not (ShuffleIntoLibraryEffect).
        ShuffleIntoLibraryEffect shuffle => !shuffle.DrawsAfterShuffle,
        _ => Asked.Contains(instruction.GetType().Name)
            // Oathbreaker 906.10's hand, library and graveyard classes (MagicRules.OathbreakerZoneMoves.cs).
            || OathbreakerPlanned.Contains(instruction.GetType().Name) || OathbreakerHeldAtTop.Contains(instruction.GetType().Name),
    };

    /// <summary>
    /// Nested instructions asked through their parent's held choice (MagicRules.OathbreakerZoneMoves.cs): the only instruction of
    /// an optional trigger, planned after its yes; and the draw that follows "you may discard a card. If you do, ...".
    /// </summary>
    private static HashSet<IEffect> HeldNestedInstructions(ICardAbility ability)
    {
        var held = new HashSet<IEffect>(ReferenceEqualityComparer.Instance);
        if (ability is TriggeredAbility && OptionalTriggerChoice.Of(ability) is { Inner: [var only] }
            && OathbreakerPlannedWhenOptional.Contains(only.GetType().Name) && (only is not DrawCardsEffect draw || IsPlannableDraw(draw)))
            held.Add(only);
        foreach (var instruction in OrderedEffects(ability.Effects))
            if (FollowUpOfHeldChoice(instruction) is [DrawCardsEffect { Who: null, Value: StaticValue } follow])
                held.Add(follow);
        // A plain search's selection is held (IsPlainHeldEntrySearch); FinishSearch reads the program's first instruction.
        if (ability.Effects is [EntryLibrarySearchEffect first, ..] && IsPlainHeldEntrySearch(first))
            held.Add(first);
        // MayEffect's question is answered by no handler (its Antworte is never called): what it nests never runs.
        foreach (var may in EveryInstruction(ability.Effects).OfType<MayEffect>())
            foreach (var nested in EveryInstruction(may.IfDo is null ? [may.MayDo] : [may.MayDo, may.IfDo]))
                held.Add(nested);
        return held;
    }

    /// <summary>The program a held "you may discard a card / sacrifice a permanent. If you do, ..." runs after its choice.</summary>
    internal static IReadOnlyList<IEffect>? FollowUpOfHeldChoice(IEffect instruction) => instruction switch
    {
        MayDiscardThenEffect discard => discard.Then,
        SacrificeOwnPermanentEffect { Optional: true } sacrifice => sacrifice.Then,
        _ => null,
    };

    /// <summary>
    /// A counter whose card leaves the stack when a player next receives priority, wherever the counter sits in its program:
    /// that move is asked by the <c>GivePriority</c> hook (AskCounteredOathbreakerBeforeMove).
    /// </summary>
    private static bool IsAskedAnywhere(IEffect instruction) =>
        instruction is CounterTargetSpellEffect { RetiresImmediately: false } or CounterUntapLandsEffect or DiscardEffect
            // A search always asks its own SearchRequest (or Enduring Ideal's, onto the battlefield), whose answer is held.
            or SearchLibraryEffect
            // Records a draw that its registered trigger makes later, as a planned top-level draw (NextUpkeepCantripRecipe.Trigger).
            or DelayedDrawEffect { NextTurn: true };

    /// <summary>A program whose CR 903.9b question the module asks itself before its move (MagicRules.CommanderHandReturns.cs).</summary>
    private static bool IsAskedCommanderProgram(ICardAbility ability) =>
        IsCommanderLibraryEntryProgram(ability) || UpToTwoGraveyardReturnRecipe.IsProgram(ability)
        || OwnGraveyardLibraryTopRecipe.IsProgram(ability) || BrackishBlunderRecipe.IsProgram(ability)
        || AetherSpellbombRecipe.IsBounce(ability) || MemorialDrawAndTokensRecipe.IsFollyActivation(ability)
        || GraveyardSalvageLandRecipe.IsSalvageActivation(ability) || PublicLandAndGraveyardActivationRecipe.IsRevel(ability);

    /// <summary>Every instruction of a program, nested ones included (OathbreakerReach reads the animations of a match with it).</summary>
    internal static IEnumerable<IEffect> EveryInstruction(IEnumerable<IEffect> program) =>
        ProgramInstructions(program).Select(entry => entry.Instruction);

    /// <summary>Every instruction of a program: the top ones as they run, then everything nested in them, depth first.</summary>
    private static IEnumerable<(IEffect Instruction, bool Top)> ProgramInstructions(IEnumerable<IEffect> program)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var instruction in OrderedEffects(program))
        {
            yield return (instruction, true);
            // A planned "its controller draws" instruction is planned with its inner draws (MovesOf), and "that player sacrifices
            // a permanent" with the edict it resolves.
            if (instruction is TargetPlayerProxyEffect proxy && IsPlannableProxy(proxy) || instruction is EventPlayerSacrificeEffect)
                continue;
            foreach (var nested in NestedInstructions(instruction, seen, 0))
                yield return (nested, false);
        }
    }

    private static IEnumerable<IEffect> NestedInstructions(object node, HashSet<object> seen, int depth)
    {
        if (depth > 8 || !seen.Add(node))
            yield break;
        for (var type = node.GetType(); type is not null && type != typeof(object); type = type.BaseType)
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                var value = field.GetValue(node);
                foreach (var item in value is IEnumerable list and not string ? list.Cast<object?>() : [value])
                {
                    if (item is IEffect effect)
                    {
                        yield return effect;
                        foreach (var inner in NestedInstructions(effect, seen, depth + 1)) yield return inner;
                    }
                    else if (item is not null and not string && IsProgramHolder(item.GetType()))
                        foreach (var inner in NestedInstructions(item, seen, depth + 1)) yield return inner;
                }
            }
    }

    // Only the engine's own small program objects (modes, choices) are walked - never a card, the pool or a match.
    private static bool IsProgramHolder(Type type) => type.IsClass
        && type.Namespace is "TCGEngine.Games.Magic" or "TCGEngine.Core"
        && type != typeof(CardDefinition) && type != typeof(MagicCardPool) && !typeof(ICardAbility).IsAssignableFrom(type)
        && type != typeof(MatchState);

    /// <summary>
    /// Admission hook of <see cref="PreflightMatch"/> and <see cref="AdmitMatch"/>: an Oathbreaker match refuses a deck
    /// holding a card that could move an Oathbreaker without first asking its owner (906.10, exact or absent).
    /// </summary>
    private MatchAdmission? RefuseOathbreakerMoveMatch(MatchConfig config, IReadOnlyList<SeatDeck> seats)
    {
        if (MagicFormat.ByName(config.Options.GetValueOrDefault("format"))?.HasSignatureSpell != true)
            return null;
        // What the table's Oathbreakers can be, read from every deck at it (OathbreakerReach): an opponent's card can animate a
        // player's Oathbreaker.
        var oathbreakers = seats.Select(seat => _pool.GetCommanderDefinitionId(seat.DeckId) is { } id ? _pool.Find(id) : null)
            .OfType<CardDefinition>().ToArray();
        var reach = OathbreakerReach.For(_pool, oathbreakers,
            seats.SelectMany(seat => seat.Cards).Distinct(StringComparer.Ordinal).Select(id => _pool.Find(id)).OfType<CardDefinition>().Concat(oathbreakers));
        var diagnostics = new List<MatchAdmissionDiagnostic>();
        foreach (var seat in seats)
        {
            var oathbreaker = _pool.GetCommanderDefinitionId(seat.DeckId);
            foreach (var id in seat.Cards.Distinct(StringComparer.Ordinal))
                if (_pool.Find(id) is { } definition && OathbreakerUnaskedMoves(definition, id == oathbreaker, reach).Any())
                    diagnostics.Add(MatchAdmissionDiagnostic.ForDeck(seat.Seat, seat.DeckId,
                        $"{seat.Seat} ({seat.DisplayName}) deck '{seat.DeckId}': {definition.Name} could move an Oathbreaker without first asking its owner, which Oathbreaker matches do not run exactly yet."));
        }
        if (diagnostics.Count > 0)
            return MatchAdmission.Refuse(
                "The match was refused before it started: a deck contains a card that could move an Oathbreaker without first asking its owner whether to put it into the command zone (rules page 906.10).",
                diagnostics.ToArray());
        // Planechase: the planar deck's abilities are run by the module's own code, not read here, so only the planes listed
        // below as moving nothing an Oathbreaker can be are let in (an automatic deck holds every implemented plane).
        if (!MagicPlanechase.IsEnabled(config.Options))
            return null;
        var planes = MagicPlanechase.ParseSelection(config.Options.GetValueOrDefault(MagicPlanechase.PlanesOptionKey));
        foreach (var plane in (planes.Count == 0 ? MagicPlanechase.Implemented : planes).Distinct(StringComparer.Ordinal))
            if (!OathbreakerSafePlanes.Contains(plane) && !(OathbreakerCreaturePlanes.Contains(plane) && !reach.CouldBePermanent("creature")))
                diagnostics.Add(MatchAdmissionDiagnostic.ForMatch(
                    $"The planar deck: {plane} could move an Oathbreaker without first asking its owner, which Oathbreaker matches do not run exactly yet."));
        return diagnostics.Count == 0 ? null : MatchAdmission.Refuse(
            "The match was refused before it started: the planar deck contains a plane or phenomenon that could move an Oathbreaker without first asking its owner whether to put it into the command zone (rules page 906.10).",
            diagnostics.ToArray());
    }

    /// <summary>
    /// Implemented planes and phenomena (PlanechaseImplementation.Names) whose abilities put no card into a hand, a library, a
    /// graveyard or exile and change no card's types: counters, tokens, mana, life, damage (an Oathbreaker that dies of it is
    /// asked by the state-based action), keywords, a creature card put onto the battlefield and the rest on the bottom of the
    /// same library. Every other plane - a draw, a mill, a discard, a surveil, a return from a graveyard to a hand, a
    /// destruction of nonland permanents, and any plane added later - refuses an Oathbreaker match.
    /// </summary>
    internal static readonly HashSet<string> OathbreakerSafePlanes = new(StringComparer.Ordinal)
    {
        "Gavony", "Krosa", "Megaflora Jungle", "Naar Isle", "Spectrox Mines", "The Zephyr Maze", "UNIT Headquarters",
        "Ten Wizards Mountain", "Chaotic Aether", "Riptide Island", "Grove of the Dreampods",
    };

    /// <summary>Implemented planes whose only move is aimed at creatures: they refuse only a table whose Oathbreaker can be one.</summary>
    internal static readonly HashSet<string> OathbreakerCreaturePlanes = new(StringComparer.Ordinal)
    {
        "The Hippodrome", "The Fourth Sphere", "Planewide Disaster",
    };
}
