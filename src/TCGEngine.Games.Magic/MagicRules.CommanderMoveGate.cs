// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// CR 903.9b in a Commander-family match other than Oathbreaker: "If a commander would be put into its owner's hand or
/// library from anywhere, its owner may put it into the command zone instead." The module asks that question before the
/// move wherever it plans the move (MagicRules.CommanderMoveQuestions.cs and the module's own CR 903.9b programs); CR 903.9a's
/// graveyard and exile question is a state-based action and needs no plan. This census reads a card's programs for an
/// instruction that could put a commander into a hand or a library without that question - the list Commander's exact-or-absent
/// rule is measured with (Oathbreaker 906.10 has its own gate, MagicRules.OathbreakerMoveGate.cs, whose walk it shares).
/// </summary>
/// <remarks>
/// <para>
/// <b>Which instructions move into a hand or a library.</b> Every mover of <see cref="Movers"/> - and any class added later whose
/// name says it moves cards (<see cref="MoverWord"/>) - except the ones <see cref="NotHandOrLibraryMovers"/> lists, measured
/// from their sources: those put cards only into a graveyard, into exile or onto the battlefield, or reorder a library (no zone
/// change).
/// </para>
/// <para>
/// <b>Asked.</b> A hand or library mover passes as an instruction at the top of its program that the planner asks before it
/// runs (<see cref="CommanderAskedAtTop"/>), as a mover that asks the owner itself wherever it runs
/// (<see cref="CommanderAskingMovers"/>), as a move of the card itself when the card is not a commander (<see cref="SelfOnly"/>),
/// inside a program the module asks itself (<see cref="IsAskedCommanderProgram"/>), or when its subject cannot be a commander
/// (the reach of <see cref="OathbreakerReach"/>, built from the commanders a match can have).
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>
    /// Movers whose only moves are into a graveyard, into exile, onto the battlefield or within one library: CR 903.9b does not
    /// apply to them in a Commander match (measured from each class's Resolve and the requests it asks).
    /// </summary>
    internal static readonly HashSet<string> NotHandOrLibraryMovers = new(StringComparer.Ordinal)
    {
        "EachPlayerSacrificesAllColoredPermanentsEffect", "RemoveAllCountersAndExileTokensEffect",
        "DestroyAllCreaturesThatDealtDamageToYouThisTurnEffect", "MillTargetPlayerByControllerLifeEffect",
        // Onto the battlefield, or exile and back.
        "ArtifactReanimationEffect", "ReanimateTargetEffect", "ReturnGraveyardCreatureToBattlefieldEffect", "ReturnGraveyardCreatureWithConditionalCounterEffect", "ReturnDiedWithCounterEffect",
        "ReturnLinkedExileEffect", "ReturnLinkedExileToHandEffect", "PutLandFromHandChoiceEffect", "FlickerEffect", "BlinkEachEffect", "ExileUntilSourceLeavesEffect", "GraveyardReturnSweepEffect",
        "MayPutLandFromGraveyardOntoBattlefieldTappedEffect",
        "UpkeepInstruction",
        // Counters to a graveyard or exile (a countered commander spell is CR 903.9a's question).
        "CounterAndExileSpellEffect", "CounterSpellWithControllerFollowupEffect", "CounterTargetSpellEffect", "CounterUntapLandsEffect",
        // Destroy, sacrifice, discard: graveyards.
        "DeclineEntryLandPaymentEffect", "DefendingPlayerSacrificesEffect", "DepletionManaEffect", "DestroyBasiliskCounterpart", "DestroyEffect",
        "DestroyInstruction", "DestroySameNameEffect", "DestroyWithCharacteristicFollowupEffect", "DestroyWithFixedControllerDamageEffect", "DestroyWithLifeGainEffect",
        "DestroyWithLifeLossEffect", "DestroyWithManaValueLifeLossEffect", "DestroyWithToughnessLifeLossEffect", "DiscardAtRandomEffect",
        "DiscardEffect", "DiscardHandEffect", "TargetPlayerDiscardHandEffect", "DiscardUnlessAttackedThisTurnEffect", "TargetPlayerDiscardCountEffect", "EventPlayerDiscardHandEffect", "DoomsdayEffect", "EachOpponentDiscardEffect", "EachPlayerDiscardEffect", "EachPlayerSacrificeEffect", "EventObjectActionEffect",
        "HandPickChoiceEffect", "HandPickDiscardEffect", "Instruction", "MayDestroyPowerlessEffect", "RemoveCounterOrSacrificeEffect",
        "RemoveWithControllerTokenEffect", "SacrificeEffect", "SacrificeInstruction", "SacrificeNonblackEffect", "SacrificeOriginal",
        "SacrificeOwnPermanentEffect", "SacrificeSourceEffect", "SacrificeSpentMiningLandEffect", "SacrificeUnlessCastColorEffect", "SacrificeUnlessEscapedEffect",
        "WardCostEffect",
        // Mill, surveil, explore (a land card is the only one explore puts into a hand), impulse: a graveyard, exile or the same library.
        "DefendingPlayerEffect", "EntryExploreEffect", "EntryPlayerMillEffect", "EntrySelfMillEffect", "EventPlayerExilesTopEffect",
        "EventPlayerMillsEffect", "ExploreFinish", "ExploreSourceEffect", "ExploreArrivalEffect", "ExploreArrivalFinish", "ExploreTargetEffect", "ImpulseExileEffect", "MillSelfEffect",
        "MillStackControllerEffect", "MillTargetPlayerEffect", "PlayersMillEffect", "SelfMillTwoEffect", "SurveilChoiceEffect", "SurveilEffect", "SurveilOneEffect",
        "ThreeCardLibraryExileEffect", "MyrIncubatorSearchEffect", "RevealUntilCreatureOntoBattlefieldEffect",
        // Exile.
        "ExileAllGraveyardsEffect", "ExileBottomGraveyardCardEffect", "ExileEffect", "ExileGraveyardCardWithGrantEffect", "ExileGraveyardCreaturesAndGainLifeEffect",
        "ExileInstruction", "ExileOpponentGraveyardsEffect", "ExilePlayerHandAndGraveyardEffect", "ExileSelfSpellEffect",
        "ExileTargetGraveyardCreaturesAndGainLifeEffect", "ExileTargetPlayerGraveyardEffect", "ExileWithLifeEffect", "FilteredPermanentExileEffect",
        "FilteredPermanentSweepEffect", "ForetellEffect", "MadnessEffect", "ModalExileSweepEffect", "PlotEffect", "RelicGraveyardChoiceEffect",
        "SagaSelfExileEffect", "SuspendEffect", "SweepCreaturesEffect", "SweepSubtypePermanentsEffect", "SweepTypedPermanentsEffect",
        // Not in Movers, but named like one (MoverWord): exile, a sacrifice, damage by hand size.
        "ExileIfDiesThisTurnEffect", "ExileCreatureForControllerLifeEffect", "ExileCreatureForFixedControllerLifeEffect",
        "TargetPlayerSacrificeEffect", "ChosenHandDamage",
    };

    /// <summary>
    /// Hand and library movers asked before they run at the top of a resolving program in every Commander-family match: the
    /// classes <c>MovesOf</c> plans (Oathbreaker's planned classes included, through its default branch) and the module's own
    /// CR 903.9b questions of a countered spell's new zone (MagicRules.CounterSpellDestinations.cs) and of Brainstorm's cards
    /// (HandLibraryTopRequest.Commander.cs).
    /// </summary>
    internal static readonly HashSet<string> CommanderAskedAtTop = new(StringComparer.Ordinal)
    {
        "ReturnToHandEffect", "ReturnAllToHandEffect", "ReturnTwoPermanentsToOwnersHandsEffect", "ReturnSourceToHandEffect", "ReturnSourceToOwnersHandEffect", "ReturnSpellToHandEffect", "ReturnSpellOrCreatureToHandEffect",
        "RevealUntilNonlandToHandEffect", "PutAllCreaturesOnBottomOfOwnersLibrariesEffect", "PutTwoTargetLandsOnTopOfOwnersLibrariesEffect",
        "ShuffleGraveyardIntoLibraryEffect", "ShuffleTargetGraveyardIntoLibraryEffect", "DrawTargetPlayerEffect", "DrawEachPlayerEffect", "DrawStackControllerEffect", "ChaosWarpEffect",
        "GainLifeAndShuffleGraveyardEffect", "GraveyardTargetToLibraryBottomEffect", "GraveyardTargetToLibraryTopEffect", "EventPlayerDrawEffect",
        "DrawEventAmountEffect", "EachPlayerWheelEffect", "HandWheelEffect", "OwnerShufflesGraveyardIntoLibraryEffect", "OwnerShufflesTargetIntoLibraryThenDrawsEffect",
        "CounterSpellDestinationEffect", "HandLibraryTopEffect",
    };

    /// <summary>
    /// Hand and library movers that ask the commander's owner themselves wherever they run: Command Beacon's question, the
    /// Unity look's (UnityLibraryChoiceEffect), the land returned to the top of a library (OptionalGraveyardLibraryTopEffect),
    /// ninjutsu's returned creature (a cost: the held action of MagicRules.OathbreakerCostMoves.cs asks before it is paid) and
    /// Nihil Spellbomb's paid draw (the module's spellbomb draw program, MagicRules.NihilSpellbombPayments.cs).
    /// </summary>
    internal static readonly HashSet<string> CommanderAskingMovers = new(StringComparer.Ordinal)
    {
        "CommandBeaconEffect", "UnityLibraryChoiceEffect", "OptionalGraveyardLibraryTopEffect", "NinjutsuEffect", "SpellbombDrawPaymentEffect",
    };

    /// <summary>
    /// Why this card could put a commander into its owner's hand or library without first asking its owner (the instruction
    /// classes, in the order found), in a Commander-family match whose commanders can be any commander of the pool.
    /// <paramref name="isCommander"/>: the card is the deck's commander, so its own moves count.
    /// </summary>
    public IReadOnlyList<string> CommanderUnaskedMoves(CardDefinition definition, bool isCommander = false) =>
        CommanderUnaskedMoves(definition, isCommander, PlainCommanderReach()).ToArray();

    private OathbreakerReach? _plainCommanderReach;
    private MagicCardPool? _plainCommanderReachPool;

    /// <summary>The reach without a match: every card of the pool that Commander or Brawl lets be a commander.</summary>
    private OathbreakerReach PlainCommanderReach()
    {
        if (_plainCommanderReach is null || !ReferenceEquals(_plainCommanderReachPool, _pool))
        {
            var commanders = _pool.Definitions.Where(card => CommanderDeckLegality.IsCommanderKind(MagicFormat.Commander, card)
                || MagicFormat.ByName("brawl") is { } brawl && CommanderDeckLegality.IsCommanderKind(brawl, card)).ToArray();
            _plainCommanderReach = OathbreakerReach.For(_pool, commanders, []);
            _plainCommanderReachPool = _pool;
        }
        return _plainCommanderReach;
    }

    internal IEnumerable<string> CommanderUnaskedMoves(CardDefinition definition, bool isCommander, OathbreakerReach reach)
    {
        var abilities = new List<ICardAbility> { _pool.SpellProgramFor(definition) };
        abilities.AddRange(_pool.GetActivatedAbilities(definition));
        abilities.AddRange(_pool.GetTriggeredAbilities(definition));
        foreach (var ability in abilities)
        {
            if (IsAskedCommanderProgram(ability))
                continue;
            // The held answers of a Commander match: the only instruction of an optional trigger ("you may draw"), the draw
            // after "you may discard", a plain search's selection.
            var heldNested = HeldNestedInstructions(ability);
            foreach (var (instruction, top) in ProgramInstructions(ability.Effects))
            {
                var name = instruction.GetType().Name;
                if (heldNested.Contains(instruction) || NotHandOrLibraryMovers.Contains(name) || !Movers.Contains(name) && !MoverWord().IsMatch(name)
                    || BattlefieldOnly.Contains(name) || CommanderAskingMovers.Contains(name)
                    || top && IsCommanderAskedInstruction(instruction) || IsAskedAnywhere(instruction)
                    || SelfOnly.Contains(name) && !isCommander
                    || CannotPutACommanderIntoAHandOrLibrary(instruction, ability, definition, isCommander, reach))
                    continue;
                yield return name;
            }
        }
    }

    /// <summary>A top-level instruction the planner asks before it runs in a Commander-family match.</summary>
    private static bool IsCommanderAskedInstruction(IEffect instruction) => instruction switch
    {
        DrawCardsEffect draw => IsPlannableDraw(draw),
        TargetPlayerProxyEffect proxy => IsPlannableProxy(proxy),
        // Timetwister and Winds of Change draw after their shuffle, in the same instruction: only the shuffle is planned.
        ShuffleIntoLibraryEffect shuffle => !shuffle.DrawsAfterShuffle,
        // A held choice at the top of its program (a pick from the top, the draw after "you may discard", a payment of
        // "sacrifice it unless"): its answer is held until the commander's owner answered (MagicRules.OathbreakerZoneMoves.cs).
        SacrificeUnlessCardsEffect { AtRandom: false } => true,
        _ => CommanderAskedAtTop.Contains(instruction.GetType().Name) || OathbreakerHeldAtTop.Contains(instruction.GetType().Name),
    };

    /// <summary>
    /// Whether this hand or library mover can never put a commander of the reach into a hand or a library: the reach reading
    /// Oathbreaker's gate uses (<see cref="CannotMoveAnOathbreaker"/>), and the forms that move only into a graveyard, exile or
    /// onto the battlefield.
    /// </summary>
    private static bool CannotPutACommanderIntoAHandOrLibrary(IEffect instruction, ICardAbility ability, CardDefinition card, bool isCommander,
        OathbreakerReach reach) => instruction switch
    {
        SubjectGroupEffect group => group.Kind != SubjectGroup.Kind.Bounce || !reach.CouldBePermanent(group.Subject),
        PartnerEffect partner => partner.Action is not (PartnerAction.ReturnAtEndOfCombat or PartnerAction.MoveTop)
            || !reach.CouldBePermanent("creature"),
        SacrificeUnlessCardsEffect unless => unless.Cost.Mode != SelectedCardsMode.Return
            || !reach.CouldBePermanent(unless.Cost.Filter),
        EntryLibrarySearchEffect search => !search.SplitToHand
            && EntryLibrarySearchRequest.QuestionDestination(search, PlayerId.None, selecting: true, placing: false) is not null
            || CannotMoveAnOathbreaker(instruction, ability, card, isCommander, reach),
        _ => CannotMoveAnOathbreaker(instruction, ability, card, isCommander, reach),
    };
}
