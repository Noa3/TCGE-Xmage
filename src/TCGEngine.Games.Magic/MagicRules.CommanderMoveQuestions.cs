// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The commander's command-zone replacement (CR 903.9b: its owner's hand or library) and the Oathbreaker's (oathbreakermtg.org
/// rules 906.10: hand, library, graveyard or exile), asked BEFORE the move - while it is pending - and bound to the card and
/// the move.
/// </summary>
/// <remarks>
/// <para>
/// <b>Before each instruction.</b> The engine cannot pause inside an instruction, so every instruction of a resolving
/// program is planned just before it runs (<see cref="PlannedMovesOf"/>, read from the current state, so whatever the
/// earlier instructions did is seen) and the owner of each designated commander it will put into a replaceable zone is
/// asked, one card at a time. The entry waits on the stack untouched and continues at that very instruction once
/// answered: the question's key carries the instruction's index in the whole program, so a snapshot taken while it waits
/// resumes at the same place. Each answer is bound to the card, its zone-move version, the destination and the
/// resolution; it is consumed by that move (<see cref="ReplaceCommanderMoveDestination"/>) and dropped once the
/// resolution has left the stack without making it.
/// </para>
/// <para>
/// <b>A countered spell</b> moves when a player next receives priority (CR 608.2b, <c>GivePriority</c>): in an Oathbreaker
/// match the hand-off waits on the owner's question, and the key carries the player who receives priority afterwards.
/// </para>
/// <para>
/// <b>What is planned</b> is the list in <see cref="MovesOf"/>; the moves that follow a choice (a search, a pick from the top,
/// "you may draw") are asked after the choice through its held answer (MagicRules.OathbreakerZoneMoves.cs); a move made
/// otherwise - another instruction class, an instruction nested in a choice the program asks first - is not asked. An
/// Oathbreaker match refuses every card that could make such a move (MagicRules.OathbreakerMoveGate.cs, exact or absent); in a
/// Commander match the census of MagicRules.CommanderMoveGate.cs lists the cards whose hand or library moves stay unasked,
/// while CR 903.9a's graveyard and exile question stays the state-based action it is. A cost is asked before the cast or
/// activation runs, in both (MagicRules.OathbreakerCostMoves.cs).
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    private const string CommanderMovePrefix = "magic.commander.move:";
    private const string CounteredCommanderMovePrefix = "magic.commander.countered-move:";
    private const string CommanderMoveOption = "magic.commander.move-to-command-zone";
    private const string CommanderMoveAnswerCounterPrefix = "magic.commander.move-answer:";

    /// <summary>Answers given before the card moved, until that move consumes them.</summary>
    private readonly Dictionary<CardInstanceId, (long Version, long Resolution, ZoneKind To, bool CommandZone)> _commanderMoveAnswers = new();

    /// <summary>
    /// An Oathbreaker whose owner chose exile before the move: its arrival there asks nothing more (906.10 is a replacement,
    /// answered once). The graveyard counterpart is the oath lane's <c>_oathbreakerDeclinedArrivals</c>. Consumed by the
    /// card's next arrival, which is the same engine move that read the answer.
    /// </summary>
    private readonly HashSet<CardInstanceId> _oathbreakerDeclinedExileArrivals = new();

    private static bool IsCommanderMoveQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(CommanderMovePrefix, StringComparison.Ordinal) == true
        || request.AbilityId?.StartsWith(CounteredCommanderMovePrefix, StringComparison.Ordinal) == true;

    private static string CommanderMoveKey(long resolution, CardInstanceId card, long version, ZoneKind to, int instruction) =>
        FormattableString.Invariant($"{CommanderMovePrefix}{resolution}:{card.Value}:{version}:{(int)to}:{instruction}");

    private static string CounteredCommanderMoveKey(long resolution, CardInstanceId card, long version, PlayerId next) =>
        FormattableString.Invariant($"{CounteredCommanderMovePrefix}{resolution}:{card.Value}:{version}:{next.Value}");

    /// <summary>Whether a designated commander's move into this zone is one its owner may replace in this match.</summary>
    private bool IsReplaceableCommanderMove(ZoneKind to) =>
        to is ZoneKind.Hand or ZoneKind.Library || IsOathbreakerMatch && to is ZoneKind.Graveyard or ZoneKind.Exile;

    // ------------------------------------------------------------------ what one instruction moves

    /// <summary>
    /// The designated commanders this one instruction of the entry's program will put into a zone their owner may replace,
    /// read from the current state, each card once. Empty for every instruction <see cref="MovesOf"/> does not list and for
    /// the programs whose CR 903.9b question the module already asks itself.
    /// </summary>
    private List<(CardInstance Card, ZoneKind To)> PlannedMovesOf(MatchState state, StackEntry entry, IEffect effect)
    {
        var planned = new List<(CardInstance Card, ZoneKind To)>();
        if (Commander is not { } commander || IsCommanderBattlefieldReplacementProgram(entry))
            return planned;
        foreach (var (card, to) in MovesOf(state, entry, effect))
            if (commander.IsDesignatedCommander(card.Id) && IsReplaceableCommanderMove(to) && !card.IsToken
                && !state.Player(card.Owner).HasLost && planned.All(move => move.Card.Id != card.Id))
                planned.Add((card, to));
        return planned;
    }

    /// <summary>
    /// The instruction classes whose moves this module plans: every card the instruction puts into a graveyard, exile, a
    /// hand or a library, as it would resolve now. Mirrors each class's own Resolve; <c>OathbreakerAskedInstructions</c>
    /// lists the same classes for the Oathbreaker gate.
    /// </summary>
    private IEnumerable<(CardInstance Card, ZoneKind To)> MovesOf(MatchState state, StackEntry entry, IEffect effect)
    {
        var resolution = entry.Resolution;
        var controller = entry.Controller;
        var target = resolution.Targets.Count > 0 && resolution.Targets[0].IsValid ? state.Cards.TryGet(resolution.Targets[0]) : null;
        PlayerId? targetPlayer = resolution.PlayerTargets.Count > 0 && state.TryGetPlayer(resolution.PlayerTargets[0], out var player)
            && !player.HasLost ? player.Id : null;
        var source = state.Cards.TryGet(resolution.Source);
        IEnumerable<(CardInstance, ZoneKind)> Cards(IEnumerable<CardInstanceId> ids, ZoneKind to) =>
            ids.Select(id => state.Cards.TryGet(id)).OfType<CardInstance>().Select(card => (card, to));
        CardInstanceId[] Zone(ZoneKind kind, PlayerId owner) => state.Zone(ZoneId.Of(kind, owner)).Order.ToArray();
        IEnumerable<CardInstanceId> Top(PlayerId owner, int count) => Zone(ZoneKind.Library, owner).Take(Math.Max(0, count));
        CardInstance? Spell(int slot, bool counters) =>
            resolution.StackTargets.Count > slot && state.Stack.FirstOrDefault(item => item.Id == resolution.StackTargets[slot]) is
                { Kind: StackItemKind.Spell, Countered: false } spell && spell.SourceCard.IsValid
            && state.Cards.TryGet(spell.SourceCard) is { Zone.Kind: ZoneKind.Stack } card
            && (!counters || !SpellRestrictionRecipe.PreventsCounter(state, spell)) ? card : null;
        bool Destroyable(CardInstance? card) => card is { Zone.Kind: ZoneKind.Battlefield } && CanDestroyPermanent(state, card);

        switch (effect)
        {
            case ReturnToHandEffect when target is not null and not { Zone.Kind: ZoneKind.Hand }:
                return [(target, ZoneKind.Hand)];
            case ReturnAllToHandEffect all:
                return Cards(all.Members(state, targetPlayer, controller), ZoneKind.Hand);
            case ReturnTwoPermanentsToOwnersHandsEffect:
                return Cards(resolution.Targets.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }), ZoneKind.Hand);
            case RevealUntilNonlandToHandEffect:
                return Cards(RevealUntilNonlandToHandEffect.Revealed(state, controller).Select(card => card.Id), ZoneKind.Hand);
            case PutAllCreaturesOnBottomOfOwnersLibrariesEffect:
                return state.Battlefields.Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
                    .Select(card => (card, ZoneKind.Library)).ToArray();
            case PutTwoTargetLandsOnTopOfOwnersLibrariesEffect:
                return Cards(resolution.Targets.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                    && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land)), ZoneKind.Library);
            case DestroyAllCreaturesThatDealtDamageToYouThisTurnEffect:
                return state.Battlefields.Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                    && DealtDamageToPlayerThisTurn.Has(state, card, controller)).Select(card => (card, ZoneKind.Graveyard)).ToArray();
            case EachPlayerSacrificesAllColoredPermanentsEffect:
                return state.Battlefields.Where(card => MagicRules.CurrentColorSymbols(state, card.Id).Count > 0)
                    .Select(card => (card, ZoneKind.Graveyard)).ToArray();
            case TargetPlayerDiscardHandEffect when targetPlayer is { } discarding:
                return state.Cards.InZone(ZoneId.Of(ZoneKind.Hand, discarding)).Where(card => !card.IsToken)
                    .Select(card => (card, ZoneKind.Graveyard)).ToArray();
            case DestroyEffect or DestroyWithFixedControllerDamageEffect or DestroyWithLifeGainEffect or DestroyWithLifeLossEffect or DestroyWithManaValueLifeLossEffect
                or DestroyWithToughnessLifeLossEffect when Destroyable(target):
                return [(target!, ZoneKind.Graveyard)];
            case ExileEffect or ExileGraveyardCardWithGrantEffect when target is not null and not { Zone.Kind: ZoneKind.Exile }:
                return [(target, ZoneKind.Exile)];
            case ExileWithLifeEffect or FlickerEffect when target is { Zone.Kind: ZoneKind.Battlefield }:
                return [(target, ZoneKind.Exile)];
            case ExileUntilSourceLeavesEffect when target is { Zone.Kind: ZoneKind.Battlefield } && source is { Zone.Kind: ZoneKind.Battlefield }:
                return [(target, ZoneKind.Exile)];
            case SweepCreaturesEffect sweep:
                return sweep.Members(state).Where(card => sweep.Mode == BoardSweepMode.Exile || CanDestroyPermanent(state, card))
                    .Select(card => (card, sweep.Mode == BoardSweepMode.Exile ? ZoneKind.Exile : ZoneKind.Graveyard));
            case FilteredPermanentExileEffect exile:
                return Cards(exile.Members(state), ZoneKind.Exile);
            case ShuffleIntoLibraryEffect shuffle:
                return Cards(shuffle.Shuffled(state, targetPlayer), ZoneKind.Library);
            case SacrificeSourceEffect when source is { Zone.Kind: ZoneKind.Battlefield } && source.Controller == controller:
                return [(source, ZoneKind.Graveyard)];
            case ReturnSourceToHandEffect when source is { Zone.Kind: ZoneKind.Battlefield }
                || source is { Zone.Kind: ZoneKind.Graveyard } && resolution.Ability is TriggeredAbility { Trigger: TriggerType.OnDestroyed }:
                return [(source!, ZoneKind.Hand)];
            case ReturnSourceToOwnersHandEffect when source is { Zone.Kind: ZoneKind.Battlefield }:
                return [(source, ZoneKind.Hand)];
            // A plain counter moves the card when a player next receives priority (AskCounteredOathbreakerBeforeMove).
            case CounterTargetSpellEffect { RetiresImmediately: true } counter when Spell(counter.Slot, counters: true) is { } spell:
                return [(spell, ZoneKind.Graveyard)];
            case CounterSpellWithControllerFollowupEffect when Spell(0, counters: true) is { } spell:
                return [(spell, ZoneKind.Graveyard)];
            case CounterAndExileSpellEffect when Spell(0, counters: true) is { } spell:
                return [(spell, ZoneKind.Exile)];
            case ReturnSpellToHandEffect when Spell(0, counters: false) is { } spell:
                return [(spell, ZoneKind.Hand)];
            case ReturnSpellOrCreatureToHandEffect when Spell(0, counters: false) is { } spell:
                return [(spell, ZoneKind.Hand)];
            case ReturnSpellOrCreatureToHandEffect when target is { Zone.Kind: ZoneKind.Battlefield }:
                return [(target, ZoneKind.Hand)];
            case MillSelfEffect mill:
                return Cards(Top(controller, mill.Count), ZoneKind.Graveyard);
            case MillTargetPlayerByControllerLifeEffect when targetPlayer is { } milled:
                return Cards(Top(milled, Math.Max(0, state.Player(controller).Life)), ZoneKind.Graveyard);
            case PlayersMillEffect mill:
                return MillingPlayers(state, mill, controller, targetPlayer).SelectMany(milled => Cards(Top(milled, mill.Count), ZoneKind.Graveyard));
            case ExileTargetPlayerGraveyardEffect when targetPlayer is { } owner:
                return Cards(Zone(ZoneKind.Graveyard, owner), ZoneKind.Exile);
            case ExileAllGraveyardsEffect:
                return state.TurnOrder.SelectMany(owner => Cards(Zone(ZoneKind.Graveyard, owner), ZoneKind.Exile));
            case ExileOpponentGraveyardsEffect:
                return OpponentsOf(state, controller).SelectMany(owner => Cards(Zone(ZoneKind.Graveyard, owner), ZoneKind.Exile));
            case ShuffleGraveyardIntoLibraryEffect:
                return Cards(Zone(ZoneKind.Graveyard, controller), ZoneKind.Library);
            case ShuffleTargetGraveyardIntoLibraryEffect when targetPlayer is { } shuffleOwner:
                return Cards(Zone(ZoneKind.Graveyard, shuffleOwner), ZoneKind.Library);
            // Chaos Warp: "The owner of target permanent shuffles it into their library, then reveals the top card ..."
            // (ChaosWarpEffect.Resolve moves the target first; the shuffle and the reveal follow whatever its owner answered).
            case ChaosWarpEffect warp when resolution.Targets.Count > warp.Slot && resolution.Targets[warp.Slot].IsValid
                && state.Cards.TryGet(resolution.Targets[warp.Slot]) is { Zone.Kind: ZoneKind.Battlefield } warped:
                return [(warped, ZoneKind.Library)];
            case OwnerShufflesTargetIntoLibraryThenDrawsEffect when target is { Zone.Kind: ZoneKind.Battlefield }:
                return [(target, ZoneKind.Library)];
            // Elixir of Immortality: "You gain 5 life. Shuffle Elixir of Immortality and your graveyard into their owner's
            // library." (GainLifeAndShuffleGraveyardEffect.Resolve: the source joins the graveyard, then the whole graveyard
            // goes in) - every card of the controller's graveyard as it is now; the source's own move is its card's.
            case GainLifeAndShuffleGraveyardEffect:
                return Cards(Zone(ZoneKind.Graveyard, controller), ZoneKind.Library);
            // Draws take the top cards (CR 121.2). The module's own CR 903.9b draw questions keep their programs; every other
            // single draw is planned, in a Commander match as in an Oathbreaker match (a commander on top of its owner's library
            // is asked before "draw a card" puts it into the hand, CR 903.9b).
            case DrawCardsEffect { Count: 1, Who: null } when IsCommanderDrawReplacementProgram(entry):
                return [];
            case DrawCardsEffect or DrawTargetPlayerEffect when IsCommanderSequentialDrawProgram(entry) || BraingeyserRecipe.TryGetDrawCount(entry, out _):
                return [];
            case DrawCardsEffect draw when Drawer(state, draw, entry) is { } drawer:
                return Cards(Top(drawer, draw.Value.Amount(state, resolution)), ZoneKind.Hand);
            case DrawTargetPlayerEffect draw when targetPlayer is { } drawer:
                return Cards(Top(drawer, draw.Value.Amount(state, resolution)), ZoneKind.Hand);
            case DrawEachPlayerEffect draw:
                return state.TurnOrder.Where(each => !state.Player(each).HasLost).SelectMany(each => Cards(Top(each, draw.Count), ZoneKind.Hand));
            // "Its controller draws two cards." (Ob Nixilis, the Hate-Twisted): the target's controller (or owner), read now.
            case TargetPlayerProxyEffect proxy when target is not null && IsPlannableProxy(proxy)
                && state.TryGetPlayer(proxy.Owner ? target.Owner : target.Controller, out var proxied) && !proxied.HasLost:
                return proxy.Inner.OfType<DrawCardsEffect>().SelectMany(draw => Cards(Top(proxied.Id, draw.Value.Amount(state, resolution)), ZoneKind.Hand));
            case DrawStackControllerEffect draw when resolution.StackTargets.Count > draw.Slot
                && state.Stack.FirstOrDefault(item => item.Id == resolution.StackTargets[draw.Slot]) is { } item:
                return Cards(Top(item.Controller, 1), ZoneKind.Hand);
            case MillStackControllerEffect mill when resolution.StackTargets.Count > mill.Slot
                && state.Stack.FirstOrDefault(item => item.Id == resolution.StackTargets[mill.Slot]) is { } item:
                return Cards(Top(item.Controller, mill.Count), ZoneKind.Graveyard);
            default:
                // The hand, library and graveyard classes Oathbreaker 906.10 plans (MagicRules.OathbreakerZoneMoves.cs); a
                // Commander match plans their hand and library moves (CR 903.9b), PlannedMovesOf keeps only those there.
                return Commander is not null ? OathbreakerZoneMovesOf(state, entry, effect) : [];
        }
    }

    /// <summary>A "its controller / its owner ..." instruction whose only moves are draws of that player (planned above).</summary>
    internal static bool IsPlannableProxy(TargetPlayerProxyEffect proxy) =>
        proxy.Inner.All(inner => inner is DrawCardsEffect { Who: null } || !Movers.Contains(inner.GetType().Name) && !MoverWord().IsMatch(inner.GetType().Name));

    /// <summary>The draw players this module plans (<see cref="Drawer"/>).</summary>
    internal static bool IsPlannableDraw(DrawCardsEffect draw) => draw.Who is null or "opponent" or DrawCardsEffect.EventPlayer;

    private static PlayerId? Drawer(MatchState state, DrawCardsEffect draw, StackEntry entry) => draw.Who switch
    {
        null => entry.Controller,
        "opponent" when state.Players.Count == 2 => state.OpponentOf(entry.Controller).Id,
        DrawCardsEffect.EventPlayer => entry.Resolution.EventController?.Player,
        _ => null,
    };

    private static IEnumerable<PlayerId> MillingPlayers(MatchState state, PlayersMillEffect mill, PlayerId controller, PlayerId? targetPlayer) =>
        mill.Who switch
        {
            PlayersMillEffect.Target => targetPlayer is { } target ? [target] : [],
            PlayersMillEffect.Opponents => state.OpponentsOf(controller).Where(each => !each.HasLost).Select(each => each.Id),
            _ => state.Players.Where(each => !each.HasLost).Select(each => each.Id),
        };

    // ------------------------------------------------------------------ the question before an instruction

    /// <summary>
    /// The whole program <c>ResolveTopOfStack</c> runs for this entry, ordered as <c>ExecuteResolutionEffects</c> orders it;
    /// null when binding the counter sources changes it (its indices could not be resumed from a snapshot).
    /// </summary>
    private IEffect[]? ResumableProgram(StackEntry entry, EffectContext context)
    {
        var ordered = OrderedEffects([EffectsOf(context.State, entry)]).ToArray();
        var bound = BindCounterSourceEffects(ordered, context);
        return bound.Length == ordered.Length && bound.Zip(ordered).All(pair => SameInstruction(pair.First, pair.Second)) ? ordered : null;
    }

    private static bool SameInstruction(IEffect left, IEffect right) =>
        ReferenceEquals(left, right) || left.GetType() == right.GetType() && left.Id == right.Id;

    /// <summary>
    /// Resolution hook at the start of every instruction of <c>ExecuteResolutionEffects</c>: asks the owner of the first
    /// planned move without an answer and returns true - the entry then waits on the stack and continues at this very
    /// instruction once answered. Only a program that is the tail of the entry's whole program can be resumed that way.
    /// </summary>
    private bool AskCommanderMoveBeforeInstruction(EffectContext context, StackEntry entry, IReadOnlyList<IEffect> program, int index)
    {
        if (Commander is null)
            return false;
        var state = context.State;
        var planned = PlannedMovesOf(state, entry, program[index]);
        if (planned.Count == 0)
            return false;
        var resolution = entry.Resolution.Id.Value;
        var unanswered = planned.FirstOrDefault(move => !(_commanderMoveAnswers.TryGetValue(move.Card.Id, out var answer)
            && answer.Version == _commanderReturnMoves.GetValueOrDefault(move.Card.Id) && answer.Resolution == resolution && answer.To == move.To));
        if (unanswered.Card is null || ResumableProgram(entry, context) is not { } whole || whole.Length < program.Count)
            return false;
        var offset = whole.Length - program.Count;
        for (var position = 0; position < program.Count; position++)
            if (!SameInstruction(whole[offset + position], program[position]))
                return false;
        var (card, to) = unanswered;
        context.Runtime.CreateDecision(CommanderMoveQuestion(context.Runtime, card, to,
            CommanderMoveKey(resolution, card.Id, _commanderReturnMoves.GetValueOrDefault(card.Id), to, offset + index)));
        state.PushStack(entry);
        return true;
    }

    /// <summary>
    /// <c>GivePriority</c> hook (CR 608.2b): before a countered Oathbreaker spell goes to its owner's graveyard, its owner is
    /// asked; the countered spell stays on the stack and the hand-off to <paramref name="next"/> waits for the answer.
    /// </summary>
    private bool AskCounteredOathbreakerBeforeMove(MatchState state, PlayerId next, IEffectRuntime runtime)
    {
        if (!IsOathbreakerMatch || Commander is not { } commander)
            return false;
        foreach (var entry in state.Stack.Where(item => item.Countered && item.Kind == StackItemKind.Spell && item.SourceCard.IsValid))
        {
            if (state.Cards.TryGet(entry.SourceCard) is not { Zone.Kind: ZoneKind.Stack } card || card.IsToken
                || !commander.IsDesignatedCommander(card.Id) || state.Player(card.Owner).HasLost)
                continue;
            var version = _commanderReturnMoves.GetValueOrDefault(card.Id);
            if (_commanderMoveAnswers.TryGetValue(card.Id, out var answer) && answer.Version == version
                && answer.Resolution == entry.Resolution.Id.Value && answer.To == ZoneKind.Graveyard)
                continue;
            runtime.CreateDecision(CommanderMoveQuestion(runtime, card, ZoneKind.Graveyard,
                CounteredCommanderMoveKey(entry.Resolution.Id.Value, card.Id, version, next)));
            return true;
        }
        return false;
    }

    /// <summary>
    /// The question, one whole sentence per destination: a commander's in the words CR 903.9b's other questions use, an
    /// Oathbreaker's in its own.
    /// </summary>
    private DecisionRequest CommanderMoveQuestion(IEffectRuntime runtime, CardInstance card, ZoneKind to, string key) =>
        (IsOathbreakerMatch, to) switch
        {
            (true, ZoneKind.Hand) => new DecisionRequest(runtime.NewDecisionId(), card.Owner, DecisionKind.YesNo,
                "Put your Oathbreaker into the command zone instead of your hand?",
                new[] { new DecisionOption(CommanderMoveOption, "Put into the command zone instead", card.Id), new DecisionOption(DecisionOptions.Decline, "Put into your hand", card.Id) },
                abilityId: key),
            (true, ZoneKind.Library) => new DecisionRequest(runtime.NewDecisionId(), card.Owner, DecisionKind.YesNo,
                "Put your Oathbreaker into the command zone instead of your library?",
                new[] { new DecisionOption(CommanderMoveOption, "Put into the command zone instead", card.Id), new DecisionOption(DecisionOptions.Decline, "Put into your library", card.Id) },
                abilityId: key),
            (true, ZoneKind.Graveyard) => new DecisionRequest(runtime.NewDecisionId(), card.Owner, DecisionKind.YesNo,
                "Put your Oathbreaker into the command zone instead of your graveyard?",
                new[] { new DecisionOption(CommanderMoveOption, "Put into the command zone instead", card.Id), new DecisionOption(DecisionOptions.Decline, "Put into your graveyard", card.Id) },
                abilityId: key),
            (true, _) => new DecisionRequest(runtime.NewDecisionId(), card.Owner, DecisionKind.YesNo,
                "Put your Oathbreaker into the command zone instead of exile?",
                new[] { new DecisionOption(CommanderMoveOption, "Put into the command zone instead", card.Id), new DecisionOption(DecisionOptions.Decline, "Put into exile", card.Id) },
                abilityId: key),
            (false, ZoneKind.Hand) => new DecisionRequest(runtime.NewDecisionId(), card.Owner, DecisionKind.YesNo,
                CommanderHandReplacementPrompt,
                new[] { new DecisionOption(CommanderMoveOption, "Put into command zone instead", card.Id), new DecisionOption(DecisionOptions.Decline, "Put into owner's hand", card.Id) },
                abilityId: key),
            _ => new DecisionRequest(runtime.NewDecisionId(), card.Owner, DecisionKind.YesNo,
                CommanderLibraryReplacementPrompt,
                new[] { new DecisionOption(CommanderMoveOption, "Put into command zone instead", card.Id), new DecisionOption(DecisionOptions.Decline, "Put into owner's library", card.Id) },
                abilityId: key),
        };

    // ------------------------------------------------------------------ binding, answer, continuation

    private readonly record struct CommanderMoveKeyParts(bool Countered, long Resolution, CardInstanceId Card, long Version, ZoneKind To,
        int Instruction, PlayerId Next);

    private static bool TryReadCommanderMoveKey(DecisionRequest request, out CommanderMoveKeyParts parts)
    {
        parts = default;
        if (request.AbilityId is not { } key) return false;
        var countered = key.StartsWith(CounteredCommanderMovePrefix, StringComparison.Ordinal);
        if (!countered && !key.StartsWith(CommanderMovePrefix, StringComparison.Ordinal)) return false;
        var fields = key[(countered ? CounteredCommanderMovePrefix : CommanderMovePrefix).Length..].Split(':');
        if (fields.Length != (countered ? 4 : 5)
            || !long.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolution) || resolution <= 0
            || !long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0
            || !long.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 0)
            return false;
        var card = new CardInstanceId(id);
        if (countered)
        {
            if (!int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out var next)) return false;
            parts = new(true, resolution, card, version, ZoneKind.Graveyard, 0, new PlayerId(next));
            return key == CounteredCommanderMoveKey(resolution, card, version, parts.Next);
        }
        if (!int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out var zone)
            || (ZoneKind)zone is not (ZoneKind.Hand or ZoneKind.Library or ZoneKind.Graveyard or ZoneKind.Exile)
            || !int.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out var instruction))
            return false;
        parts = new(false, resolution, card, version, (ZoneKind)zone, instruction, PlayerId.None);
        return key == CommanderMoveKey(resolution, card, version, parts.To, instruction);
    }

    /// <summary>
    /// Whether a question is still bound to its card incarnation and its pending move: for an instruction, the waiting entry
    /// on top of the stack whose instruction at that index still plans that move; for a countered spell, the countered
    /// entry still on the stack with that card on it.
    /// </summary>
    private bool IsBoundCommanderMove(MatchState state, DecisionRequest request, out CommanderMoveKeyParts parts)
    {
        if (!TryReadCommanderMoveKey(request, out parts)
            || state.Cards.TryGet(parts.Card) is not { } commander || commander.Owner != request.Player || state.Player(request.Player).HasLost
            || Commander?.IsDesignatedCommander(parts.Card) != true || _commanderReturnMoves.GetValueOrDefault(parts.Card) != parts.Version
            || request.Kind != DecisionKind.YesNo || request.Options.Count != 2
            || !request.Options.Select(option => option.Id).SequenceEqual(new[] { CommanderMoveOption, DecisionOptions.Decline }))
            return false;
        var resolution = parts.Resolution;
        if (parts.Countered)
            return IsOathbreakerMatch && state.Stack.FirstOrDefault(item => item.Resolution.Id.Value == resolution) is
                { Countered: true, Kind: StackItemKind.Spell } countered && countered.SourceCard == parts.Card
                && commander.Zone.Kind == ZoneKind.Stack;
        if (state.Stack.LastOrDefault() is not { Countered: false } entry || entry.Resolution.Id.Value != resolution)
            return false;
        var whole = OrderedEffects([EffectsOf(state, entry)]).ToArray();
        var (card, to) = (parts.Card, parts.To);
        return parts.Instruction >= 0 && parts.Instruction < whole.Length
            && PlannedMovesOf(state, entry, whole[parts.Instruction]).Any(move => move.Card.Id == card && move.To == to);
    }

    /// <summary>The program <c>ResolveTopOfStack</c> runs for this entry when it reaches the general path (the same expression).</summary>
    private IEffect EffectsOf(MatchState state, StackEntry entry) =>
        state.Cards.TryGet(entry.SourceCard) is not { } card
            ? IsSpellCopy(entry) && state.Cards.TryGet(entry.Resolution.Source) is { } copied
                ? _pool.SpellEffectsFor(state, copied, entry.Resolution)
                : new CompositeEffect(entry.Resolution.Ability.Effects.ToArray())
            : _pool.SpellEffectsFor(state, card, entry.Resolution);

    private DecisionValidation ValidateCommanderMoveQuestion(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        return IsBoundCommanderMove(state, request, out _)
            ? DecisionValidation.Ok
            : DecisionValidation.Fail("This command zone choice is no longer bound to its card and the resolving spell or ability.");
    }

    private DecisionValidation ApplyCommanderMoveQuestion(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateCommanderMoveQuestion(state, request, answer);
        if (!validation.Success) return validation;
        IsBoundCommanderMove(state, request, out var parts);
        _commanderMoveAnswers[parts.Card] = (parts.Version, parts.Resolution, parts.To, answer.SelectedOptionIds[0] == CommanderMoveOption);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        ContinueAfterCommanderMove(state, runtime, parts);
        return DecisionValidation.Ok;
    }

    /// <summary>
    /// Continues where the question stopped: the hand-off of priority (a countered spell), the whole resolution from its
    /// start (the first instruction), or the program from the asking instruction on.
    /// </summary>
    private void ContinueAfterCommanderMove(MatchState state, IEffectRuntime runtime, CommanderMoveKeyParts parts)
    {
        if (parts.Countered)
        {
            GivePriority(state, parts.Next, runtime);
            return;
        }
        if (parts.Instruction == 0)
        {
            ResolveTopOfStack(state, runtime);
            return;
        }
        var entry = state.PopStack()!;
        var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
        ExecuteResolutionEffects(OrderedEffects([EffectsOf(state, entry)]).Skip(parts.Instruction).ToArray(), context, entry);
    }

    /// <summary>
    /// ReplaceDestination hook: the planned move of a designated commander goes where its owner answered before it (the
    /// answer is consumed). An Oathbreaker kept out of the command zone is not asked again once it arrives.
    /// </summary>
    private ZoneId ReplaceCommanderMoveDestination(MatchState state, CardInstanceId card, ZoneId to)
    {
        // Defense in depth (review N7): an answer only ever moves a designated commander, whatever a snapshot claims.
        if (_commanderMoveAnswers.Count == 0 || !_commanderMoveAnswers.TryGetValue(card, out var answer) || answer.To != to.Kind
            || answer.Version != _commanderReturnMoves.GetValueOrDefault(card) || Commander?.IsDesignatedCommander(card) != true
            || state.Cards.TryGet(card) is not { } commander)
            return to;
        _commanderMoveAnswers.Remove(card);
        if (answer.CommandZone)
            return ZoneId.Of(ZoneKind.CommandZone, commander.Owner);
        if (to.Kind == ZoneKind.Graveyard && IsOathbreakerMatch)
            _oathbreakerDeclinedArrivals.Add(card);
        else if (to.Kind == ZoneKind.Exile && IsOathbreakerMatch)
            _oathbreakerDeclinedExileArrivals.Add(card);
        return to;
    }

    /// <summary>
    /// Group-move hook (exile, sacrifice or mill together, which do not run <see cref="ReplaceDestination"/>): the
    /// answers given before the move apply, followed by the static graveyard-arrival replacements
    /// (ZoneChangeReplacements).
    /// </summary>
    public ZoneId ReplaceGroupDestination(MatchState state, CardInstanceId card, ZoneId from, ZoneId to)
    {
        var destination = ReplaceCommanderMoveDestination(state, card, to);
        if (destination.Kind == ZoneKind.Graveyard
            && ZoneChangeReplacements.Replace(state, card, from, destination) is var replaced && replaced != destination)
            return replaced;
        return destination;
    }

    /// <summary>
    /// Draw hook: a designated commander whose owner answered "command zone" before this draw goes there instead of the
    /// hand (the draw is replaced, so it is not drawn); every other draw is kept.
    /// </summary>
    public ZoneId? ReplaceDrawnCard(MatchState state, PlayerId player, CardInstanceId card)
    {
        if (_commanderMoveAnswers.Count == 0 || !_commanderMoveAnswers.ContainsKey(card)) return null;
        var hand = ZoneId.Of(ZoneKind.Hand, player);
        var destination = ReplaceCommanderMoveDestination(state, card, hand);
        return destination == hand ? null : destination;
    }

    /// <summary>Arrival hook (through <c>SkipsOathbreakerArrivalQuestion</c>): consumes the exile mark at the card's next arrival.</summary>
    private bool SkipsOathbreakerExileArrivalQuestion(CardInstanceId card, ZoneId to) =>
        _oathbreakerDeclinedExileArrivals.Remove(card) && to.Kind == ZoneKind.Exile;

    /// <summary>
    /// State-based hook: drops answers whose resolution has left the stack without making the move or whose card moved
    /// since, and questions no longer bound to their pending move. A countered spell's hand-off whose question went stale
    /// is completed, so priority is never left without a holder.
    /// </summary>
    private void ReconcileCommanderMoveQuestions(MatchState state, IEffectRuntime runtime)
    {
        if (_commanderMoveAnswers.Count == 0 && !state.PendingDecisions.Any(IsCommanderMoveQuestion)) return;
        var waiting = state.Stack.Select(entry => entry.Resolution.Id.Value).ToHashSet();
        foreach (var (card, answer) in _commanderMoveAnswers.ToArray())
            if (!waiting.Contains(answer.Resolution) || answer.Version != _commanderReturnMoves.GetValueOrDefault(card))
                _commanderMoveAnswers.Remove(card);
        foreach (var request in state.PendingDecisions.Where(IsCommanderMoveQuestion).ToArray())
        {
            if (IsBoundCommanderMove(state, request, out _)) continue;
            state.RemovePendingDecision(request.Id);
            if (TryReadCommanderMoveKey(request, out var parts) && parts.Countered)
                GivePriority(state, parts.Next, runtime);
        }
    }

    /// <summary>Snapshot hook: the answers waiting for their move, only while there are any.</summary>
    private void CaptureCommanderMoveCounters(IDictionary<string, long> counters)
    {
        foreach (var (card, answer) in _commanderMoveAnswers.OrderBy(pair => pair.Key.Value))
            counters[FormattableString.Invariant($"{CommanderMoveAnswerCounterPrefix}{card.Value}:{answer.Version}:{answer.Resolution}:{(int)answer.To}")] =
                answer.CommandZone ? 1 : 2;
    }

    private static bool TryReadCommanderMoveCounters(IReadOnlyDictionary<string, long> counters,
        out Dictionary<CardInstanceId, (long Version, long Resolution, ZoneKind To, bool CommandZone)> answers, out string? error)
    {
        answers = new(); error = null;
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(CommanderMoveAnswerCounterPrefix, StringComparison.Ordinal)) continue;
            var parts = key[CommanderMoveAnswerCounterPrefix.Length..].Split(':');
            if (parts.Length == 4 && value is 1 or 2
                && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
                && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) && version >= 0
                && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var resolution) && resolution > 0
                && int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var zone)
                && (ZoneKind)zone is ZoneKind.Hand or ZoneKind.Library or ZoneKind.Graveyard or ZoneKind.Exile
                && key == FormattableString.Invariant($"{CommanderMoveAnswerCounterPrefix}{id}:{version}:{resolution}:{zone}")
                && answers.TryAdd(new CardInstanceId(id), (version, resolution, (ZoneKind)zone, value == 1)))
                continue;
            error = "The snapshot contains an invalid command zone answer counter.";
            return false;
        }
        return true;
    }

    private void RestoreCommanderMoveCounters(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadCommanderMoveCounters(counters, out var answers, out var error))
            throw new ArgumentException(error, nameof(counters));
        _commanderMoveAnswers.Clear();
        foreach (var (card, answer) in answers) _commanderMoveAnswers[card] = answer;
        _oathbreakerDeclinedExileArrivals.Clear();
    }
}
