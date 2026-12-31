// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Oathbreaker 906.10 for the hand, library and graveyard classes: an Oathbreaker reaches a hand, a library or a graveyard
/// only after its owner declined the command zone, and from there it can be discarded, milled, surveilled, exiled, drawn or
/// put into a library. Each such move is asked before it happens, bound like MagicRules.CommanderMoveQuestions.cs and with
/// its questions (the same four sentences), in one of two ways:
/// <list type="bullet">
/// <item><b>Planned</b> (<see cref="OathbreakerPlanned"/>): the instruction's moves are known before it runs - the top cards
/// of a library, a target card - so <c>MovesOf</c> lists them and the owner is asked before the instruction.</item>
/// <item><b>Held</b> (<see cref="OathbreakerHeldAtTop"/>, <see cref="OathbreakerHeldAnywhere"/>): the moves follow a choice
/// (which card to discard, which surveilled card goes to the graveyard). The choice's answer is held, the owner is asked,
/// and the held answer is then applied exactly as it was given (<see cref="HeldChoiceMoves"/> reads what it moves the way
/// each choice's own Apply moves it).</item>
/// </list>
/// A Commander-family match runs the held answers too, for the moves CR 903.9b replaces there - into a hand or a library: a
/// cast's payment whose card costs return a commander (sneak, web-slinging), a search, a pick from the top, "you may draw", the
/// draw after "you may discard" - and asks with the Commander question. Duels are untouched.
/// </summary>
public sealed partial class MagicRules
{
    /// <summary>Instruction classes whose moves an Oathbreaker match plans before they run, at the top of a resolving program.</summary>
    internal static readonly HashSet<string> OathbreakerPlanned = new(StringComparer.Ordinal)
    {
        "ImpulseExileEffect", "GraveyardTargetToLibraryBottomEffect", "GraveyardTargetToLibraryTopEffect", "MillTargetPlayerEffect",
        "EntryPlayerMillEffect", "EntrySelfMillEffect", "EventPlayerExilesTopEffect", "EventPlayerDrawEffect", "DrawEventAmountEffect",
        "EachPlayerWheelEffect", "HandWheelEffect",
        // A forced pick (one eligible card) is discarded at once; two or more ask the caster, whose answer is held.
        "HandPickDiscardEffect",
        // An edict's forced sacrifices are planned; a player who chooses answers a SacrificeRequest, whose answer is held.
        "EachPlayerSacrificeEffect", "EventPlayerSacrificeEffect", "DefendingPlayerSacrificesEffect",
        // The Eldrazi titans' "its owner shuffles their graveyard into their library".
        "OwnerShufflesGraveyardIntoLibraryEffect",
        // All Is Dust: every colored permanent is sacrificed; each designated Oathbreaker among them is asked first.
        "EachPlayerSacrificesAllColoredPermanentsEffect",
        // Treasure Hunt: all cards revealed up to the first nonland are planned into the hand.
        "RevealUntilNonlandToHandEffect",
        // Hallowed Burial: every creature put on the bottom of its owner's library is planned.
        "PutAllCreaturesOnBottomOfOwnersLibrariesEffect",
        // Retaliate: every creature that dealt damage to the spell's controller this turn is planned to be destroyed.
        "DestroyAllCreaturesThatDealtDamageToYouThisTurnEffect",
        // Space-Time Anomaly: the target player's milled cards are planned as it resolves.
        "MillTargetPlayerByControllerLifeEffect",
    };

    /// <summary>
    /// Classes whose moves are planned when they are the only instruction of an optional trigger ("you may draw a card"): the
    /// owner is asked right after the controller says yes, before the instruction runs (<see cref="HeldChoiceMoves"/>).
    /// </summary>
    internal static readonly HashSet<string> OathbreakerPlannedWhenOptional = new(StringComparer.Ordinal)
    {
        "DrawCardsEffect", "MillSelfEffect", "PlayersMillEffect", "ImpulseExileEffect", "EntrySelfMillEffect",
    };

    /// <summary>
    /// Instruction classes whose moves follow a choice that is held (<see cref="HeldChoiceMoves"/>) when they run at the top of
    /// a resolving program: the program's own question (SurveilChoice, SurveilOneRequest, ResolutionChoice) is the choice.
    /// </summary>
    internal static readonly HashSet<string> OathbreakerHeldAtTop = new(StringComparer.Ordinal)
    {
        "SurveilEffect", "SurveilOneEffect", "SurveilChoiceEffect", "MayDiscardThenEffect", "TopCardsPickEffect",
        // Ward's "discard a card" asks the targeting player; the discarded card's owner is asked after the choice.
        "WardCostEffect",
        // See Beyond: "shuffle a card from your hand into your library" is a held choice (HeldMoves).
        "ShuffleOneCardFromHandIntoLibraryEffect",
        // Chart a Course: the discard after the draw is a held choice (HeldMoves).
        "DiscardUnlessAttackedThisTurnEffect",
        // Mind Sludge: the targeted player's discard is a held choice (HeldMoves).
        "TargetPlayerDiscardCountEffect",
        // Forget: the targeted player's discard is held; the cards drawn after it are planned by MovesOf.
        "TargetPlayerDiscardThenDrawEffect",
        // Optional graveyard returns: the chosen card moves after its held choice.
        "OptionalGraveyardReturnEffect",
    };

    /// <summary>
    /// Instruction classes whose moves follow a held choice wherever they run: a discard always asks its own DiscardRequest; a
    /// next-upkeep draw only records the draw, which its registered trigger makes as a planned instruction later.
    /// </summary>
    internal static readonly HashSet<string> OathbreakerHeldAnywhere = new(StringComparer.Ordinal)
    {
        "DiscardEffect", "DelayedDrawEffect", "SearchLibraryEffect",
    };

    // ------------------------------------------------------------------ planned: the moves are known before the instruction

    /// <summary>
    /// <c>MovesOf</c> for the classes of <see cref="OathbreakerPlanned"/> in an Oathbreaker match: every card the instruction
    /// puts into a hand, a library, a graveyard or exile, read from the current state as each class's Resolve reads it.
    /// </summary>
    private IEnumerable<(CardInstance Card, ZoneKind To)> OathbreakerZoneMovesOf(MatchState state, StackEntry entry, IEffect effect)
    {
        var resolution = entry.Resolution;
        var controller = entry.Controller;
        IEnumerable<(CardInstance, ZoneKind)> Top(PlayerId? owner, int count, ZoneKind to) =>
            owner is { } player && state.TryGetPlayer(player, out var seat) && !seat.HasLost
                ? state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Select(id => state.Cards.TryGet(id)).OfType<CardInstance>()
                    .Where(card => !card.IsToken).Take(Math.Max(0, count)).Select(card => (card, to))
                : [];
        var target = resolution.Targets.Count > 0 && resolution.Targets[0].IsValid ? state.Cards.TryGet(resolution.Targets[0]) : null;
        PlayerId? targetPlayer = resolution.PlayerTargets.Count > 0 && state.TryGetPlayer(resolution.PlayerTargets[0], out var targeted)
            && !targeted.HasLost ? targeted.Id : null;
        PlayerId? EventPlayerOfEntry() => EventPlayer.Of(new EffectContext(state, controller, resolution, NullRuntime.Instance));
        IEnumerable<(CardInstance, ZoneKind)> Hand(PlayerId player) =>
            state.Cards.InZone(ZoneId.Of(ZoneKind.Hand, player)).Where(card => !card.IsToken).Select(card => (card, ZoneKind.Graveyard));
        // An edict sacrifices at once everything a player controls that it describes when that is no more than it asks for; a
        // player with more is asked which (a SacrificeRequest, whose answer is held: HeldChoiceMoves).
        IEnumerable<(CardInstance, ZoneKind)> Edict(EachPlayerSacrificeEffect edict) =>
            edict.Choosers(new EffectContext(state, controller, resolution, NullRuntime.Instance), edict.OpponentsOnly ? OpponentsOf(state, controller) : [])
                .Where(chooser => chooser.Permanents.Length <= edict.Count)
                .SelectMany(chooser => chooser.Permanents.Select(card => (card, ZoneKind.Graveyard))).ToArray();

        switch (effect)
        {
            // "Exile the top N cards of your library. You may play them ..." (ImpulseExileEffect.Resolve).
            case ImpulseExileEffect impulse:
                return Top(controller, impulse.Count, ZoneKind.Exile);
            // "Put target card from a graveyard on the bottom / on top of its owner's library."
            case GraveyardTargetToLibraryBottomEffect or GraveyardTargetToLibraryTopEffect when target is { Zone.Kind: ZoneKind.Graveyard }:
                return [(target, ZoneKind.Library)];
            case MillTargetPlayerEffect mill when targetPlayer is { } milled:
                var library = MillTargetPlayerEffect.LibraryCards(state, milled);
                return Top(milled, mill.CountsControlledLoci ? CountBattlefieldLoci.Count(state, resolution.Controller)
                    : mill.Count ?? library.Length / 2, ZoneKind.Graveyard);
            case EntryPlayerMillEffect mill when targetPlayer is { } milled:
                return Top(milled, mill.Count, ZoneKind.Graveyard);
            case EntrySelfMillEffect mill:
                return Top(controller, mill.Count, ZoneKind.Graveyard);
            case EventPlayerExilesTopEffect when EventPlayerOfEntry() is { } exiling:
                return Top(exiling, 1, ZoneKind.Exile);
            case EventPlayerDrawEffect draw when EventPlayerOfEntry() is { } drawing:
                return Top(drawing, draw.Count, ZoneKind.Hand);
            case DrawEventAmountEffect when EventAmount.Of(resolution) is > 0 and var amount:
                return Top(controller, amount, ZoneKind.Hand);
            // "You choose a card from it. That player discards that card.": with one eligible card there is nothing to choose.
            case HandPickDiscardEffect pick when targetPlayer is { } revealing
                && HandPickDiscardRequest.OptionsFor(state, revealing, pick.Filter) is [{ Card: { } forced }]
                && state.Cards.TryGet(forced) is { } discarded:
                return [(discarded, ZoneKind.Graveyard)];
            // Forget: "target player discards N cards, then draws as many cards as they discarded this way". The number
            // drawn is the number of cards the targeted player's hand can supply (capped at N); the discard itself follows
            // the choice and is held (HeldMoves).
            case TargetPlayerDiscardThenDrawEffect forget when targetPlayer is { } forgetting:
                var handCount = state.Zone(ZoneId.Of(ZoneKind.Hand, forgetting)).Order
                    .Count(id => state.Cards.TryGet(id) is { IsToken: false });
                return Top(forgetting, Math.Min(forget.Count, handCount), ZoneKind.Hand);
            // "Each player discards their hand, then draws N cards": every hand, then the top of every library (the discard
            // leaves the libraries as they are).
            case EachPlayerWheelEffect wheel:
            {
                var players = state.Players.Where(player => !player.HasLost).Select(player => player.Id).ToArray();
                return players.SelectMany(player => Hand(player)).Concat(wheel.Draw > 0
                    ? players.SelectMany(player => Top(player, wheel.Draw, ZoneKind.Hand)) : []).ToArray();
            }
            case HandWheelEffect wheel:
            {
                var order = wheel.ControllerOnly ? [controller] : state.TurnOrder.ToArray();
                var discarded = order.ToDictionary(player => player, player => Hand(player).Count());
                var greatest = discarded.Values.DefaultIfEmpty(0).Max();
                return order.SelectMany(player => Hand(player)).Concat(order.SelectMany(player => Top(player, wheel.Draw switch
                {
                    HandWheelDraw.Seven => 7,
                    HandWheelDraw.GreatestDiscarded => greatest,
                    HandWheelDraw.SameAsOwn => discarded[player],
                    HandWheelDraw.Fixed => wheel.FixedDraw,
                    _ => Math.Max(0, discarded[player] - 1),
                }, ZoneKind.Hand))).ToArray();
            }
            // "Each player sacrifices a permanent." / "that player sacrifices a permanent" (EachPlayerSacrificeEffect.Resolve).
            case EachPlayerSacrificeEffect edict:
                return Edict(edict);
            case EventPlayerSacrificeEffect witness:
                return Edict(witness.Edict);
            // Annihilator: "defending player sacrifices N permanents" (DefendingPlayerSacrificesEffect.Resolve): N or fewer, all of them.
            case DefendingPlayerSacrificesEffect annihilator
                when DefendingPlayer.Of(new EffectContext(state, controller, resolution, NullRuntime.Instance)) is { IsValid: true } defending
                && state.TryGetPlayer(defending, out var defender) && !defender.HasLost:
            {
                var permanents = state.Zone(ZoneId.Battlefield).Order.Select(id => state.Cards.Get(id))
                    .Where(card => card.Controller == defending && card.Zone.Kind == ZoneKind.Battlefield).ToArray();
                return permanents.Length > 0 && permanents.Length <= annihilator.Count
                    ? permanents.Select(card => (card, ZoneKind.Graveyard)).ToArray() : [];
            }
            // "When ~ is put into a graveyard from anywhere, its owner shuffles their graveyard into their library."
            // (OwnerShufflesGraveyardIntoLibraryEffect.Resolve: every card of the owner's graveyard, then the shuffle.)
            case OwnerShufflesGraveyardIntoLibraryEffect when state.Cards.TryGet(resolution.Source) is { } shuffler:
                return state.Zone(ZoneId.Of(ZoneKind.Graveyard, shuffler.Owner)).Order.Select(id => state.Cards.TryGet(id))
                    .OfType<CardInstance>().Select(card => (card, ZoneKind.Library)).ToArray();
            default:
                return [];
        }
    }

    // ------------------------------------------------------------------ held: the moves follow a choice

    private const string OathbreakerHeldMovePrefix = "magic.oathbreaker.held-move:";

    /// <summary>
    /// The choice whose answer was just held: the engine closes an applied answer's question after <see cref="Execute"/>, so
    /// the first state-based check of the same engine call opens it again behind its Oathbreaker question
    /// (<see cref="ReopenHeldOathbreakerChoice"/>). Never outlives that call, so no snapshot sees it.
    /// </summary>
    private DecisionRequest? _heldChoiceToReopen;

    private static bool IsOathbreakerHeldMoveQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(OathbreakerHeldMovePrefix, StringComparison.Ordinal) == true;

    /// <summary>The held choice, the card it moves and where, the card's zone-move version, the resolution, the held answer.</summary>
    private readonly record struct OathbreakerHeldMove(DecisionId Choice, CardInstanceId Card, long Version, ZoneKind To, long Resolution,
        int[] Selected);

    private static string OathbreakerHeldMoveKey(OathbreakerHeldMove move) => FormattableString.Invariant(
        $"{OathbreakerHeldMovePrefix}{move.Choice.Value}:{move.Card.Value}:{move.Version}:{(int)move.To}:{move.Resolution}:{string.Join(',', move.Selected)}");

    private static bool TryReadOathbreakerHeldMove(DecisionRequest request, out OathbreakerHeldMove move)
    {
        move = default;
        return IsOathbreakerHeldMoveQuestion(request) && TryReadOathbreakerHeldMove(request.AbilityId!, out move);
    }

    /// <summary>The held move a question key names (also read from a saved match, MagicRules.HeldQuestionSnapshots.cs).</summary>
    private static bool TryReadOathbreakerHeldMove(string key, out OathbreakerHeldMove move)
    {
        move = default;
        if (!key.StartsWith(OathbreakerHeldMovePrefix, StringComparison.Ordinal)) return false;
        var fields = key[OathbreakerHeldMovePrefix.Length..].Split(':');
        if (fields.Length != 6
            || !long.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var choice) || choice <= 0
            || !long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var card) || card <= 0
            || !long.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            || !int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out var zone)
            || (ZoneKind)zone is not (ZoneKind.Hand or ZoneKind.Library or ZoneKind.Graveyard or ZoneKind.Exile)
            || !long.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out var resolution))
            return false;
        var selected = new List<int>();
        foreach (var index in fields[5].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || selected.Contains(value)) return false;
            selected.Add(value);
        }
        move = new OathbreakerHeldMove(new DecisionId(choice), new CardInstanceId(card), version, (ZoneKind)zone, resolution, [.. selected]);
        return key == OathbreakerHeldMoveKey(move);
    }

    /// <summary>
    /// The cards an answer to a choice puts into a hand, a library, a graveyard or exile, as the choice's own Apply moves them:
    /// a discard (DiscardRequest.Apply, cleanup's included), a surveil (SurveilOneRequest.Apply, ApplySurveil) and a choice
    /// that ends a program (ResolutionChoiceEffect.HeldMoves). Empty for every other choice.
    /// </summary>
    private IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldChoiceMoves(MatchState state, DecisionRequest choice, IReadOnlyList<string> selected)
    {
        // A cast's payment question: paying it pays the spell's card costs (MagicRules.OathbreakerCostMoves.cs); a refusal pays nothing.
        if (choice.Kind == DecisionKind.PayMana && _unpaidSpells.TryGetValue(choice.Id, out var unpaid))
            return selected is [var paid] && paid != DecisionOptions.Decline ? UnpaidSpellCostMoves(state, unpaid) : [];
        // "You may draw a card" (an optional trigger whose only instruction is planned): yes runs that instruction at once.
        if (OptionalTriggerChoice.IsChoice(choice))
            return selected is [OptionalTriggerChoice.Yes] && OptionalTriggerChoice.EntryFor(state, choice) is { } optional
                && OptionalTriggerChoice.Of(optional.Resolution.Ability) is { Inner: [var only] }
                && OathbreakerPlannedWhenOptional.Contains(only.GetType().Name)
                ? MovesOf(state, optional, only).Select(move => (move.Card.Id, move.To)).ToArray() : [];
        if (DiscardRequest.IsDiscard(choice))
            return selected.Select(id => choice.Options.FirstOrDefault(option => option.Id == id)?.Card).OfType<CardInstanceId>()
                .Select(card => (card, ZoneKind.Graveyard)).ToArray();
        // "Sacrifice N permanents." (SacrificeRequest.Apply: the chosen permanents to their owners' graveyards).
        if (SacrificeRequest.IsSacrifice(choice))
            return selected.Select(id => choice.Options.FirstOrDefault(option => option.Id == id)?.Card).OfType<CardInstanceId>()
                .Select(card => (card, ZoneKind.Graveyard)).ToArray();
        // "You choose a card from it. That player discards that card." (HandPickDiscardRequest.Apply: the chosen card is discarded;
        // its owner, not the chooser, is asked).
        if (HandPickDiscardRequest.IsPick(choice))
            return selected is [var picked] && choice.Options.FirstOrDefault(option => option.Id == picked)?.Card is { } card
                ? [(card, ZoneKind.Graveyard)] : [];
        // "Search your library for a card and put that card into your hand" (EntryLibrarySearchRequest.FinishSearch: the plain
        // search moves every selected card to its destination - the hand, the graveyard or exile).
        if (EntryLibrarySearchRequest.IsQuestion(choice) && EntryLibrarySearchRequest.IsSelecting(choice)
            && EntryLibrarySearchRequest.EntryFor(state, choice) is { Resolution.Ability.Effects: [EntryLibrarySearchEffect plain, ..] }
            && IsPlainHeldEntrySearch(plain))
            return EntryLibrarySearchRequest.QuestionDestination(plain, choice.Player, selecting: true, placing: false)?.Kind is var to
                && to is null or ZoneKind.Hand or ZoneKind.Graveyard or ZoneKind.Exile
                ? selected.Select(id => choice.Options.FirstOrDefault(option => option.Id == id)?.Card).OfType<CardInstanceId>()
                    .Select(card => (card, to ?? ZoneKind.Hand)).ToArray()
                : [];
        // "Search your library for a card, put it into your hand" (SearchRequest.Apply: every chosen card to MoveToZone).
        if (SearchRequest.IsSearch(choice))
            return choice.MoveToZone is { Kind: ZoneKind.Hand or ZoneKind.Graveyard or ZoneKind.Exile or ZoneKind.Library } searched
                ? selected.Select(id => choice.Options.FirstOrDefault(option => option.Id == id)?.Card).OfType<CardInstanceId>()
                    .Select(card => (card, searched.Kind)).ToArray()
                : [];
        if (SurveilOneRequest.IsSurveil(choice))
            return selected is ["graveyard"] && choice.Options.FirstOrDefault()?.Card is { } top ? [(top, ZoneKind.Graveyard)] : [];
        if (SurveilChoice.IsChoice(choice))
            return SurveilChoice.CurrentLook(state, choice) is { } looked && selected is [var placement]
                && SurveilChoice.Placements(looked.Length).FirstOrDefault(plan => plan.Id == placement) is { } plan
                ? plan.Graveyard.Select(index => (looked[index - 1], ZoneKind.Graveyard)).ToArray() : [];
        if (ResolutionChoice.IsChoice(choice) && ResolutionChoice.EntryFor(state, choice) is { } entry
            && ResolutionChoice.WaitingIn(state, entry, choice) is { } effect)
        {
            var moves = effect.HeldMoves(state, choice.Player, selected).ToList();
            // "You may discard a card / sacrifice a permanent. If you do, draw N cards.": the draw follows at once, and a discard
            // or a sacrifice leaves the library as it is (a program the module's own draw question asks keeps it).
            if (FollowUpOfHeldChoice(effect) is [DrawCardsEffect { Who: null, Value: StaticValue } draw]
                && selected.Count == 1 && !IsCommanderDrawReplacementProgram(entry))
                moves.AddRange(state.Zone(ZoneId.Of(ZoneKind.Library, choice.Player)).Order.Take(draw.Count).Select(card => (card, ZoneKind.Hand)));
            return moves;
        }
        return [];
    }

    /// <summary>
    /// A search FinishSearch finishes with one move per selected card (no split, no placement in the library, no battlefield,
    /// none of the searches with their own finish): the selection's answer can be held.
    /// </summary>
    internal static bool IsPlainHeldEntrySearch(EntryLibrarySearchEffect search) =>
        search.GetType() == typeof(EntryLibrarySearchEffect) && !search.SplitToHand && search.AtomicLibraryPlacementIndex is null
        && !search.ToLibraryTop && !search.ToBattlefield;

    /// <summary>The resolution a choice belongs to (an answer is bound to it), or zero for a choice outside one (cleanup).</summary>
    private long HeldChoiceResolution(MatchState state, DecisionRequest choice) =>
        (choice.Kind == DecisionKind.PayMana && _unpaidSpells.TryGetValue(choice.Id, out var unpaid)
            ? state.Stack.FirstOrDefault(entry => entry.Id == unpaid.Entry)
            : DiscardRequest.IsDiscard(choice)
            ? state.Stack.LastOrDefault() is { } top && choice.AbilityId == "discard:" + top.Resolution.Id.Value.ToString(CultureInfo.InvariantCulture) ? top : null
            : EntryLibrarySearchRequest.IsQuestion(choice) ? EntryLibrarySearchRequest.EntryFor(state, choice)
            : SearchRequest.IsSearch(choice)
            ? state.Stack.LastOrDefault() is { } searching && choice.AbilityId == SearchRequest.SearchKey(searching.Resolution) ? searching : null
            : HandPickDiscardRequest.IsPick(choice) ? HandPickDiscardRequest.EntryFor(state, choice)
            : SurveilOneRequest.IsSurveil(choice) ? SurveilOneRequest.EntryFor(state, choice)
            : SurveilChoice.IsChoice(choice) ? SurveilChoice.EntryFor(state, choice)
            : ResolutionChoice.IsChoice(choice) ? ResolutionChoice.EntryFor(state, choice)
            : OptionalTriggerChoice.IsChoice(choice) ? OptionalTriggerChoice.EntryFor(state, choice)
            : null)?.Resolution.Id.Value
        // An edict's question outlives its resolution: it is bound to the resolution its key names.
        ?? (SacrificeRequest.IsSacrifice(choice) && long.TryParse(choice.AbilityId!["sacrifice:".Length..], NumberStyles.None,
            CultureInfo.InvariantCulture, out var sacrificing) ? sacrificing : 0);

    private bool IsHeldByOathbreakerQuestion(MatchState state, DecisionId choice) =>
        state.PendingDecisions.Any(request => TryReadOathbreakerHeldMove(request, out var move) && move.Choice == choice);

    /// <summary>The first move of this answer that puts an Oathbreaker into a zone its owner has not answered for yet.</summary>
    private OathbreakerHeldMove? NextHeldOathbreakerMove(MatchState state, DecisionRequest choice, IReadOnlyList<string> selected)
    {
        if (Commander is not { } commander) return null;
        var moves = HeldChoiceMoves(state, choice, selected);
        var resolution = -1L;
        foreach (var (id, to) in moves)
        {
            if (state.Cards.TryGet(id) is not { IsToken: false } card || !commander.IsDesignatedCommander(id)
                || !state.TryGetPlayer(card.Owner, out var owner) || owner.HasLost || !IsReplaceableCommanderMove(to))
                continue;
            var version = _commanderReturnMoves.GetValueOrDefault(id);
            if (resolution < 0) resolution = HeldChoiceResolution(state, choice);
            if (_commanderMoveAnswers.TryGetValue(id, out var answer) && answer.Version == version && answer.To == to && answer.Resolution == resolution)
                continue;
            var indices = selected.Select(option => choice.Options.ToList().FindIndex(candidate => candidate.Id == option)).ToArray();
            if (indices.Any(index => index < 0) || indices.Distinct().Count() != indices.Length)
                return null;
            return new OathbreakerHeldMove(choice.Id, id, version, to, resolution, indices);
        }
        return null;
    }

    /// <summary>
    /// <c>Execute</c> hook (an answer to a question): an answer that would move an Oathbreaker its owner has not been asked
    /// about is held and the owner is asked first, one Oathbreaker at a time; the owner's answer then applies the held answer
    /// exactly as it was given. Returns true when it handled the answer (<see cref="LastDecisionResult"/> is set).
    /// </summary>
    private bool HoldsOathbreakerMove(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        if (Commander is null)
            return false;
        // A held cast or activation's question (MagicRules.OathbreakerCostMoves.cs).
        if (IsOathbreakerHeldActionQuestion(request))
        {
            LastDecisionResult = ApplyOathbreakerHeldAction(state, request, answer, runtime);
            return true;
        }
        if (IsOathbreakerHeldMoveQuestion(request))
        {
            LastDecisionResult = ApplyOathbreakerHeldMove(state, request, answer, runtime);
            return true;
        }
        // CR 903.9b outside Oathbreaker: the same held answers - a cast's payment (sneak's or web-slinging's returned creature),
        // a search, a pick from the top of a library, "you may draw", the draw after "you may discard", a card returned to pay
        // "sacrifice it unless" - ask a commander's owner before its hand or library move; NextHeldOathbreakerMove keeps only
        // the moves this match replaces (IsReplaceableCommanderMove: the hand and the library in a Commander match).
        if (request.Id != answer.Id || NextHeldOathbreakerMove(state, request, answer.SelectedOptionIds) is not { } move)
            return false;
        runtime.CreateDecision(CommanderMoveQuestion(runtime, state.Cards.Get(move.Card), move.To, OathbreakerHeldMoveKey(move)));
        _heldChoiceToReopen = request;
        LastDecisionResult = DecisionValidation.Ok;
        return true;
    }

    private bool IsBoundOathbreakerHeldMove(MatchState state, DecisionRequest question, out OathbreakerHeldMove move, out DecisionRequest? choice)
    {
        choice = null;
        if (!TryReadOathbreakerHeldMove(question, out move) || question.Kind != DecisionKind.YesNo || question.Options.Count != 2
            || !question.Options.Select(option => option.Id).SequenceEqual(new[] { CommanderMoveOption, DecisionOptions.Decline })
            || state.Cards.TryGet(move.Card) is not { IsToken: false } card || card.Owner != question.Player
            || !state.TryGetPlayer(question.Player, out var owner) || owner.HasLost
            || Commander?.IsDesignatedCommander(move.Card) != true || _commanderReturnMoves.GetValueOrDefault(move.Card) != move.Version
            || state.FindPendingDecision(move.Choice) is not { } held || IsOathbreakerHeldMoveQuestion(held)
            || move.Selected.Any(index => index >= held.Options.Count))
            return false;
        var (card2, to) = (move.Card, move.To);
        choice = held;
        return HeldChoiceResolution(state, held) == move.Resolution
            && HeldChoiceMoves(state, held, move.Selected.Select(index => held.Options[index].Id).ToArray()).Contains((card2, to));
    }

    private DecisionValidation ValidateOathbreakerHeldMove(MatchState state, DecisionRequest question, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(question, answer);
        if (!validation.Success) return validation;
        return IsBoundOathbreakerHeldMove(state, question, out _, out _)
            ? DecisionValidation.Ok
            : DecisionValidation.Fail("This command zone choice is no longer bound to its card and the choice that would move it.");
    }

    /// <summary>
    /// The owner answered: the answer is kept for the held move (consumed by ReplaceCommanderMoveDestination, as the fix lane's
    /// are), and the held answer is applied as it was given - closed afterwards as the engine closes an applied answer.
    /// </summary>
    private DecisionValidation ApplyOathbreakerHeldMove(MatchState state, DecisionRequest question, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateOathbreakerHeldMove(state, question, answer);
        if (!validation.Success) return validation;
        IsBoundOathbreakerHeldMove(state, question, out var move, out var choice);
        _commanderMoveAnswers[move.Card] = (move.Version, move.Resolution, move.To, answer.SelectedOptionIds[0] == CommanderMoveOption);
        state.RemovePendingDecision(question.Id);
        runtime.Emit(new DecisionMadeEvent(question.Id, question.Player, question.Kind.ToString()));
        var held = new DecisionAnswer(choice!.Id, move.Selected.Select(index => choice.Options[index].Id).ToArray());
        Execute(state, new ApplyDecisionAction(choice, held) { Player = choice.Player }, runtime);
        if (LastDecisionResult.Success)
            state.RemovePendingDecision(choice.Id);
        // An answer the choice did not use is not kept - unless the choice now waits on another Oathbreaker's question.
        if (!IsHeldByOathbreakerQuestion(state, choice.Id) && _commanderMoveAnswers.TryGetValue(move.Card, out var left)
            && left.Version == move.Version && left.Resolution == move.Resolution && left.To == move.To)
            _commanderMoveAnswers.Remove(move.Card);
        return DecisionValidation.Ok;
    }

    /// <summary>
    /// <c>ValidateDecisionAnswer</c> hook: an Oathbreaker or commander question must still be bound to its card and its held
    /// choice, and a choice whose answer is held waits for that question.
    /// </summary>
    private string? OathbreakerHeldMoveRefusal(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        if (Commander is null) return null;
        if (IsOathbreakerHeldActionQuestion(request))
            return ValidateOathbreakerHeldAction(state, request, answer) is { Success: false } refused ? refused.Error : null;
        if (IsOathbreakerHeldMoveQuestion(request))
            return ValidateOathbreakerHeldMove(state, request, answer) is { Success: false } failed ? failed.Error : null;
        // A cast or an activation held for its owner's answer comes first (a payment question open behind it waits).
        if (state.PendingDecisions.Any(IsOathbreakerHeldActionQuestion))
        {
            if (IsOathbreakerMatch) return "This choice waits for an Oathbreaker owner's command zone answer.";
            return "This choice waits for a commander owner's command zone answer.";
        }
        if (!IsHeldByOathbreakerQuestion(state, request.Id)) return null;
        if (IsOathbreakerMatch) return "This choice is already answered and waits for its Oathbreaker owner's command zone answer.";
        return "This choice is already answered and waits for its commander owner's command zone answer.";
    }

    /// <summary>
    /// State-based hook, first of all: the choice just held is open again right behind its Oathbreaker question (its owner
    /// answers that question first), and a question no longer bound to its card and held choice is dropped (the choice can
    /// then be answered again).
    /// </summary>
    private void ReopenHeldOathbreakerChoice(MatchState state)
    {
        if (_heldChoiceToReopen is { } choice)
        {
            _heldChoiceToReopen = null;
            var pending = state.PendingDecisions.ToList();
            var question = pending.FindIndex(request => TryReadOathbreakerHeldMove(request, out var move) && move.Choice == choice.Id);
            if (question >= 0 && state.FindPendingDecision(choice.Id) is null)
            {
                pending.Insert(question + 1, choice);
                state.ReplacePendingDecisions(pending);
            }
        }
        if (Commander is null) return;
        foreach (var request in state.PendingDecisions.Where(IsOathbreakerHeldMoveQuestion).ToArray())
            if (!IsBoundOathbreakerHeldMove(state, request, out _, out _))
                state.RemovePendingDecision(request.Id);
        DropUnboundOathbreakerHeldActions(state);
    }
}
