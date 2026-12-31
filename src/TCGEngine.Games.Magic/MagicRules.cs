// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Magic: The Gathering as the first fully playable reference game. Implements the turn
/// structure, priority, the stack, state-based actions, combat damage, and the win/loss
/// conditions needed for a complete, correct first match.
///
/// Anything not yet implemented (planeswalkers, layers, replacement effects, regeneration)
/// is explicitly marked rather than silently faked, so the gap is visible in review.
/// </summary>
public sealed partial class MagicRules : IGameRules
{
    /// <summary>
    /// The pool this match executes from.
    /// </summary>
    /// <remarks>
    /// Replaced once, by <see cref="AdmitMatch"/>, with the per-match owned domain: the copy the
    /// match certified before its first card was dealt. Reading the shared pool during play is what
    /// let a later registration change a program under an admitted game.
    /// </remarks>
    private MagicCardPool _pool;

    /// <summary>Whether this module already certified a domain for this match.</summary>
    private bool _admitted;

    /// <summary>
    /// The domain a preflight certified, waiting for <see cref="AdmitMatch"/> to take it over.
    /// </summary>
    /// <remarks>
    /// A server refuses before it draws a random seed, which means the certification has to happen
    /// before the match is constructed. Certifying twice - once for the answer and once for the game -
    /// would leave two domains, and the one that was certified would not be the one that played.
    /// </remarks>
    private ClosedDomainAdmission.Result? _preflight;

    /// <summary>The seats the cached preflight was certified for, so a different match is not answered with it.</summary>
    private string? _preflightKey;

    /// <summary>Collects the triggers whose conditions the game has reached.</summary>
    private readonly TriggerEngine _triggers;

    /// <summary>
    /// The triggers in play whose condition the named event satisfies, without touching the list.
    /// </summary>
    /// <remarks>
    /// "Which triggers are waiting" is a question the rules ask at more than one point, and answering
    /// it by firing would make the question destructive. Kept separate from
    /// <see cref="WaitingTriggers"/>, which is the list the game has actually collected.
    /// </remarks>
    public IReadOnlyList<TriggerEngine.Pending> Collect(
        MatchState state,
        IEffectRuntime runtime,
        TriggerType trigger,
        string reason,
        // The event subjects travel with the event: a condition that asks whose spell this was can
        // only be answered by the caller that knows, and leaving them out would make such a condition
        // refuse every trigger it is asked about.
        IReadOnlyList<CardInstanceId>? ereignis = null) =>
        _triggers.Collect(state, runtime, trigger, reason, ereignis);

    /// <summary>
    /// Triggers that have fired and are waiting for their controller (CR 603.2).
    /// </summary>
    /// <remarks>
    /// Held in rules state and captured with the module counters. A rollback replaces the waiting
    /// queue and allocation sequence; registered abilities are re-read rather than executing saved
    /// effect graphs or re-firing historical events.
    /// </remarks>
    private readonly List<TriggerEngine.Pending> _waitingTriggers = new();

    public MagicRules(MagicCardPool pool) : this(pool, admitted: false)
    {
    }

    /// <param name="admitted">
    /// True when the pool handed over is already the certified per-match domain. That is the case for
    /// the rules a rollback or a snapshot rebuild creates: they run a match that was admitted once,
    /// and taking a second copy of an owned domain would certify a graph nobody checked.
    /// </param>
    private MagicRules(MagicCardPool pool, bool admitted)
    {
        _pool = pool;
        _triggers = new TriggerEngine(this);
        _admitted = admitted;
    }

    public IGameRules CreateSnapshotRules()
    {
        var rules = new MagicRules(_pool, _admitted) { Format = Format, LobbyWillCommander = LobbyWillCommander };
        if (Commander is not null) rules.EnableCommander();
        rules.ConfigureSeating(Seating, Teams.Select(team => (IReadOnlyList<PlayerId>)team.ToArray()).ToArray());
        if (TeamTurns is not null) rules.EnableSharedTeamTurns(TeamTurns);
        return rules;
    }

    /// <summary>
    /// Registers a deck the caller passed, so the deck that gets dealt is the deck that was handed
    /// over.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Before this, a supplied deck was ignored.</b> Setup resolved every seat through
    /// <c>AssignDeck</c>, which only knows the pool's own registry, so a caller passing a 240-card
    /// list got a 60-card game - and a replay that recorded the 240 cards. The mismatch was silent
    /// on both sides: nothing threw, and the table disagreed with the recording.
    /// </para>
    /// <para>
    /// <b>An existing registration wins.</b> The operator's pool is the authority on what a deck
    /// name means: a saved decklist, a sealed pool, a curated starter. A caller that passes a list
    /// under a name the operator already defined must not be able to replace it, or one seat could
    /// be handed a different game than the lobby's format check approved. So this only fills a gap.
    /// </para>
    /// <para>
    /// An unknown card still throws, from the pool. A deck that references a card the module cannot
    /// resolve is a broken deck, and quietly dropping the card would deal a game the caller never
    /// asked for.
    /// </para>
    /// </remarks>
    public void RegisterDeck(string deckId, IReadOnlyList<string> cardIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deckId);
        ArgumentNullException.ThrowIfNull(cardIds);

        // GetDeckById wirft bei unbekanntem Namen, und genau das ist hier die Frage.
        if (Pool.DeckIds.Contains(deckId))
            return;

        Pool.RegisterDeck(deckId, cardIds);
    }

    /// <summary>
    /// Whether this module certifies a finite card domain before a match starts.
    /// </summary>
    /// <remarks>
    /// Magic does, and says so: the core only refuses two seats that name one deck id for two decks,
    /// and only preflights through the rules, for a module that answers this. Every other game keeps
    /// the deck handling and the direct/replay behaviour it always had.
    /// </remarks>
    public bool CertifiesClosedDomain => true;

    /// <summary>
    /// The exact list this seat will be dealt: the pool's registration when there is one, the
    /// supplied list otherwise.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The pool is the authority on what a deck name means, and that used to hide a refusal.</b>
    /// <see cref="RegisterDeck"/> deliberately keeps an existing registration, so a match that
    /// audited the caller's list could still be dealt the registered one - measured: a supplied deck
    /// of safe lands, a registered deck containing an unread card, and the unread card was played
    /// while the audit reported a clean deck and the replay recorded the safe one.
    /// </para>
    /// <para>
    /// So the registration wins here, out loud. When it says the same cards, it is the list that gets
    /// certified, dealt and recorded. When it says different cards, the seat has named one deck and
    /// supplied another and the match is refused - accumulating both into one table would be the
    /// original bug with a comment on it.
    /// </para>
    /// </remarks>
    public DeckResolution ResolveSeatDeck(SeatDeck seat)
    {
        if (!_pool.TryGetDeck(seat.DeckId, out var registered))
            return DeckResolution.Use(seat.Cards);

        if (SameCards(registered, seat.Cards))
            return DeckResolution.Use(registered);

        return DeckResolution.Refuse(
            $"deck '{seat.DeckId}' is registered with {registered.Count} cards but the seat supplied "
            + $"{seat.Cards.Count} different ones");
    }

    /// <summary>
    /// Certifies the domain without taking it over, so a caller can refuse before it draws a seed.
    /// </summary>
    /// <remarks>
    /// The certified domain is kept, not thrown away: <see cref="AdmitMatch"/> swaps in exactly the
    /// domain this call certified, so the preflight and the match cannot be about two different
    /// graphs.
    /// </remarks>
    public MatchAdmission PreflightMatch(MatchConfig config, IReadOnlyList<SeatDeck> seats)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(seats);

        RestartDomainIfAdmitted();

        // Format policy is not part of the cached, format-independent card domain.
        if (ClosedDomainAdmission.RefuseNamedFormatBans(_pool, config, seats) is { } formatRefusal)
            return formatRefusal;
        // CR 902: a Vanguard configuration the rules cannot play (MagicRules.Vanguard.cs).
        if (RefuseVanguard(config) is { } vanguardRefusal)
            return vanguardRefusal;
        if (ClosedDomainAdmission.RefuseNamedFormatRules(_pool, config, seats, commanderGame: Commander is not null) is { } formatRulesRefusal)
            return formatRulesRefusal;
        // CR 901.12: Planechase where the rules cannot play it (shared team turns), with the lobby's sentence.
        if (RefusePlanechase(config) is { } planechaseRefusal)
            return planechaseRefusal;
        if (RefuseSharedTeamTurnMatch(config, seats) is { } teamRefusal)
            return teamRefusal;
        // CR 802: a card the attack multiple players option cannot run exactly (MagicMultiplayerAttackCardGate).
        if (RefuseMultiplayerAttackMatch(config, seats) is { } multiplayerRefusal)
            return multiplayerRefusal;
        // Oathbreaker 906.10: a card that could move an Oathbreaker without first asking its owner (MagicRules.OathbreakerMoveGate.cs).
        if (RefuseOathbreakerMoveMatch(config, seats) is { } oathbreakerMoveRefusal)
            return oathbreakerMoveRefusal;

        var key = PreflightKey(config, seats);
        if (_preflight is null || !string.Equals(_preflightKey, key, StringComparison.Ordinal))
        {
            _preflight = ClosedDomainAdmission.Certify(_pool, config, seats);
            _preflightKey = key;
        }

        return _preflight.Verdict;
    }

    /// <summary>
    /// Certifies the seats' decks and takes ownership of the graph this match will execute.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Called by <c>MatchEngine</c> before it creates a seed, shuffles or deals. On refusal nothing is
    /// changed here: the match never exists, so there is no payment to reverse and no event to
    /// retract. On admission the shared pool is replaced by the certified copy, and every later read -
    /// casting, resolving, triggering, snapshotting - sees the copy.
    /// </para>
    /// <para>
    /// One match per rules instance. A second call would certify a second domain for a match already
    /// under way, which is not a thing a rule set can mean.
    /// </para>
    /// <para>
    /// A module that already answered <see cref="PreflightMatch"/> hands over the domain it certified
    /// there rather than certifying a second one.
    /// </para>
    /// </remarks>
    public MatchAdmission AdmitMatch(MatchConfig config, IReadOnlyList<SeatDeck> seats)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(seats);

        RestartDomainIfAdmitted();

        if (ClosedDomainAdmission.RefuseNamedFormatBans(_pool, config, seats) is { } formatRefusal)
            return formatRefusal;
        // CR 902: a Vanguard configuration the rules cannot play (MagicRules.Vanguard.cs).
        if (RefuseVanguard(config) is { } vanguardRefusal)
            return vanguardRefusal;
        if (ClosedDomainAdmission.RefuseNamedFormatRules(_pool, config, seats, commanderGame: Commander is not null) is { } formatRulesRefusal)
            return formatRulesRefusal;
        // CR 901.12: Planechase where the rules cannot play it (shared team turns), with the lobby's sentence.
        if (RefusePlanechase(config) is { } planechaseRefusal)
            return planechaseRefusal;
        if (RefuseSharedTeamTurnMatch(config, seats) is { } teamRefusal)
            return teamRefusal;
        // CR 802: a card the attack multiple players option cannot run exactly (MagicMultiplayerAttackCardGate).
        if (RefuseMultiplayerAttackMatch(config, seats) is { } multiplayerRefusal)
            return multiplayerRefusal;
        // Oathbreaker 906.10: a card that could move an Oathbreaker without first asking its owner (MagicRules.OathbreakerMoveGate.cs).
        if (RefuseOathbreakerMoveMatch(config, seats) is { } oathbreakerMoveRefusal)
            return oathbreakerMoveRefusal;

        var key = PreflightKey(config, seats);
        var result = _preflight is not null && string.Equals(_preflightKey, key, StringComparison.Ordinal)
            ? _preflight
            : ClosedDomainAdmission.Certify(_pool, config, seats);
        _preflight = result;
        _preflightKey = key;

        if (result.Pool is null)
            return result.Verdict;

        _pool = result.Pool;
        _admitted = true;
        return result.Verdict;
    }

    /// <summary>
    /// Drops the domain of a match that is over, so the next one certifies against the shared pool.
    /// </summary>
    /// <remarks>
    /// One match per domain, not one match per rules object. A rules object that outlives its match -
    /// a caller starting a second engine on it, a rollback or rematch test - gets a fresh domain
    /// certified from the shared pool; it never inherits the domain the finished match owned. Throwing
    /// here instead was measured breaking a caller that reuses the module, and it protected nothing:
    /// the second match would otherwise have been played from a graph certified for the first one's
    /// decks.
    /// </remarks>
    private void RestartDomainIfAdmitted()
    {
        if (!_admitted)
            return;

        _pool = _pool.SharedPool;
        _admitted = false;
        _preflight = null;
        _preflightKey = null;
    }

    /// <summary>What a preflight certified, so the same certification can be handed to the engine.</summary>
    /// <remarks>
    /// The seats' decks and everything of the configuration the certification reads
    /// (<see cref="ClosedDomainAdmission.DomainKey"/>): one rules object preflighted for a plain game must not hand the
    /// same seats an Archenemy domain certified without the scheme cards.
    /// </remarks>
    private static string PreflightKey(MatchConfig config, IReadOnlyList<SeatDeck> seats) =>
        ClosedDomainAdmission.DomainKey(config) + "\n" + string.Join(
            "\n",
            seats.Select(seat => $"{seat.Seat}|{seat.DeckId}|{string.Join(",", seat.Cards)}"));

    /// <summary>Two card lists holding the same cards, in any order.</summary>
    private static bool SameCards(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        if (ReferenceEquals(left, right))
            return true;

        if (left.Count != right.Count)
            return false;

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var card in left)
            counts[card] = counts.GetValueOrDefault(card) + 1;

        foreach (var card in right)
        {
            if (!counts.TryGetValue(card, out var remaining) || remaining == 0)
                return false;

            counts[card] = remaining - 1;
        }

        return true;
    }

    /// <summary>
    /// Whether the match admitted a definition before it started, for a card an effect wants to
    /// create, fetch or reveal.
    /// </summary>
    /// <remarks>
    /// A module that has not admitted a match answers yes, because there is no domain to enforce and
    /// refusing everything would break every caller that uses this rules object without an engine.
    /// </remarks>
    public bool AdmitsCardDefinition(string definitionId) =>
        !_admitted || _pool.IsCertified(definitionId);

    /// <summary>
    /// Whether a snapshot may be restored, judged by the cards it carries.
    /// </summary>
    /// <remarks>
    /// A snapshot is the other way a card enters a match without being dealt: a modified one can
    /// rename a card's definition and the core would restore it, because the core does not know which
    /// cards this module ever admitted. The refusal names no card - the snapshot's holder may be the
    /// opponent of the seat whose hidden deck it came from.
    /// </remarks>
    public bool TryValidateSnapshotCards(IReadOnlyList<MatchSnapshot.SnapshotCard> cards, out string? error)
    {
        error = null;

        if (!_admitted || cards is null)
            return true;

        foreach (var card in cards)
        {
            if (card is null || _pool.IsCertified(card.DefinitionId))
                continue;

            error = "The snapshot contains a card outside the match's admitted card domain.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// The card pool, so a helper can read the same abilities the rules do.
    /// </summary>
    /// <remarks>
    /// Exposed rather than a copy: a helper that held its own copy of the pool would read abilities
    /// the rules had since reloaded, and the two would disagree about what a card does. Read-only
    /// by convention - registering into a running match is the rules' job alone.
    /// </remarks>
    public MagicCardPool Pool => _pool;

    /// <summary>
    /// Triggers that have fired and are waiting for their controller (CR 603.2).
    /// </summary>
    /// <remarks>
    /// Exposed so a client can show what is waiting and so a test can check it. Reading the list is
    /// free; putting one on the stack goes through <see cref="PutWaitingTriggerOnStack"/>, because
    /// only the controller may do that and the stack push belongs to the rules.
    /// </remarks>
    public IReadOnlyList<TriggerEngine.Pending> WaitingTriggers => _waitingTriggers;

    /// <summary>
    /// Puts a waiting trigger onto the stack, where it resolves like any other object (CR 603.4).
    /// </summary>
    /// <remarks>
    /// Low-level module placement, not a client command or immediate resolution. The supported
    /// automatic priority-boundary path calls this after SBAs. Other callers own authorization and
    /// target/order decisions; exposing a waiting list is not a production input path. An object
    /// no longer waiting is refused, so repeated placement cannot duplicate it.
    /// </remarks>
    public ActionResult PutWaitingTriggerOnStack(
        MatchState state,
        IEffectRuntime runtime,
        TriggerEngine.Pending pending,
        IReadOnlyList<CardInstanceId>? targets = null) => PutWaitingTriggerOnStack(state, runtime, pending, targets, null);

    private ActionResult PutWaitingTriggerOnStack(MatchState state, IEffectRuntime runtime, TriggerEngine.Pending pending,
        IReadOnlyList<CardInstanceId>? targets, IReadOnlyList<PlayerId>? playerTargets, IReadOnlyList<StackItemId>? stackTargets = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(pending);

        if (!_waitingTriggers.Contains(pending))
            return ActionResult.Rejected("That trigger is not waiting.");
        // CR 802.2a: "target ... defending player controls" of an attacking creature's trigger (DefendingPlayer.For).
        using var defendingPlayer = DefendingPlayer.For(state, pending.Source, pending.EventController?.Object);

        // The choice is validated here rather than trusted, because it comes from a client like any
        // other action: a trigger aimed at a card the printed text does not allow is refused, and the
        // trigger stays waiting so the player can aim it somewhere else. Removing it first and
        // refusing afterwards would lose the trigger as well as the illegal target.
        // Tested on Accepted, not on "is not null": ActionResult is a record, so a pattern match on
        // the value matches the accepted result too, and every valid target was refused with a
        // message that named no target at all.
        var check = ValidateTargets(state, pending.Ability.Targets, targets ?? Array.Empty<CardInstanceId>(),
            stackTargets ?? Array.Empty<StackItemId>(), pending.Controller, playerTargets ?? Array.Empty<PlayerId>());
        if (!check.Accepted)
            return ActionResult.Rejected(check.Error ?? "Illegal trigger target.");

        if (TargetedEntryPrograms.IsTargeted(pending.Ability)
            && HasColorProtectedSpellTarget(state, pending.Source, targets ?? Array.Empty<CardInstanceId>(),
                TriggerTargetSourceColors(state, pending, _counterSources)))
            return ActionResult.Rejected("A target has protection from this ability's source color.");
        if (targets is { Count: > 0 } && targets.Any(target => !Mentor.AllowsTarget(state, pending.Ability, pending.Source, target)))
            return ActionResult.Rejected("Mentor targets an attacking creature with lesser power.");

        _waitingTriggers.Remove(pending);
        // "This ability triggers only once each turn.": a second instance waiting from the same turn never triggered.
        if (TriggerOncePerTurn.IsLimited(pending.Ability) && state.Cards.TryGet(pending.Source) is { } limitedSource)
        {
            if (TriggerOncePerTurn.UsedThisTurn(state, limitedSource, pending.Ability)) return ActionResult.AcceptedResult;
            TriggerOncePerTurn.Use(state, limitedSource, pending.Ability);
        }

        _triggers.PutOnStack(
            state,
            runtime,
            pending,
            new StackItemId(_nextStackId++),
            new AbilityInstanceId(_nextAbilityId++),
            targets, playerTargets, stackTargets);

        var entry = state.Stack.Last();
        BindStackedBasilisk(state, pending, entry.Resolution.Id);
        RecordBattlefieldTargetLock(state, entry.Resolution,
            state.Cards.TryGet(pending.Source) is not null ? state.Cards.GetDefinition(pending.Source) : null);

        return ActionResult.AcceptedResult;
    }

    public string GameId => "magic";

    // CR701.8a/111.7: destruction moves tokens to their owner's graveyard before token SBAs.
    public bool TokensUseNormalDestruction => true;

    // The formats round changes what a recorded match does: the Planechase, Archenemy and Vanguard options and the
    // Two-Headed Giant, Momir Basic and Limited formats (an older build would replay them as plain games), the
    // archenemy's first draw, Archenemy's team setup, Planechase refused with shared team turns, face-down planar
    // target labels and decks that hold as many cards as the cards' own text allows. Recordings and snapshots of the
    // earlier rules are refused before playback rather than continued under these.
    // The open-points round and its review fixes change recorded matches again: attacks on several players (CR 802) with
    // their card gate, Supervillain Rumble, Momir Basic's paper-only pool, 31 vanguard avatars, "defending player" per
    // attacker in Two-Headed Giant, Planechase trigger ordering, Archenemy team choices, no skipped first draw outside
    // two-player and Two-Headed Giant games (CR 103.8), Oathbreaker and commander returns asked before the move, and
    // malformed attack declarations refused.
    // The same stamp also covers what the round changed after it was bumped - nothing was published in between: the beginning
    // of combat, combat damage and end of combat steps give priority (CR 507.2, 510.3, 511.1) and "at end of combat" abilities
    // are delayed triggers that use the stack (CR 511.2, 603.7); combat damage triggers resolve in the combat damage step
    // (CR 510.3a); commander ninjutsu (CR 702.49d); commander identity and the Commander card pool read from the identity table
    // (CR 903.4, 903.3a); Oathbreaker cost and edict questions (rules page 906.10); escape, delve and convoke payments checked
    // against the cards they name; CR 903.9b asked for commanders a cost moves (ninjutsu, sneak, web-slinging) in every
    // Commander-family format, and before single draws, wheels and graveyard-to-library tucks there; the held cast's or
    // activation's announcement in that question (CR 601.2a-c); the Oathbreaker's own words for its turn draw; a combat whose
    // empty declaration was followed by a creature put onto the battlefield attacking keeps its declare blockers and combat
    // damage steps (CR 508.8); ninjutsu marks retired when the ability leaves the stack unresolved; and nested or granted "at
    // end of combat" creators refused before the match instead of breaking the end of combat step.
    public string RulesVersion => "2026.12-magic-open-points-and-review-fixes";
    public string ReplayRepairRevision => "magic-search-repairs-v1";

    /// <summary>
    /// Magic scores with a public life total. Named rather than inherited, so the rules module says
    /// out loud what it is instead of the core's default quietly being right for it - the difference
    /// that matters the moment a format does something else.
    /// </summary>
    /// <remarks>
    /// One shared instance, because a system that holds no state must compare equal to itself.
    /// A game that compared score systems by reference would otherwise see a different object on
    /// every access and conclude its configuration had changed underneath it.
    /// </remarks>
    public IScoreSystem ScoreSystem => TeamScore ?? (IScoreSystem)SharedScore;

    private static readonly MagicScoreSystem SharedScore = new();

    /// <summary>
    /// The mana pool is private (CR 103.1).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>CR 103.1: "There is no ability to interact with your opponent's mana pool", and nothing
    /// in the rule makes it public.</b> The lands are public - a player may count the untapped
    /// lands and deduce an upper bound - but what the opponent actually did with them is not.
    /// Reading the pool is reading their plan: which colours they saved for a second spell, which
    /// they already spent.
    /// </para>
    /// <para>
    /// <b>The prefix, not six keys.</b> <c>mana:</c> covers the five colours and the colourless
    /// pool with the one string the naming scheme already implies, so a sixth colour cannot be
    /// forgotten here. The colourless pool is included deliberately: mana from Phyrexian mana is
    /// colourless, and a colourless pool in the clear would leak a Phyrexian payment just as
    /// thoroughly.
    /// </para>
    /// <para>
    /// <b>This is the only place the rule exists.</b> The core filters the view by these
    /// prefixes, so a pool that is not named here is a pool that travels to both clients.
    /// </para>
    /// </remarks>
    public IReadOnlyList<string> PrivateResourcePrefixes => [MagicResources.ManaPrefix];

    /// <summary>
    /// Rebuilds a stored combat context.
    ///
    /// A snapshot in the middle of a combat step is worthless without this: the step, the attacker and
    /// the declared attackers are all in the context, and a restored match that lost them would sit
    /// in a combat phase with nobody entitled to act. Anything that is not a combat context parses to
    /// null, which is the correct answer for every other phase.
    /// </summary>
    /// <summary>
    /// Rebuilds a spell ability from a snapshot, by reading the card's printed text again.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read again from the text and not deserialised, because an ability is a graph of effect
    /// objects and deserialising one would mean the core knew every effect class in the game - the
    /// second, divergent implementation of the format that <see cref="ParsePhaseContext"/> exists to
    /// avoid.
    /// </para>
    /// <para>
    /// This is why the snapshot's rules version is part of the restore's check. A card read today
    /// must read the same way tomorrow, or a rewind would hand back a game in which the same card
    /// does something different than it did before the rewind - and the player would be the one who
    /// notices.
    /// </para>
    /// <para>
    /// Returns null when the text no longer reads, and the caller puts a placeholder in its place.
    /// The stack entry survives, the spell is still on it, and it resolves into a log line saying it
    /// could not be read. A rewind that threw would take the whole match with it.
    /// </para>
    /// </remarks>
    public ICardAbility? ParseCardAbility(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        // Der Name der Faehigkeit ist ihre Karten-Id bei einem Zauber, und die Faehigkeit traegt
        // ihren gedruckten Text. Beides wird gelesen, nicht die serialisierte Wirkung: die
        // Wirkungen sind Klassen des Regelmoduls, und der Core baut sie nicht.
        string? id = null;
        string? text = null;

        try
        {
            using var document = JsonDocument.Parse(json);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;

            if (document.RootElement.TryGetProperty("Id", out var idElement))
            {
                if (idElement.ValueKind != JsonValueKind.String) return null;
                id = idElement.GetString();
            }

            if (document.RootElement.TryGetProperty("Text", out var textElement))
            {
                if (textElement.ValueKind != JsonValueKind.String) return null;
                text = textElement.GetString();
            }
        }
        catch (JsonException)
        {
            return null;
        }

        if (id is null || text is null)
            return null;
        if (id == ChannelCopyId) return ParseChannelCopy(text);

        if (PlanechaseRules.Parse(id, text) is { } planar) return planar;
        if (UndercityRules.Parse(id, text) is { } room) return room;
        if (DungeonRules.Parse(id, text) is { } dungeonRoom) return dungeonRoom;
        // An activated ability granted by an Aura or Equipment ("<source>:granted:<field>"): rebuilt from its own text.
        if (GrantedAbilities.Rebuild(id, text) is { } granted) return granted;
        if (Morph.ParseDisguiseWard(_pool, id, text) is { } disguiseWard) return disguiseWard;
        if (_pool.FindRegisteredStackAbility(id, text) is { } registered)
            return registered;

        if (id.EndsWith(Overload.AbilitySuffix, StringComparison.Ordinal)
            && _pool.Find(id[..^Overload.AbilitySuffix.Length]) is { } overloadDefinition && text == overloadDefinition.OracleText
            && Overload.Program(overloadDefinition, _pool.AsSpellAbility(overloadDefinition)) is { } overloadProgram)
            return overloadProgram;

        if (id.EndsWith(BestowRecipe.AbilitySuffix, StringComparison.Ordinal)
            && _pool.Find(id[..^BestowRecipe.AbilitySuffix.Length]) is { } bestowDefinition
            && BestowRecipe.Read(bestowDefinition) is { } bestow && BestowRecipe.Accept(_pool, bestowDefinition)
            && text == bestowDefinition.OracleText)
            return BestowRecipe.AsAuraSpell(bestowDefinition, bestow);

        // Generated permanent spell wrappers use <definition-id>:spell, not the definition id.
        var definition=_pool.Find(id) ?? (id.EndsWith(":spell",StringComparison.Ordinal) ? _pool.Find(id[..^6]) : null);
        if (definition is null)
            return null;

        // Code-defined spell templates may carry text distinct from the definition's OracleText.
        // Compare with the current executable template, never execute the saved effect payload.
        var spell=_pool.AsSpellAbility(definition);
        return spell.Id==id && string.Equals(text, spell.Text, StringComparison.Ordinal) ? spell : null;
    }

    public IPhaseContext? ParsePhaseContext(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<MagicCombatContext>(json, PhaseContextJson);
        }
        catch (JsonException)
        {
            // A context the module cannot read is dropped rather than thrown. The caller restores a
            // match, and refusing to restore at all over a step that may not matter would be worse
            // than restoring a match one step closer to its end.
            return null;
        }
    }

    private static readonly JsonSerializerOptions PhaseContextJson = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public IReadOnlyList<string> Phases { get; } = new[]
    {
        nameof(MagicPhase.Untap),
        nameof(MagicPhase.Upkeep),
        nameof(MagicPhase.Draw),
        nameof(MagicPhase.PrecombatMain),
        nameof(MagicPhase.Combat),
        nameof(MagicPhase.PostcombatMain),
        nameof(MagicPhase.End),
        nameof(MagicPhase.Cleanup),
    };

    /// <summary>Phases where the active player holds priority and both players can respond.</summary>
    /// <summary>
    /// Hands priority to a player, and takes the countered items off the stack on the way (CR 608.2b).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Preserve deferred cleanup for ordinary counters. Compound counter instructions that need
    /// the completed zone change before their follow-up retire only their own target during resolution.
    /// </para>
    /// <para>
    /// The card goes to the graveyard here rather than in <see cref="MatchState.Counter"/>, because
    /// that is also the moment CR 608.2b names - and because a card that left the graveyard early
    /// would be out of it for a graveyard trigger that fired in between, which is a different rule
    /// with the same words.
    /// </para>
    /// </remarks>
    private void GivePriority(MatchState state, PlayerId next, IEffectRuntime runtime)
    {
        // Oathbreaker 906.10: a countered Oathbreaker spell's owner is asked before it moves; the hand-off waits for the
        // answer (MagicRules.CommanderMoveQuestions.cs).
        if (AskCounteredOathbreakerBeforeMove(state, next, runtime)) return;
        foreach (var entry in state.Stack.Where(e => e.Countered).ToList())
            MoveCounteredSpellCardToGraveyard(state, runtime, entry);

        state.RemoveCounteredFromStack();

        if (state.TryGetPlayer(next, out var recipient) && recipient.HasLost)
            next = NextPlayerAfter(state, next);
        if (!next.IsValid)
            return;
        state.PriorityPlayer = next;
        runtime.Emit(new PriorityReceivedEvent(next));
    }

    internal static void MoveCounteredSpellCardToGraveyard(MatchState state, IEffectRuntime runtime, StackEntry entry)
    {
        // A countered ability or cardless copy has no spell card to move (CR 113.7a / 701.6).
        if (entry.Kind == StackItemKind.Spell && entry.SourceCard.IsValid
            && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } card)
        {
            // Syncopate: a counter stamped exile-instead puts the card in exile, not the graveyard.
            var exile = card.Tags.Remove(CounterTargetSpellEffect.ExileInsteadTag);
            runtime.MoveCard(entry.SourceCard,
                ZoneId.Of(exile ? ZoneKind.Exile : ZoneKind.Graveyard, card.Owner));
        }
    }

    private static bool IsPrecombatOrPostcombatMain(string phase) =>
        phase == nameof(MagicPhase.PrecombatMain) || phase == nameof(MagicPhase.PostcombatMain);

    public bool HasPriority(MatchState state, PlayerId player) => HoldsPriority(state, player);

    public bool AllowsPriorityActions(PlayerId player) => true;

    public PlayerId? GetAttackDefender(MatchState state, CardInstance card) => AttackDefender(state, card);

    private static PlayerId? AttackDefender(MatchState state, CardInstance card) =>
        card.Zone.Kind == ZoneKind.Battlefield && card.IsAttacking
        && state.PhaseContext is MagicCombatContext combat && combat.Attackers.Contains(card.Id)
        && combat.AttackingPlayer == card.AttackingPlayer && combat.DefenderOf(card.Id).IsValid
        && state.Players.Any(p => p.Id == combat.DefenderOf(card.Id))
            ? combat.DefenderOf(card.Id) : null;

    private static bool IsBeingAttackedByCreature(MatchState state, PlayerId defender) =>
        // MagicCombatContext stores the directly attacked player, not a permanent's controller.
        state.PhaseContext is MagicCombatContext combat
        && combat.Attackers.Any(id => combat.DefenderOf(id) == defender
            && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } card
            && card.AttackingPlayer == combat.AttackingPlayer && HasCurrentType(state, id, MagicCardTypes.Creature));

    public bool CanSeeCard(MatchState state, PlayerId viewer, CardInstance card)
    {
        // Public/current card details stay opaque. CR708.5 controller inspection is projected
        // separately so printed face-up characteristics cannot become face-down gameplay data.
        if (card.IsFaceDown)
            return false;

        return card.Zone.Kind switch
        {
            // A library is never visible: not even to the player who owns it. The client gets
            // the count and the drawn card itself, never the order or the remaining contents.
            ZoneKind.Library => false,
            // CR 901.3: a planar deck is face down, hidden from everyone including its owner; its count is public.
            ZoneKind.PlanarDeck => false,
            // CR 904.3: a scheme deck is face down, its order unknown to everyone including its owner.
            ZoneKind.SchemeDeck => false,
            // Telepathy: opponents' hands are revealed to a viewer controlling a face-up Telepathy.
            ZoneKind.Hand => card.Controller == viewer
                || TelepathyStatics.ViewerSeesHands(state, viewer)
                    && state.OpponentsOf(viewer).Any(opponent => opponent.Id == card.Controller),
            _ => true,
        };
    }

    /// <summary>CR 508.1a / the Commander rules: Magic is played with two to six players.</summary>
    public const int MaxPlayers = 6;

    public bool CanInspectHiddenCard(MatchState state, PlayerId viewer, CardInstance card)
    {
        if (card.IsFaceDown && card.Controller == viewer
            && card.Zone.Kind is ZoneKind.Battlefield or ZoneKind.Stack)
            return true;
        if (_animateDeadWarp is { } warp && card.Id.Value == warp.Revealed
            && card.Zone == ZoneId.Of(ZoneKind.Library, new PlayerId(warp.Chooser)))
            return true; // Chaos Warp revealed this exact card to every player.
        if (card.Zone.Kind == ZoneKind.Hand && card.Owner != viewer)
        {
            // The caster sees the whole hand a reveal-and-choose spell revealed, only while that question is open.
            // Indexed: this runs for every hand card in every viewer's projection, so avoid a boxed enumerator.
            var open = state.PendingDecisions;
            for (var index = 0; index < open.Count; index++)
            {
                var request = open[index];
                if (request.Player == viewer && HandPickDiscardRequest.IsPick(request)
                    && HandPickDiscardRequest.RevealsHandCard(state, request, card)) return true;
            }
            return false;
        }
        // Rogue Class level 1: "You may look at it for as long as it remains exiled."
        if (card.IsFaceDown && card.Zone.Kind == ZoneKind.Exile && RogueClassExile.CanLook(state, card, viewer))
            return true;
        // Gonti: "For as long as that card remains exiled, you may look at it" (the any-colour grant).
        if (card.IsFaceDown && card.Zone.Kind == ZoneKind.Exile && ImpulsePermission.AllowsAnyColor(state, card, viewer))
            return true;
        // "Play with the top card of your library revealed.": the top card is public while such a
        // permanent is on the battlefield (checked before the owner gate below).
        if (card.Zone.Kind == ZoneKind.Library && state.Zone(card.Zone).Order.Count > 0
            && state.Zone(card.Zone).Top() == card.Id && LibraryTopPermissions.RevealsTopOf(state, card.Owner))
            return true;
        if (card.Owner != viewer || card.Zone != ZoneId.Of(ZoneKind.Library, viewer))
            return false;

        // "You may look at the top card of your library any time." (LibraryTopPermissions).
        if (state.Zone(card.Zone).Order.Count > 0 && state.Zone(card.Zone).Top() == card.Id
            && LibraryTopPermissions.CanLook(state, viewer))
            return true;

        // This runs for every card in every viewer's projection. Avoid a captured predicate
        // and a boxed enumerator, without caching permissions across live decision changes.
        var pending = state.PendingDecisions;
        for (var index = 0; index < pending.Count; index++)
        {
            var request = pending[index];
            if (request.Player == viewer
                && ((ChosenTypeTopCardRequest.IsLook(request) && ChosenTypeTopCardRequest.OffersCurrentTop(state, request, card.Id))
                    || (ScryOneRequest.IsScry(request) && ScryOneRequest.OffersCurrentTop(state, request, card.Id))
                    || (ScryTwoRequest.IsScry(request) && ScryTwoRequest.OffersCurrentCard(state, request, card.Id))
                    || (EntryScryRequest.IsScry(request) && EntryScryRequest.OffersCurrentCard(state, request, card.Id))
                    || EntryLibrarySearchRequest.MayInspect(state, request, card.Id)
                    || MayInspectIdealSearch(state, request, card.Id)
                    || UndercityRules.CanInspect(state, request, card.Id)
                    || (SurveilOneRequest.IsSurveil(request) && SurveilOneRequest.OffersCurrentTop(state, request, card.Id))
                    || (SurveilChoice.IsChoice(request) && SurveilChoice.OffersCurrentCard(state, request, card.Id))
                    || (ResolutionChoice.IsChoice(request) && ResolutionChoice.OffersLibraryCard(state, request, card.Id))
                    || (ExploreChoice.IsChoice(request.AbilityId, request.Prompt) && ExploreChoice.OffersCurrentTop(state, request, card.Id))
                    || (LibraryPickBottomRequest.IsPick(request) && LibraryPickBottomRequest.OffersCurrentCard(state, request, card.Id))
                    || (UnityLibraryChoice.IsQuestion(request) && OffersCard(request, card.Id)
                        && TryGetUnityChoice(state, request, out _, out _, out _))))
                return true;
        }
        return false;
    }

    // A lambda over the method's own `card` parameter would allocate its closure on every call of CanInspectHiddenCard, which runs for
    // every card of every viewer (HiddenInspectionAllocationTests); a loop over the options allocates nothing.
    private static bool OffersCard(DecisionRequest request, CardInstanceId id)
    {
        for (var index = 0; index < request.Options.Count; index++)
            if (request.Options[index].Card == id) return true;
        return false;
    }

    public string GetStackDescription(MatchState state, PlayerId viewer, StackEntry entry) =>
        entry.Kind == StackItemKind.Spell && state.Cards.TryGet(entry.SourceCard) is { IsFaceDown: true }
            ? "Face-down spell"
            : entry.Kind == StackItemKind.Spell && entry.Resolution.Ability.Effects is [ModalExileSweepRecipe.ModalExileSweepEffect modal]
                ? entry.Description + ": " + modal.SelectionLabel(entry.Resolution.ChosenModes)
                : entry.Description;

    public AnnouncedPlayerDraw? GetAnnouncedPlayerDraw(MatchState state, PlayerId viewer, StackEntry entry) =>
        MagicStackAnnouncements.PlayerDraw(state, entry);

    // ------------------------------------------------------------------ setup

    /// <summary>
    /// The first reason this deck may not be played in the named format, or null when it may.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A separate entry point from <see cref="ValidateDeckForFormat"/>, because a lobby has to ask
    /// the question <em>before</em> the match exists: the rules module has no <c>Format</c> yet,
    /// because <c>Setup</c> has not run. Taking the name rather than the format object is what
    /// makes that possible - and it is the same validation, not a second copy of it, so a deck
    /// accepted by the lobby cannot be rejected by the game or the other way round.
    /// </para>
    /// <para>
    /// This is the method that turns "this deck is illegal" from an exception into a sentence a
    /// player can read. Without it, building a match for an illegal deck throws out of the engine
    /// constructor and the client sees a dropped connection instead of the reason.
    /// </para>
    /// </remarks>
    public string? ValidateDeckForConfiguration(string gameFormat, IReadOnlyList<string> deck)
    {
        ArgumentNullException.ThrowIfNull(gameFormat);

        var format = MagicFormat.ByName(gameFormat);

        if (format is null)
            return $"Unknown format '{gameFormat}'.";

        return ValidateDeck(_pool, format, deck);
    }

    /// <summary>
    /// The first reason this deck may not be played in this format, or null when it may.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Size first, then copies, then banned types, then banned cards - in that order because it is
    /// the order a deckbuilder can act on. "40 Karten, 40–40 erlaubt" tells a player to add or
    /// remove cards; "Forest ist in Limited nicht erlaubt" tells them which card is the problem; and
    /// a message about the fifth copy of a card nobody else has is a distraction from the copy
    /// limit that stopped them.
    /// </para>
    /// <para>
    /// One reason, not all of them. A deck that is 30 cards and has five Forests has two problems and
    /// the one worth saying first is the one it can fix in one step. A list of every complaint is
    /// harder to act on than the first true one, and the next call finds the next.
    /// </para>
    /// <para>
    /// Null when there is no format, rather than a constructed check: a match that named no format
    /// is a constructed game played with whatever deck was handed over, and refusing a 61-card deck
    /// there would be a rule the lobby never asked for.
    /// </para>
    /// </remarks>
    public string? ValidateDeckForFormat(MatchState state, PlayerId player, IReadOnlyList<string> deck)
    {
        if (Format is null)
            return null;

        return ValidateDeck(_pool, Format, deck);
    }

    /// <summary>
    /// The format's own check, with no match behind it.
    /// </summary>
    /// <remarks>
    /// Split out from <see cref="ValidateDeckForFormat"/> because a lobby has to ask the question
    /// before any match exists. The only thing the state was used for was turning a card id into a
    /// name, and the pool can do that on its own - so the check never needed a match and asking it
    /// without one is not a workaround but the honest shape of the thing.
    /// </remarks>
    public static string? ValidateDeck(MagicCardPool pool, MagicFormat format, IReadOnlyList<string> deck)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(deck);

        var byCard = deck
            // CR 100.2a/903.5b count English names, not printing IDs.
            .GroupBy(id => pool.Find(id)?.Name ?? id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.First(), g => g.Count(), StringComparer.OrdinalIgnoreCase);

        if (format.ValidateDeckSize(byCard.Values.Sum()) is { } size)
            return size;

        foreach (var (cardId, copies) in byCard)
        {
            var definition = pool.Find(cardId);
            var name = definition?.Name ?? cardId;

            var cardProblem = definition is null ? format.ValidateCard(name, copies) : format.ValidateDefinition(definition, copies);
            if (cardProblem is { } card)
                return card;

            // CR 903.5b, except for basic lands and for a card whose own text says how many of it a deck can have.
            if (copies > 1 && (definition is null ? format.UniqueCardNames : format.RequiresUniqueName(definition)))
                return $"{format.DisplayName} allows only one copy of {name}, because every card other than a basic land must have a different English name (CR 903.5b), and the deck holds {copies}.";

            if (definition is null)
                continue;

            // Der erste verbotene Typ, den die Karte traegt, wird genannt - nicht irgendeiner. Ein
            // Land, das zugleich Artifact waere, ist in Limited wegen "Land" verboten, und die
            // Meldung soll den Grund nennen, der zutrifft.
            var banned = format.BannedTypes.FirstOrDefault(b => definition.HasType(b));

            if (banned is not null)
                return $"{name} has the card type {banned}, which {format.DisplayName} does not allow.";

            if (format.BannedCards.Any(b => string.Equals(b, name, StringComparison.OrdinalIgnoreCase)))
                return $"{name} is not legal in {format.DisplayName}.";
        }

        return null;
    }

    /// <summary>
    /// The format this rules module plays, or null when the match is a plain constructed game.
    /// </summary>
    /// <remarks>
    /// A format on the rules module and not only on the config because the format changes rules
    /// rather than only settings: a Limited opening hand is seven cards out of forty, a player who
    /// leaves a Swiss table does not lose, and a Commander player starts with forty life. The last of
    /// those was already here through <see cref="CommanderRules"/>, and this is where the other two
    /// belong - with the thing that has to know them, not with the lobby that named the format.
    /// </remarks>
    public MagicFormat? Format { get; private set; }

    /// <summary>
    /// Whether the lobby asked for the Commander rules, whatever format it named.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="Format"/> because they are separate signals: a lobby can say
    /// "commander" without naming the format, and name the format without saying commander. Only
    /// the second is a format; only the first is an intention. Reading the intention as if it were
    /// the format made Commander unreachable through the button a host actually clicks.
    /// </remarks>
    public bool LobbyWillCommander { get; private set; }

    /// <summary>Records the lobby's Commander intent, before the rules decide anything.</summary>
    public void MerkeLobbyCommander(bool willCommander) => LobbyWillCommander = willCommander;

    /// <summary>
    /// Puts Magic's own cards into the match.
    /// </summary>
    /// <remarks>
    /// The pool is the bridge between the data layer and a running match: it owns the immutable
    /// definitions, the match's card registry owns the mutable instances, and neither has a
    /// reference to the other. Setup calls this, and so does any other path into a match.
    /// </remarks>
    public void LoadCards(MatchState state)
    {
        // Card definitions must exist before any instance can be created.
        _pool.LoadInto(state.Cards);
    }

    public void Setup(MatchState state, MatchConfig config, IRandomSource rng, IEffectRuntime runtime)
    {
        // CR 507.1-507.2: every combat phase begins with the beginning of combat step - the defending player is chosen where a
        // multiplayer game asks for it, then the active player gets priority. The "magic.combat-opening" option that opted in is
        // no longer read; its key still marks the snapshots of this sequence.
        _beginningOfCombat = true;
        _raidAttackers.Clear();
        _damagedPlayers.Clear();
        _dealtDamageToOpponent.Clear();
        ClearTurnFacts(state);
        _drawsThisTurn.Clear();
        _blessingPumps.Clear();
        _instillUses.Clear();
        _declaredAttacks.Clear();
        _counterSources.Clear();
        _animateDeadReturns.Clear();
        _animateDeadWarp = null;
        _idealSearch = null;
        _channelGrants.Clear();
        _balances.Clear();
        _commanderAbilityDrawSources.Clear();
        _castingSacrificeValues.Clear();
        // Nur wenn die Lobby ein Format genannt hat. Ohne eines wird ohne Format gespielt, und ein
        // Deck wird nicht gegen Constructed geprueft, das niemand verlangt hat: ein 40-Karten-Deck
        // in einem Spiel ohne benanntes Format ist erlaubt, weil die Spielregeln - nicht das Deck -
        // bestimmen, was erlaubt ist. Ein Match, das die 60-Karten-Regel nicht genannt hat, hat
        // keine 60-Karten-Regel.
        var named = config.Options.GetValueOrDefault("format");
        Format = string.IsNullOrWhiteSpace(named) ? null : MagicFormat.ByName(named);

        if (Format is null && !string.IsNullOrWhiteSpace(named))
        {
            throw new NotSupportedException(
                $"Unknown format '{named}'. Known: {string.Join(", ", MagicFormat.All.Select(f => f.Name))}.");
        }
        // Magic is played with two to six players, so any count in that range must work. Commander
        // is a four-player free-for-all and 2v2 is a team game; the seating decides which, and the
        // rules below never assume a duel.
        if (config.Players.Count < 2)
            throw new NotSupportedException($"Magic needs at least two players, but the match has {config.Players.Count}.");

        if (config.Players.Count > MaxPlayers)
            throw new NotSupportedException($"Magic supports at most {MaxPlayers} players, but the match has {config.Players.Count}.");

        // Die Karten ueber den Hook statt hier direkt: LoadCards ist die Schnittstelle, ueber
        // die ein Spiel seine Karten in die Engine bringt, und Setup ist nur einer von mehreren
        // Wegen, die ein Spiel betreten kann. Ein zweiter Ladepfad hiesse, die Frage zweimal zu
        // beantworten - mit dem Risiko, dass einer davon fehlt.
        LoadCards(state);
        Commander?.ResetDamageTracking();
        Commander?.RestoreDesignations(Array.Empty<CardInstanceId>());
        _signatureSpells.Clear();
        ResetOathbreakerReturns();
        _commanderReturnMove=0;
        _commanderReturnMoves.Clear();
        _commanderReturnArrivals.Clear();
        _legendKeeps.Clear();
        _graveyardOrders.Clear();
        _graveyardOrderQuestion = null;
        _graveyardOrderResolution = 0;

        state.SetTurnOrder(state.Players.Select(p => p.Id));
        ConfigureFormatTeamTurns(state, config);

        // The player who goes first skips their first draw step (CR 103.2).
        // CR 907.10b: a Commander player starts the game with 40 life instead of 20. The core
        // already carries a per-seat starting life, so this is a format decision, not a new rule.
        // CR 907.10b: a Commander player starts with 40 life.
        //
        // Zwei Wege, weil es zwei Wege in ein Kommandeursspiel gibt: ein Objekt mit CommanderRules
        // und eine Lobby, die "commander" als Format nennt. Frueher gab es nur den ersten, und der
        // zweite jetzt als zweiten zu behandeln hiesse, dass eines von beiden verloren geht - 40
        // Leben sind kein Detail, an dem man sich aussuchen darf, welcher Weg sie nimmt.
        //
        // Das Objekt zuerst, weil es das genauere ist: es sagt "das ist ein Kommandeursspiel",
        // waehrend ein Formatname im Config auch etwas sein koennte, das nur so heisst.
        var startingLife = Commander is not null
            ? Format is { CommanderMaxCopies: not null } commanderFormat
                // The Commander variants name their own number (Brawl: 25, or 30 with more than two players -
                // CR 103.4d); Commander and Commander 1v1 name CR 903.7's 40, which is what this always was.
                ? commanderFormat.StartingLifeFor(state.Players.Count)
                : CommanderRules.CommanderStartingLife
            : Format is { StartingLife: > 0 } format
                ? format.StartingLifeFor(state.Players.Count)
                : 0;

        if (startingLife > 0)
        {
            foreach (var p in state.Players)
                p.Life = startingLife;
        }

        // Apply the requested house-rule cap after format and per-player starting-life overrides.
        foreach (var player in state.Players)
        {
            player.Life = Math.Min(player.Life, MagicScoreSystem.MaximumLife);
            player.Resources.Set(MagicCardPool.LastLandPlayTurnResource, 0);
        }

        // CR 902.3-902.4: each player's vanguard card and starting life, when the match plays Vanguard.
        SetupVanguard(state, config, rng, runtime);

        var first = state.Players.First();
        state.ActivePlayer = first.Id;
        state.PriorityPlayer = first.Id;
        state.PriorityChainStart = first.Id;
        state.Phase = nameof(MagicPhase.Untap);
        state.TurnNumber = 1;
        // CR 103.8a: in a two-player game the player who plays first skips the draw step of their first turn. CR 103.8c:
        // in every other multiplayer game nobody skips it - a free-for-all, Commander, Oathbreaker or Commander Draft pod
        // of three or more, a Team vs. Team table without shared turns. CR 103.8b (Two-Headed Giant: the starting team
        // skips) and the Archenemy setups are set by their own hooks below (MagicTeamTurns.StartingTeamSkipsFirstDraw).
        state.SkipFirstDraw = state.Players.Count == 2;
        state.StartedWithPriority = first.Id;
        // CR 805: a team that shares its turns takes the first turn, and life may be shared (CR 810.4).
        BeginSharedTeamTurns(state);
        // CR 904.12c: a Supervillain Rumble game starts with a random player.
        BeginSupervillainRumble(state, config, rng, runtime);

        // The seat's deck comes from its own config entry. MatchConfig.Players is positional - the
        // engine creates state players in list order - so the index is the link. Assigning here,
        // rather than letting the pool infer it later from the seat number, is what makes a
        // file-loaded decklist actually reach the table.
        for (var seat = 0; seat < state.Players.Count && seat < config.Players.Count; seat++)
        {
            var deckListId = config.Players[seat].DeckListId;
            if (!string.IsNullOrWhiteSpace(deckListId))
                _pool.AssignDeck(state, state.Players[seat].Id, deckListId);
        }

        foreach (var player in state.Players)
        {
            var deck = _pool.GetDeck(state, player.Id);
            var handSize = Format?.StartingHandSize ?? config.StartingHandSize;

            if (deck.Count < handSize)
                throw new InvalidOperationException(
                    $"Deck for {player.Id} has only {deck.Count} cards, need at least {handSize}.");

            // Das Deck wird hier geprueft und nicht erst beim Spielen, weil ein Deck, das im Format
            // nicht erlaubt ist, kein Deck ist - es ist eine Fehlermeldung, und zwar bevor jemand
            // 40 Karten gesucht hat, um es zu reparieren.
            var illegal = ValidateDeckForFormat(state, player.Id, deck);

            if (illegal is not null)
                throw new InvalidOperationException($"Deck for {player.Id}: {illegal}");

            var commanderDefinition=Commander is null ? null
                : _pool.GetCommanderDefinitionId(config.Players[player.Id.Value].DeckListId);
            var commanderCard = commanderDefinition is null ? null : _pool.Find(commanderDefinition);
            // Every format with a commander reads MagicColorIdentity, and so does a Commander game without a named format
            // (MagicRules.CommanderIdentityTable.cs): a commander the older verified list does not know still has its
            // identity there (a Brawl planeswalker, Yuriko).
            CommanderManaIdentity.Assign(state, player.Id, commanderCard, CommanderTableIdentity(commanderCard));
            // CR 702.124, 903.4: a second commander (partner) starts in the command zone too, and the identity is both together.
            var partnerDefinition = commanderDefinition is null ? null : _pool.GetPartnerDefinitionId(config.Players[player.Id.Value].DeckListId);
            if (partnerDefinition is not null && _pool.Find(partnerDefinition) is { } partnerCard)
                CommanderManaIdentity.AddPartner(state, player.Id, partnerCard, CommanderTableIdentity(partnerCard));
            // Oathbreaker (MagicRules.Oathbreaker.cs): the Signature Spell starts in the command zone too; null elsewhere.
            var signatureDefinition = SignatureSpellDefinitionFor(config, player.Id);
            foreach (var definitionId in deck)
            {
                var libraryZone = commanderDefinition==definitionId || signatureDefinition==definitionId || partnerDefinition==definitionId
                    ? ZoneId.Of(ZoneKind.CommandZone,player.Id)
                    : ZoneId.Of(ZoneKind.Library, player.Id);
                var card = new CardInstance(
                    new CardInstanceId(state.NextCardInstanceId()),
                    definitionId,
                    libraryZone,
                    player.Id,
                    player.Id);
                state.Cards.Add(card);
                state.Zone(libraryZone).InsertAtTop(card.Id);
                if (libraryZone.Kind==ZoneKind.CommandZone && signatureDefinition==definitionId)
                    DesignateSignatureSpell(card.Id);
                else if (libraryZone.Kind==ZoneKind.CommandZone)
                {
                    Commander!.DesignateCommander(card.Id);
                    card.Tags.Add(CommanderRules.CommanderTag);
                    state.Player(player.Id).Resources.Set(partnerDefinition == definitionId && commanderDefinition != definitionId
                        ? CommanderManaIdentity.PartnerCardKey : CommanderManaIdentity.CommanderCardKey, (int)card.Id.Value);
                }
            }

            runtime.Shuffle(ZoneId.Of(ZoneKind.Library, player.Id));
            // CR 902.5: a vanguard's hand modifier changes how many cards its owner draws.
            var openingHandSize = StartingHandSizeOf(state, player.Id, config.StartingHandSize);
            // The room's opening-hand assist arranges the shuffled library before the first hand is drawn. Without
            // the option nothing runs and no random number is drawn (MagicRules.OpeningHandAssist.cs).
            if (MagicOpeningHandAssist.IsRequested(config))
                ArrangeAssistedOpeningHand(state, player.Id, openingHandSize, runtime);
            runtime.DrawCard(player.Id, openingHandSize);
        }

        SetupPlanarDecks(state, config, runtime);
        // CR 904: scheme decks and the archenemy's life total; refuses the setups the engine cannot run.
        SetupArchenemy(state, config, rng, runtime);
        // Record the final starting life total (format, table, Vanguard, Archenemy and shared team life are all
        // applied by now): "your starting life total" (Shadow of Mortality) reads it, and snapshots restore it.
        foreach (var player in state.Players)
            player.StartingLife = player.Life;

        runtime.Emit(new MatchStartedEvent(state.Players[0].Id, state.Players[1].Id));
        BeginOpeningHands(state, config, runtime, Format?.FreeFirstMulligan == true);
        BeginPlanechaseWhenReady(state, runtime);
    }

    // ------------------------------------------------------------------ validation

    public ActionResult Validate(MatchState state, GameAction action)
    {
        if (!state.TryGetPlayer(action.Player, out var player))
            return ActionResult.Rejected($"Unknown player {action.Player}.");
        if (player.HasLost)
            return ActionResult.Rejected("That player has left the game.");
        if (OpeningInProgress(state) && action is not (ApplyDecisionAction or ConcedeAction))
            return ActionResult.Rejected("Opening-hand decisions must finish before play begins.");
        if (state.PhaseContext is MagicCombatContext { HasBlockerPileChoice: true }
            && action is not (ApplyDecisionAction or ConcedeAction))
            return ActionResult.Rejected("The blocker pile replacement must finish before combat advances.");
        if (SplitSecondError(state, action) is { } splitSecond) return splitSecond;
        if (CastRestrictionError(state, action) is { } restricted) return restricted;

        return action switch
        {
            ConcedeAction => ActionResult.AcceptedResult,
            PassPriorityAction => ValidatePassPriority(state, player.Id),
            PlayCardAction play => ValidatePlayCard(state, play),
            // CR 802.2a: "defending player" of an attacking creature's ability (MagicRules.PerAttackerDefendingPlayer.cs).
            ActivateAbilityAction activate => ValidateActivateOfAttacker(state, activate),
            TakeSpecialAction { PermissionId: MagicPlanechase.RollPermission } roll => ValidatePlanarRoll(state, roll),
            TakeSpecialAction special => ValidateChannelPayment(state, special),
            DeclareAttackersAction attack => ValidateAttack(state, attack),
            DeclareBlockersAction block => ValidateBlock(state, block),
            AssignCombatDamageAction damage => ValidateCombatDamage(state, damage),
            AssignCombatDamageBatchAction batch => ValidateCombatDamageBatch(state, batch),

            // Answers are validated by the search and choice handlers, which know what each kind of
            // question means. What is checked here is the thing they all share: only the player the
            // question was asked of may answer it.
            //
            // Without this the entry fell through to "Unknown action type", so the answer never
            // reached the code that could have used it. Nothing caught that either, because the
            // check above in MatchEngine rejected the same action one line earlier — the engine said
            // "waiting for P1" and never got far enough to say it did not understand the reply.
            ApplyDecisionAction answer => ValidateDecisionAnswer(state, player.Id, answer),

            _ => ActionResult.Rejected($"Unknown action type {action.GetType().Name}."),
        };
    }

    public string? GetPhaseStepForView(MatchState state) =>
        state.Phase == nameof(MagicPhase.Combat) && state.PhaseContext is MagicCombatContext combat
            ? combat.Current switch
            {
                CombatStep.ChooseDefendingPlayer => nameof(CombatStep.ChooseDefendingPlayer),
                CombatStep.BeginningOfCombatPriority => nameof(CombatStep.BeginningOfCombatPriority),
                CombatStep.DeclareAttackers => nameof(CombatStep.DeclareAttackers),
                CombatStep.BeforeBlockersPriority => nameof(CombatStep.BeforeBlockersPriority),
                CombatStep.DeclareBlockers => nameof(CombatStep.DeclareBlockers),
                CombatStep.BeforeDamagePriority => nameof(CombatStep.BeforeDamagePriority),
                CombatStep.AssignDamage => nameof(CombatStep.AssignDamage),
                CombatStep.AfterDamagePriority => nameof(CombatStep.AfterDamagePriority),
                CombatStep.EndOfCombatPriority => nameof(CombatStep.EndOfCombatPriority),
                _ => null,
            }
            : null;

    public PlayerId? GetRequiredActionPlayerForView(MatchState state)
    {
        if (state.Phase == nameof(MagicPhase.Combat)
            && state.PhaseContext is MagicCombatContext { Current: CombatStep.ChooseDefendingPlayer }
            && state.PendingDecisions.FirstOrDefault(IsDefenderChoice) is { } request)
            return request.Player;
        if (state.Phase != nameof(MagicPhase.Combat) || state.PhaseContext is not MagicCombatContext { Current: CombatStep.AssignDamage }
            || state.PendingDecisions.Count != 0 || state.Stack.Count != 0) return null;
        var chooser = StepOwner(state);
        return state.TryGetPlayer(chooser, out var player) && !player.HasLost ? chooser : null;
    }

    private ActionResult ValidatePassPriority(MatchState state, PlayerId player)
    {
        if (state.PhaseContext is MagicCombatContext { Current: CombatStep.DeclareAttackers })
            return ActionResult.Rejected("Attackers must be declared before priority passes in the declare attackers step.");
        if (state.PhaseContext is MagicCombatContext { Current: CombatStep.AssignDamage })
            return ActionResult.Rejected("Combat damage assignment is a turn-based action, not a priority window.");
        if (state.PhaseContext is MagicCombatContext guard && guard.Current == CombatStep.DeclareBlockers)
            return ActionResult.Rejected("Blockers must be declared before priority passes in the declare blockers step.");

        if (state.PriorityPlayer != player)
            return ActionResult.Rejected($"It is {state.PriorityPlayer}'s priority.");

        if (state.PendingDecisions.Count > 0)
            return ActionResult.Rejected("A decision is still pending.");

        return ActionResult.AcceptedResult;
    }

    private static bool CastOnlyIfAnotherSpellThisTurnBlocked(MatchState state, PlayerId player, CardDefinition def) =>
        CastOnlyIfAnotherSpellThisTurnStatics.Blocked(state, player, def);

    private static bool RecipeChosenModesAreEmptyOrHybrid(CardDefinition definition, IReadOnlyList<string>? modes) =>
        modes is not { Count: > 0 } || HybridMana.Has(definition.PrintedManaCost) && modes is [var only] && HybridMana.IsChoice(only);

    private ActionResult ValidatePlayCard(MatchState state, PlayCardAction action)
    {
        if (AskTargets.IsDeferred(action)) return ValidateTargetsAskedAfterwards(state, action);
        if (AskX.IsAsked(action)) return ValidateAskedX(state, action);
        // One cast announces one X: two x: choices would be read as the first and the second silently dropped.
        if (action.ChosenModes.Count(mode => mode.StartsWith("x:", StringComparison.Ordinal)) > 1)
            return ActionResult.Rejected("A cast announces X once.");
        if (state.PhaseContext is MagicCombatContext { IsAwaitingInput: true })
            return ActionResult.Rejected("A combat declaration must finish before spells can be cast.");
        if (state.PhaseContext is MagicCombatContext { Current: CombatStep.AssignDamage })
            return ActionResult.Rejected("Spells cannot be cast during combat damage assignment.");
        if (!HoldsPriority(state, action.Player))
            return ActionResult.Rejected($"It is {state.PriorityPlayer}'s priority.");

        // CR 502.4: the legacy step driver can advance untap, but it is not a spell-casting window.
        if (state.Phase == nameof(MagicPhase.Untap))
            return ActionResult.Rejected("Spells cannot be cast during the Untap step.");

        if (state.Cards.TryGet(action.Card) is not { } card)
            return ActionResult.Rejected($"Unknown card {action.Card}.");

        // CR 702.50a: after an epic spell resolved, its controller can't cast spells for the rest of the game.
        if (Epic.CannotCast(state, action.Player) && !IsLand(state.Cards.GetDefinition(action.Card)))
            return ActionResult.Rejected("Epic: you can't cast spells for the rest of the game.");
        if (SilenceOpponentsThisTurnEffect.Bars(state, action.Player) && !IsLand(state.Cards.GetDefinition(action.Card)))
            return ActionResult.Rejected("Silence: your opponents can't cast spells this turn.");
        // "Cast ~ only if you've cast another spell this turn." (Illusory Angel).
        if (CastOnlyIfAnotherSpellThisTurnBlocked(state, action.Player, state.Cards.GetDefinition(action.Card)))
            return ActionResult.Rejected("You may cast this spell only if you've cast another spell this turn.");
        // Azor, the Lawbringer: a stamped opponent can't cast instants or sorceries on their next turn.
        if (AzorsLawEffect.Bars(state, action.Player)
            && (state.Cards.GetDefinition(action.Card).HasType(MagicCardTypes.Instant)
                || state.Cards.GetDefinition(action.Card).HasType(MagicCardTypes.Sorcery)))
            return ActionResult.Rejected("Azor's law: you can't cast instant or sorcery spells during your turn.");
        var fromCommandZone=CanCastCommanderFromCommandZone(card,action.Player);
        // Oathbreaker: the Signature Spell from the command zone, only while its Oathbreaker is on the battlefield.
        if (SignatureSpellCastRefusal(state, card, action.Player) is { } signatureRefusal) return signatureRefusal;
        var signatureCast=CanCastSignatureSpellFromCommandZone(state,card,action.Player);
        // CR 702.34a: an instant or sorcery with flashback may be cast from its owner's graveyard.
        var escaping = IsEscapeCast(card, state.Cards.GetDefinition(action.Card), action.Player, action.ChosenModes);
        var jumping = IsJumpStartCast(card, state.Cards.GetDefinition(action.Card), action.Player, action.ChosenModes);
        if (JumpStart.IsChosen(action.ChosenModes) && (!jumping || Kicker.OtherChoices(action.ChosenModes) > 0
                || !_pool.HasSpell(state.Cards.GetDefinition(action.Card).Id)
                || JumpStart.DiscardError(state, action.Player, card.Id, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("A jump-start cast is from your graveyard, discards one other card and has no other modes.");
        var retracing = IsRetraceCast(state, card, state.Cards.GetDefinition(action.Card), action.Player, action.ChosenModes);
        if (Retrace.IsChosen(action.ChosenModes) && (!retracing || Kicker.OtherChoices(action.ChosenModes) > 0
                || !_pool.HasSpell(state.Cards.GetDefinition(action.Card).Id)
                || Retrace.DiscardError(state, action.Player, card.Id, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("A retrace cast is from your graveyard, discards one land card and has no other modes.");
        jumping |= retracing;
        // Mayhem: a card discarded this turn may be cast from the graveyard for its mayhem cost (a permanent or a spell).
        var mayhem = Mayhem.IsChosen(action.ChosenModes) && Mayhem.CanCast(state, card, state.Cards.GetDefinition(action.Card), action.Player);
        if (Mayhem.IsChosen(action.ChosenModes) && (!mayhem || Kicker.OtherChoices(action.ChosenModes) > 0 || action.ChosenCostCards.Count > 0
                || !MagicCardTypes.IsPermanent(state.Cards.GetDefinition(action.Card).Types) && !_pool.HasSpell(state.Cards.GetDefinition(action.Card).Id)))
            return ActionResult.Rejected("A mayhem cast is from your graveyard the turn you discarded the card, with no other modes.");
        var disturbing = IsDisturbCast(card, state.Cards.GetDefinition(action.Card), action.Player, action.ChosenModes);
        if (Disturb.IsChosen(action.ChosenModes) && (!disturbing || Kicker.OtherChoices(action.ChosenModes) > 0 || action.ChosenCostCards.Count > 0))
            return ActionResult.Rejected("A disturb cast is from your graveyard, with no other modes or card costs.");
        mayhem |= disturbing;
        // "You may cast ~ from your graveyard as long as you control ..." (Gravecrawler): an
        // ordinary cast from the graveyard for its normal cost while the condition holds.
        var graveyardCondition = GraveyardConditionCast.IsChosen(action.ChosenModes)
            && GraveyardConditionCast.CanCast(state, card, state.Cards.GetDefinition(action.Card), action.Player);
        if (GraveyardConditionCast.IsChosen(action.ChosenModes) && (!graveyardCondition || Kicker.OtherChoices(action.ChosenModes) > 0 || action.ChosenCostCards.Count > 0))
            return ActionResult.Rejected("That graveyard cast needs its condition to hold, with no other modes or card costs.");
        mayhem |= graveyardCondition;
        // CR 702.147 aftermath: the second split face cast from its owner's graveyard.
        var aftermath = card.Zone == ZoneId.Of(ZoneKind.Graveyard, action.Player) && card.Owner == action.Player
            && _pool.SplitHasAftermath(state.Cards.GetDefinition(action.Card))
            && action.ChosenModes is ["magic.split.face:1"];
        var fromGraveyard = escaping || jumping || mayhem || aftermath || IsFlashbackCast(state, card, state.Cards.GetDefinition(action.Card), action.Player);
        // CR 715.4: the permanent half of a card on an adventure may be cast from its owner's exile.
        var fromAdventure = IsAdventureExileCast(card, action.Player, action.ChosenModes);
        // Impulse draw: an exiled card its exiler may play (ImpulsePermission), a land only with "play".
        var fromImpulse = !fromAdventure && card.Zone.Kind == ZoneKind.Exile
            && ImpulsePermission.Allows(state, card, action.Player, IsLand(state.Cards.GetDefinition(action.Card)));
        // "you may play that card without paying its mana cost" (Mind's Desire): the free impulse cast.
        var fromImpulseFree = !fromAdventure && card.Zone.Kind == ZoneKind.Exile
            && ImpulsePermission.AllowsFree(state, card, action.Player, IsLand(state.Cards.GetDefinition(action.Card)));
        if (ImpulsePermission.IsFreeChosen(action.ChosenModes) && (!fromImpulseFree || Kicker.OtherChoices(action.ChosenModes) > 0 || action.ChosenCostCards.Count > 0))
            return ActionResult.Rejected("Only a card exiled to be played without paying its mana cost may be cast that way, with no other modes or card costs.");
        fromImpulse |= fromImpulseFree;
        // Monk Class level 3: cast the exiled card after casting another spell this turn.
        var fromMonk = !fromAdventure && card.Zone.Kind == ZoneKind.Exile
            && MonkClassExile.Allows(state, card, action.Player);
        // CR 722.2a: a prepare copy in exile may be cast by the prepared permanent's controller.
        var fromPrepared = !fromAdventure && PrepareSpells.CanCast(state, card, action.Player);
        // Rogue Class level 3: play a card exiled with Rogue Class.
        var fromRogue = !fromAdventure && card.Zone.Kind == ZoneKind.Exile
            && RogueClassExile.Allows(state, card, action.Player);
        // Ninja Teen level 3: sneak a creature card from the graveyard.
        var fromSneakGraveyard = Sneak.IsChosen(action.ChosenModes)
            && NinjaTeenSneak.GrantedCost(state, card, action.Player) is not null;
        // "You may play lands from your graveyard / the top of your library." (OtherZoneLandPlays): a land play from that zone.
        var fromLandZone = card.Zone.Kind is ZoneKind.Graveyard or ZoneKind.Library && OtherZoneLandPlays.Allows(state, card, action.Player);
        // Muldrotha: one permanent card of each permanent type from the graveyard during its controller's turn (MuldrothaPermission).
        // While offers are built the type is not yet on the play (the offer is split per type afterwards, MuldrothaPermission.Expand).
        var fromMuldrotha = card.Zone.Kind == ZoneKind.Graveyard && (MuldrothaPermission.Allows(state, card, action.Player, action.ChosenModes)
            || _muldrothaOffer == card.Id && !action.ChosenModes.Any(MuldrothaPermission.IsChoice)
                && MuldrothaPermission.Playable(state, action.Player).Contains(card.Id));
        if (action.ChosenModes.Any(MuldrothaPermission.IsChoice) && !fromMuldrotha)
            return ActionResult.Rejected("Muldrotha does not let you play this card as that permanent type now.");
        // The type is judged. It is no mode of the card, and many cards below accept no mode at all.
        if (action.ChosenModes.Any(MuldrothaPermission.IsChoice))
            action = action with { ChosenModes = [.. action.ChosenModes.Where(mode => !MuldrothaPermission.IsChoice(mode))] };
        // "You may cast creature spells from the top of your library." (LibraryTopPermissions), and
        // Fortune Teller's Talent level 2's play-from-the-top after casting a spell this turn.
        var fromLibraryTop = LibraryTopPermissions.AllowsCreatureCast(state, card, action.Player)
            || LibraryTopPermissions.AllowsCastFromTop(state, card, action.Player)
            || LibraryTopPermissions.AllowsTopPlay(state, card, action.Player);
        // CR 702.170d: a plotted card may be cast from exile on a later turn, as a sorcery, without paying its mana cost.
        var fromPlot = Plot.IsChosen(action.ChosenModes) && Plot.CanCast(state, card, action.Player);
        // CR 702.143a: a foretold card may be cast from exile on a later turn for its foretell cost.
        var fromForetell = Foretell.IsChosen(action.ChosenModes) && Foretell.CanCast(state, card, action.Player);
        if (Foretell.IsChosen(action.ChosenModes) && (!fromForetell || Kicker.OtherChoices(action.ChosenModes) > 0))
            return ActionResult.Rejected("Only a card foretold on an earlier turn may be cast for its foretell cost, with no other modes.");
        // CR 702.185a: a card warp exiled may be cast by its owner after that turn, for its mana cost.
        var fromWarp = !Plot.IsChosen(action.ChosenModes) && !Warp.IsChosen(action.ChosenModes) && Warp.Allows(state, card, action.Player);
        if (Warp.IsChosen(action.ChosenModes) && (card.Zone.Kind != ZoneKind.Hand || card.Controller != action.Player))
            return ActionResult.Rejected("A warp cast is from your hand.");
        if (Plot.IsChosen(action.ChosenModes) && (!fromPlot || Kicker.OtherChoices(action.ChosenModes) > 0))
            return ActionResult.Rejected("Only a card plotted on an earlier turn may be cast this way, as a sorcery and with no other modes.");
        if (!fromCommandZone && !signatureCast && !fromGraveyard && !fromAdventure && !fromImpulse && !fromMonk && !fromRogue && !fromSneakGraveyard && !fromLandZone && !fromMuldrotha && !fromLibraryTop && !fromPlot && !fromWarp && !fromForetell && !fromPrepared && (card.Zone.Kind != ZoneKind.Hand || card.Controller != action.Player))
            return ActionResult.Rejected("Card must be in your hand or be your designated commander in your command zone.");
        if (escaping && (Kicker.OtherChoices(action.ChosenModes) > 0
                || Escape.Exiled(state, action.Player, card.Id, Escape.CostOf(state.Cards.GetDefinition(action.Card))!.Value.Exile, action.ChosenCostCards) is null
                || !MagicCardTypes.IsPermanent(state.Cards.GetDefinition(action.Card).Types) && !_pool.HasSpell(state.Cards.GetDefinition(action.Card).Id)))
            return ActionResult.Rejected("An escape cast needs enough other graveyard cards to exile and no other modes.");
        // Dread Return's flashback cost is itself the additional card cost (sacrificed creatures).
        var flashbackSacrificeCast = card.Zone == ZoneId.Of(ZoneKind.Graveyard, action.Player) && card.Owner == action.Player
            && Flashback.SacrificeCountOf(state.Cards.GetDefinition(action.Card)) > 0
            && Flashback.GrantedCost(state, card, state.Cards.GetDefinition(action.Card), _pool) is null;
        // Conflagrate's flashback cost is itself {R}{R} plus discarding the announced X.
        var conflagrateCast = card.Zone == ZoneId.Of(ZoneKind.Graveyard, action.Player) && card.Owner == action.Player
            && ConflagrateRecipe.IsChosen(action.ChosenModes)
            && ConflagrateRecipe.Matches(state.Cards.GetDefinition(action.Card));
        if (fromGraveyard && !escaping && !jumping && !mayhem && !aftermath && !flashbackSacrificeCast && !conflagrateCast && (Kicker.OtherChoices(action.ChosenModes) > 0 || action.ChosenCostCards.Count > 0 || !_pool.HasSpell(state.Cards.GetDefinition(action.Card).Id)))
            return ActionResult.Rejected("A flashback cast has no modes or additional card costs here.");

        var def = state.Cards.GetDefinition(action.Card);
        var importedDef = def;
        var faceBinding = BindSplitCast(def, action.ChosenModes, out def, out var selectedFace);
        if (!faceBinding.Accepted) return faceBinding;
        // "Choose both if you control a commander / cast using teamwork / control a Wizard": exceeding
        // the printed number of modes is legal only under the printed condition.
        if (ModalSpells.SpecOf(importedDef) is { } modalSpec
            && (modalSpec.CommanderBoth || modalSpec.TeamworkBoth || modalSpec.WizardBoth)
            && ModalSpells.ChoiceIndices(action.ChosenModes) is { } modalIndices
            && modalIndices.Length > modalSpec.EffectiveBaseMax
            && ((modalSpec.CommanderBoth && !CommanderFreeCastCondition.Matches(state, action.Player, "you control a commander"))
                || (modalSpec.TeamworkBoth && !Teamwork.IsChosen(action.ChosenModes))
                || (modalSpec.WizardBoth && !state.Battlefields.Any(card => card.Controller == action.Player
                    && HasCurrentType(state, card.Id, MagicCardTypes.Creature) && HasCurrentSubtype(state, card.Id, "Wizard")))))
            return ActionResult.Rejected(modalSpec.CommanderBoth
                ? "Choose both only if you control a commander as you cast this spell."
                : modalSpec.WizardBoth
                    ? "Choose two only if you control a Wizard as you cast this spell."
                    : "Choose both only if this spell was cast using teamwork.");
        // Gift instead-counts (Wear Down, Dewdrop Cure, Peerless Recycling): the promised cast
        // chooses the promised number (or up to it); the plain cast fewer.
        if (_pool.GetTargetSpecs(def) is [UpToTargetsSpec { GiftPromisedCount: { } promisedCount } giftSpec])
        {
            var promised = GiftCost.IsChosen(action.ChosenModes);
            if (promised ? (giftSpec.GiftPromisedExact ? action.Targets.Count != promisedCount : action.Targets.Count > promisedCount)
                         : action.Targets.Count >= promisedCount)
                return ActionResult.Rejected(promised
                    ? "A gifted cast chooses the promised number of targets."
                    : "Choosing that many targets needs the gift promised.");
        }
        // Long River's Pull: the plain cast counters only a creature spell; the promised cast any spell.
        if (def.Name == "Long River's Pull" && !GiftCost.IsChosen(action.ChosenModes)
            && action.StackTargets.Count == 1
            && state.Stack.FirstOrDefault(entry => entry.Id == action.StackTargets[0]) is { } pulledSpell
            && StackSpellTypes(state, pulledSpell) is { } pulledTypes
            && !pulledTypes.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase))
            return ActionResult.Rejected("Without the gift promised, Long River's Pull counters only a creature spell.");
        // Run Away Together: the two creatures must be controlled by different players.
        if (def.Name == "Run Away Together" && action.Targets.Count == 2
            && state.Cards.TryGet(action.Targets[0]) is { } firstChoice
            && state.Cards.TryGet(action.Targets[1]) is { } secondChoice
            && firstChoice.Controller == secondChoice.Controller)
            return ActionResult.Rejected("Run Away Together targets creatures controlled by different players.");
        ElementalBlastRecipe.Mode? blastMode = null;
        if (ElementalBlastRecipe.Candidate(def) is { } blast
            && (!blast.Accept(_pool, def) || (blastMode = blast.Select(action.ChosenModes)) is null
                || !blastMode.HasTargetShape(action.Targets, action.StackTargets)
                || action.PlayerTargets is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected($"{blast.Name} requires exactly one printed mode and its target before payment.");
        var bestowError = ValidateBestowAnnouncement(state, action, def, out var bestow);
        if (bestowError is not null) return bestowError;
        if (def.Name == BerserkRecipe.Name && (!BerserkRecipe.Accept(_pool, def) || !BeforeCombatDamage(state)
            || action.Targets is not { Count: 1 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("Berserk requires one creature target and can be cast only before the combat damage step.");
        if (def.Name == BlazeOfGloryRecipe.Name && (!BlazeOfGloryRecipe.Accept(_pool, def)
            || !BlazeOfGloryRecipe.CastWindow(state.Phase, state.PhaseContext)
            || action.Targets is not { Count: 1 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("Blaze of Glory requires one creature the defending player controls and can be cast only during combat before blockers are declared.");
        if (BeforeBlockersCast.HasRestriction(def) && !BeforeBlockersCast.Holds(state))
            return ActionResult.Rejected($"{def.Name} can be cast only during combat before blockers are declared.");
        if (CamouflageRecipe.IsAlphaCandidate(def))
        {
            if (state.ActivePlayer != action.Player || state.Phase != nameof(MagicPhase.Combat)
                || state.PhaseContext is not MagicCombatContext { Current: CombatStep.BeforeBlockersPriority })
                return ActionResult.Rejected("Camouflage can be cast only during your declare attackers step.");
            if (!CamouflageRecipe.HasBoundProgram(_pool, def)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || !VariableEntryCreatureRecipe.HasNoTargets(action.Targets, action.StackTargets, action.PlayerTargets))
                return ActionResult.Rejected("Camouflage requires its exact spell program and has no targets, modes or additional card costs.");
        }
        if (_pool.GetTargetSpecs(def) is [DividedDamageTargetSpec]
            && (selectedFace is null && action.ChosenModes.Count > 0 || action.ChosenPayment is { Count: > 0 }))
            return ActionResult.Rejected("Announce this spell's damage division before selecting its mana payment; it has no modes.");
        // A morph cast binds the synthetic face-down definition (named "Face-down creature"), whose name
        // breaks the name-based trigger supports checks; judge the printed card for that gate instead.
        if (_pool.HasUnavailableImportedTriggers(Morph.IsChosen(action.ChosenModes) ? importedDef : def))
            return ActionResult.Rejected("This card's imported triggered abilities are not fully supported.");
        if (def.OracleText.Trim().Length > 0 && BundledMagicCatalogue.HasSeparateHalf(def.SetCode, def.CollectorNumber)
            && _pool.AdventureOf(def) is null && _pool.SelectedAdventureProgram(def) is null
            && _pool.PlayableLandBackOf(def) is null && _pool.FrontFaceOf(def) is null && _pool.PlayableTransformBackOf(def) is null
            // A paired separate half registered as its own spell (loader pairing) casts as printed.
            && !_pool.HasSpell(def.Id))
            return ActionResult.Rejected("This is one half of an Adventure or Omen card; the card cannot be cast from one half.");
        if (RestrictedCounterspellRecipe.Knows(def.Name)
            && (!RestrictedCounterspellRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 } || action.StackTargets is not { Count: 1 }))
            return ActionResult.Rejected("This spell requires its complete printed program and exactly one eligible spell target.");
        if (GroundBlockSpellRecipe.Knows(def.Name)
            && (!GroundBlockSpellRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This blocking spell requires its complete printed program and has no targets or modes.");
        var filteredCreatureSweep = FilteredCreatureSweepRecipe.Knows(def.Name);
        var filteredPermanentSweep = FilteredPermanentSweepRecipe.Knows(def.Name);
        if ((filteredCreatureSweep || filteredPermanentSweep)
            && (!(filteredCreatureSweep ? FilteredCreatureSweepRecipe.Accept(_pool, def) : FilteredPermanentSweepRecipe.Accept(_pool, def))
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This sweep requires its complete printed program and has no targets or modes.");
        if (ExileSweepRecipe.Knows(def.Name)
            && (!ExileSweepRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets?.Count != (def.Name == ExileSweepRecipe.IdentityCrisis ? 1 : 0)))
            return ActionResult.Rejected("This exile spell requires its complete printed program and its printed targets.");
        if (ModalExileSweepRecipe.Knows(def.Name)
            && (ModalExileSweepRecipe.AcceptedEffect(_pool, def)?.Accepts(action.ChosenModes) != true
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This spell requires a valid selection of its printed modes before payment.");
        if (SpellRestrictionRecipe.Knows(def.Name)
            && (!SpellRestrictionRecipe.Accept(_pool, def)
                || action.ChosenModes is not ([] or [ConditionalAlternativeCost.Surge] or [ConditionalAlternativeCost.Spectacle])
                || action.ChosenCostCards is not { Count: 0 }
                || !SpellRestrictionRecipe.HasPrintedTargets(_pool.AsSpellAbility(def), action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("This spell requires its complete printed program and its printed targets.");
        if (BraingeyserRecipe.IsCandidate(def) && (!BraingeyserRecipe.Accept(_pool, def)
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 }
            || action.PlayerTargets is not { Count: 1 } || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("Braingeyser requires its complete printed program and exactly one player target.");
        if (SpellBlastRecipe.IsCandidate(def.Name, def.SetCode) && (!SpellBlastRecipe.Accept(_pool, def)
            || action.Targets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || !SpellBlastTargetMatches(state, action.StackTargets, action.ChosenModes)))
            return ActionResult.Rejected("Spell Blast requires a spell target with mana value equal to the chosen X.");
        if (ShoalCast.IsShoal(def) && def.Name == "Disrupting Shoal"
            // "Counter target spell if its converted mana cost is X.": X is announced, any spell is a legal target (CR 608.2c).
            && !(XCostActivation.TryRead(action.ChosenModes, out _) && action.StackTargets is [var shoalTarget]
                && state.Stack.FirstOrDefault(entry => entry.Id == shoalTarget) is { Kind: StackItemKind.Spell }))
            return ActionResult.Rejected("Disrupting Shoal requires an announced X and one target spell.");
        if (StreamOfLifeRecipe.IsCandidate(def) && (!StreamOfLifeRecipe.Accept(_pool, def)
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 }
            || action.PlayerTargets is not { Count: 1 } || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("Stream of Life requires its complete printed program and exactly one player target.");
        if (HowlFromBeyondRecipe.IsCandidate(def) && (!HowlFromBeyondRecipe.Accept(_pool, def)
            || action.Targets is not { Count: 1 } || action.StackTargets is not { Count: 0 }
            || action.PlayerTargets is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("Howl from Beyond requires its complete printed program and exactly one creature target.");
        if (VariableDamageSpellRecipe.Knows(def.Name) && (!VariableDamageSpellRecipe.Accept(_pool, def)
            || action.ChosenCostCards is not { Count: 0 }
            || !VariableDamageSpellRecipe.HasPrintedTargets(def, action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("This X damage spell requires its complete printed program and its printed target shape.");
        if (FixedDamageSweepRecipe.Knows(def.Name) && (!FixedDamageSweepRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || !VariableEntryCreatureRecipe.HasNoTargets(action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("This damage sweep has no targets, modes or additional card costs.");
        if (def.Name == GoblinGatheringRecipe.Name && (!GoblinGatheringRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || !VariableEntryCreatureRecipe.HasNoTargets(action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("Goblin Gathering requires its complete printed program and has no targets, modes or additional card costs.");
        if (def.Name == FlurryOfWingsRecipe.Name && (!FlurryOfWingsRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || !VariableEntryCreatureRecipe.HasNoTargets(action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("Flurry of Wings requires its complete printed program and has no targets, modes or additional card costs.");
        if (def.Name == ConfrontTheAssaultRecipe.Name)
        {
            if (!ConfrontTheAssaultRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 }
                || !VariableEntryCreatureRecipe.HasNoTargets(action.Targets, action.StackTargets, action.PlayerTargets))
                return ActionResult.Rejected("Confront the Assault requires its complete printed program and has no targets, modes or additional card costs.");
            if (!IsBeingAttackedByCreature(state, action.Player))
                return ActionResult.Rejected("You can cast Confront the Assault only while a creature is attacking you.");
        }
        if (AttackingCreatureBoostRecipe.Knows(def.Name) && (!AttackingCreatureBoostRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || !VariableEntryCreatureRecipe.HasNoTargets(action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("This attacking-creature boost has no targets, modes or additional card costs.");
        if (SelfExtraTurnRecipe.Knows(def.Name) && (!SelfExtraTurnRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || !VariableEntryCreatureRecipe.HasNoTargets(action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("This extra-turn spell has no targets, modes or additional card costs.");
        if (def.Name == SummerBloomRecipe.Name && (!SummerBloomRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || !VariableEntryCreatureRecipe.HasNoTargets(action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("Summer Bloom requires its complete printed program and has no targets, modes or additional card costs.");
        if (def.Name == ExploreSpellRecipe.Name && (!ExploreSpellRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || !VariableEntryCreatureRecipe.HasNoTargets(action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("Explore requires its complete printed program and has no targets, modes or additional card costs.");
        if (VariableEntryCreatureRecipe.Knows(def.Name) && (!VariableEntryCreatureRecipe.Accept(_pool, def)
            || action.ChosenCostCards is not { Count: 0 }
            || !VariableEntryCreatureRecipe.HasNoTargets(action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("This X creature requires its complete printed program and has no targets.");
        if (RemovalTokenSpellRecipe.Knows(def.Name)
            && (!RemovalTokenSpellRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 1 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This removal spell requires its complete printed program and exactly one card target.");
        if (GraveyardExileSpellRecipe.Knows(def.Name)
            && (!GraveyardExileSpellRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 1 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This spell requires its complete printed program and exactly one eligible graveyard card.");
        if (UpToTwoGraveyardReturnRecipe.Knows(def.Name)
            && (!UpToTwoGraveyardReturnRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 }
                || _pool.GetTargetSpecs(def) is not [GraveyardHandReturnTargets returnTargets]
                || !returnTargets.HasTargetShape(action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("This spell requires its complete printed program and the specified distinct graveyard targets.");
        if (ArtifactReanimationRecipe.Knows(def.Name)
            && (!ArtifactReanimationRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 1 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This spell requires its complete printed program and exactly one eligible artifact card.");
        if (OwnGraveyardLibraryTopRecipe.Knows(def.Name)
            && (!OwnGraveyardLibraryTopRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 }
                || !OwnGraveyardLibraryTopRecipe.HasTargetShape(action.Targets, action.StackTargets, action.PlayerTargets)))
            return ActionResult.Rejected("This spell requires its complete printed program and exactly one target card from your graveyard.");
        if ((def.Name == GraveyardSweepRecipe.Crypt || GraveyardSweepRecipe.KnowsSpell(def.Name))
            && (!(def.Name == GraveyardSweepRecipe.Crypt ? GraveyardSweepRecipe.AcceptCrypt(_pool, def)
                : GraveyardSweepRecipe.AcceptSpell(_pool, def)) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets?.Count != (def.Name == GraveyardSweepRecipe.Incursion ? 1 : 0)))
            return ActionResult.Rejected(def.Name == GraveyardSweepRecipe.Incursion
                ? "This spell requires its complete printed graveyard sweep program and exactly one player target."
                : "This card requires its complete printed graveyard sweep program and has no cast targets.");
        if (def.Name == SentinelTotemRecipe.Name && (!SentinelTotemRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Sentinel Totem requires its complete program and has no cast targets.");
        if (def.Name == RelicOfProgenitusRecipe.Name && (!RelicOfProgenitusRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Relic of Progenitus requires its complete program and has no cast targets.");
        if (def.Name == CrookOfCondemnationRecipe.Name && (!CrookOfCondemnationRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Crook of Condemnation requires its complete program and has no cast targets.");
        if (def.Name == ScrabblingClawsRecipe.Name && (!ScrabblingClawsRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Scrabbling Claws requires its complete program and has no cast targets.");
        if (def.Name == PhyrexianFurnaceRecipe.Name && (!PhyrexianFurnaceRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Phyrexian Furnace requires its complete program and has no cast targets.");
        if (def.Name == LanternOfTheLostRecipe.Name && (!LanternOfTheLostRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Lantern of the Lost requires its complete program and has no cast targets.");
        if (def.Name == NihilSpellbombRecipe.Name && (!NihilSpellbombRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Nihil Spellbomb requires its complete program and has no cast targets.");
        if (def.Name == SoulGuideLanternRecipe.Name && (!SoulGuideLanternRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Soul-Guide Lantern requires its complete program and has no cast targets.");
        if (SupplyArtifactRecipe.Knows(def.Name) && (!SupplyArtifactRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact requires its complete printed program and has no cast choices.");
        if (ManaConversionArtifactRecipe.Knows(def.Name) && (!ManaConversionArtifactRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This mana-conversion artifact requires its complete printed program and has no cast choices.");
        if (CreatureControlArtifactRecipe.Knows(def.Name) && (!CreatureControlArtifactRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact requires its complete printed program and has no cast choices.");
        if (DistinctManaArtifactRecipe.Knows(def.Name) && (!DistinctManaArtifactRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact requires its complete printed program and chooses colors only on activation.");
        if (FoodDrawArtifactRecipe.Knows(def.Name) && (!FoodDrawArtifactRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This Food requires its complete printed program and has no cast choices.");
        if (ScrySacrificeArtifactRecipe.Knows(def.Name) && (!ScrySacrificeArtifactRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact requires its complete printed scry and sacrifice program and has no cast choices.");
        if (OmenEnchantmentRecipe.Knows(def.Name) && (!OmenEnchantmentRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This Omen requires its complete printed program and has no cast choices.");
        if (EntryTeamBoostRecipe.Knows(def.Name) && (!EntryTeamBoostRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed team boost and has no cast choices.");
        if (EntryOtherCreatureCountersRecipe.Knows(def.Name) && (!EntryOtherCreatureCountersRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed entry counters and has no cast choices.");
        if (EntryGroupUntapRecipe.Knows(def.Name) && (!EntryGroupUntapRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed group untap and has no cast choices.");
        if (EntrySurveilOneCreatureRecipe.Knows(def.Name) && (!EntrySurveilOneCreatureRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed entry surveil and has no cast choices.");
        if (EntrySeekRecipe.Knows(def.Name) && (!EntrySeekRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed Seek ability and has no cast choices.");
        if (EntrySelfMillRecipe.Knows(def.Name) && (!EntrySelfMillRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed mill ability and has no cast choices.");
        if (EntryPlayerMillRecipe.Knows(def.Name) && (!EntryPlayerMillRecipe.Accept(_pool, def)
             || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
             || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed mill ability and has no cast choices.");
        if (EntryLifeChangeRecipe.Knows(def.Name) && (!EntryLifeChangeRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed life-change ability and has no cast choices.");
        if (EntryLifeDrawRecipe.IsCandidate(def.Name, def.SetCode) && (!EntryLifeDrawRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed life-gain and draw ability and has no cast choices.");
        if (EntryLootRecipe.Knows(def.Name) && (!EntryLootRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed draw-discard ability and has no cast choices.");
        if (EntryRummageRecipe.Knows(def.Name) && (!EntryRummageRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed discard-to-draw ability and has no cast choices.");
        if (EntryExploreRecipe.Knows(def.Name) && (!EntryExploreRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed Explore ability and has no cast choices.");
        if (EntryOneDamageRecipe.Knows(def.Name) && (!EntryOneDamageRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed entry damage and has no cast choices.");
        if (EntryCreatureAdjustmentRecipe.Knows(def.Name) && (!EntryCreatureAdjustmentRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed entry ability and has no cast choices.");
        if (PlainTappedCreatureRecipe.Knows(def.Name) && (!PlainTappedCreatureRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete tapped-entry program and has no cast choices.");
        if (CreatureSacrificePumpRecipe.Knows(def.Name)
            && (!CreatureSacrificePumpRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed pump program and has no cast choices.");
        if (FlailingCreatureRecipe.Knows(def.Name)
            && (!FlailingCreatureRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires both printed stat activations and has no cast choices.");
        if (SelfFlyingRecipe.Knows(def.Name, def.SetCode)
            && (!SelfFlyingRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed flight ability and has no cast choices.");
        if (PublicKeywordLossRecipe.Knows(def.Name)
            && (!PublicKeywordLossRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed keyword-loss activation and has no cast choices.");
        if (GlitteringCatRecipe.Knows(def.Name)
            && (!GlitteringCatRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed prevention program and has no cast choices.");
        if (def.Name is InfiniteHourglassRecipe.Name or ArmageddonClockRecipe.Name
            && (!(def.Name == InfiniteHourglassRecipe.Name ? InfiniteHourglassRecipe.Accept(_pool, def) : ArmageddonClockRecipe.Accept(_pool, def))
                || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact requires its complete printed counter program and has no cast choices.");
        if (MongerDamageRecipe.Knows(def.Name)
            && (!MongerDamageRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed damage activation and has no cast choices.");
        if (def.Name == SailmongerRecipe.Name
            && (!SailmongerRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Sailmonger requires its printed flying ability and has no cast choices.");
        if (PublicDefensiveActivationRecipe.Knows(def.Name)
            && (!PublicDefensiveActivationRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This permanent requires its complete printed defensive ability and has no cast choices.");
        if (PublicDiscardActivationRecipe.Knows(def.Name)
            && (!PublicDiscardActivationRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This permanent requires its complete printed discard activation and has no cast choices.");
        if (PublicTimedActivationRecipe.Knows(def.Name, def.SetCode)
            && (!PublicTimedActivationRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This permanent requires its complete printed timed activation and has no cast choices.");
        if (PublicLandAndGraveyardActivationRecipe.Knows(def.Name)
            && (!PublicLandAndGraveyardActivationRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This enchantment requires its complete printed activation and has no cast choices.");
        if (CreatureSacrificeCounterRecipe.Knows(def.Name)
            && (!CreatureSacrificeCounterRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed sacrifice-counter program and has no cast choices.");
        if (def.Name == VampiricRitesRecipe.Name
            && (!VampiricRitesRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Vampiric Rites requires its complete printed program and has no cast choices.");
        if (def.Name == GoblinBombardmentRecipe.Name
            && (!GoblinBombardmentRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Goblin Bombardment requires its complete printed program and has no cast targets or additional costs.");
        if (def.Name == AttritionRecipe.Name
            && (!AttritionRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Attrition requires its complete printed program and has no cast targets or additional costs.");
        if (def.Name == SealOfDoomRecipe.Name
            && (!SealOfDoomRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Seal of Doom requires its complete printed program and has no cast targets or additional costs.");
        if (def.Name == ExecutionersCapsuleRecipe.Name
            && (!ExecutionersCapsuleRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Executioner's Capsule requires its complete printed program and has no cast targets or additional costs.");
        if (def.Name == StrongholdAssassinRecipe.Name
            && (!StrongholdAssassinRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Stronghold Assassin requires its complete printed program and has no cast targets or additional costs.");
        if (def.Name == HaywireMiteRecipe.Name
            && (!HaywireMiteRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Haywire Mite requires both printed abilities and has no cast targets or additional costs.");
        if (FixedDeathTokenRecipe.Knows(def.Name)
            && (!FixedDeathTokenRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed death-token trigger and has no cast targets or additional costs.");
        if (SmallCreatureReanimationRecipe.Knows(def.Name)
            && (!SmallCreatureReanimationRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed death-return trigger and has no cast choices.");
        if (RaidEntryRecipe.Knows(def.Name)
            && (!RaidEntryRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed Raid trigger and has no cast choices.");
        if (OpponentDiscardEntryRecipe.Knows(def.Name)
            && (!OpponentDiscardEntryRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed discard trigger and has no cast choices.");
        if (ArtifactEntryGraveyardDrawRecipe.Knows(def.Name)
            && (!ArtifactEntryGraveyardDrawRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact requires both printed triggers and has no cast choices.");
        if (SpellCastGrowthRecipe.Knows(def.Name)
            && (!SpellCastGrowthRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed spell-cast trigger and has no cast choices.");
        if (OptionalCreatureTapRecipe.Knows(def.Name)
            && (!OptionalCreatureTapRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed optional tap trigger and has no cast choices.");
        if (BattleCryRecipe.Knows(def.Name)
            && (!BattleCryRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed battle cry trigger and has no cast choices.");
        if (def.Name == AngelicGuardianRecipe.Name
            && (!AngelicGuardianRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Angelic Guardian requires its complete printed trigger and has no cast choices.");
        if (DeathCounterDrawRecipe.Knows(def.Name)
            && (!DeathCounterDrawRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete counter and draw program and has no cast choices.");
        if (GraveyardSacrificeExileRecipe.Knows(def.Name)
            && (!GraveyardSacrificeExileRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed program and has no cast targets or additional costs.");
        if (RepeatableGraveyardExileRecipe.Knows(def.Name)
            && (!RepeatableGraveyardExileRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This permanent requires its complete printed program and has no cast targets or additional costs.");
        if (GoblinSacrificePumpRecipe.Knows(def.Name)
            && (!GoblinSacrificePumpRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed Goblin sacrifice program and has no cast choices.");
        if (def.Name == SkirkProspectorRecipe.Name
            && (!SkirkProspectorRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Skirk Prospector requires its complete printed program and has no cast choices.");
        if (CreatureSacrificeCreatureRecipe.Knows(def.Name)
            && (!CreatureSacrificeCreatureRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its complete printed program and has no choices when cast.");
        if (CreatureSacrificeAltarRecipe.Knows(def.Name)
            && (!CreatureSacrificeAltarRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This altar requires its complete printed program and has no choices when cast.");
        if (SacrificeManaArtifactRecipe.Knows(def.Name)
            && (!SacrificeManaArtifactRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This zero-cost artifact requires its complete printed mana program and has no cast choices.");
        if (MonolithArtifactRecipe.Knows(def.Name)
            && (!MonolithArtifactRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact requires its complete printed mana and untap program and casts without targets or modes.");
        if (ArtifactCountManaRecipe.Knows(def.Name)
            && (!ArtifactCountManaRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This mana source requires its complete printed program and has no choices when played.");
        if (def.Name == MoxAmberRecipe.Name
            && (!MoxAmberRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Mox Amber requires its complete printed program and has no choices when cast.");
        if (def.Name == ManaCryptRecipe.Name
            && (!ManaCryptRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Mana Crypt requires its complete upkeep and mana program and has no choices when cast.");
        if (EntryGainDualLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !EntryGainDualLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This plain dual land needs its complete entry, life and mana program and no spell choices.");
        if (TwoLifeEntryLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !TwoLifeEntryLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete two-life entry and mana program and no spell choices.");
        if (def.Name == PiranhaMarshRecipe.Name
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !PiranhaMarshRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete targeted life-loss and mana program and no spell choices.");
        if (def.Name == BojukaBogRecipe.Name
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !BojukaBogRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete targeted graveyard-exile and mana program and no spell choices.");
        if (EntryCombatLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !EntryCombatLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land requires its complete entry and mana program; choose the trigger's target after playing it.");
        if (EntryTokenLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !EntryTokenLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This token-producing land requires its complete entry and mana program and no land-play choices.");
        if (ThunderJunctionDesertRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !ThunderJunctionDesertRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This Desert needs its complete damage and mana program and no land-play choices.");
        if (SelfSacrificeLandDestructionRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !SelfSacrificeLandDestructionRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete mana and destruction program and no spell choices.");
        if (MemorialDrawAndTokensRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !MemorialDrawAndTokensRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This Memorial needs both printed abilities and no spell choices.");
        if (GraveyardSalvageLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !GraveyardSalvageLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete mana and graveyard return program and no land-play choices.");
        if (def.Name == CommandBeaconRecipe.Name
            && (!CommandBeaconRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Command Beacon needs both printed abilities and has no land-play choices.");
        if ((FlyingTokenLandRecipe.Knows(def.Name) || FixedTokenLandRecipe.Knows(def.Name))
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !(FlyingTokenLandRecipe.Accept(_pool, def) || FixedTokenLandRecipe.Accept(_pool, def))))
            return ActionResult.Rejected("This land needs its complete mana and token program and no land-play choices.");
        if (BlightedDamageLifeLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !BlightedDamageLifeLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete mana and sacrifice program and no land-play choices.");
        if (SacrificeDrawLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !SacrificeDrawLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete mana and draw program and no land-play choices.");
        if (CreatureSacrificeLandRecipe.Knows(def.Name)
            && (!CreatureSacrificeLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land needs both printed abilities and has no land-play choices.");
        if (def.Name == ScavengerGroundsRecipe.Name
            && (!ScavengerGroundsRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Scavenger Grounds needs both printed abilities and has no land-play choices.");
        if (ConditionalDrawLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !ConditionalDrawLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete mana and conditional draw program and no land-play choices.");
        if (ThresholdLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !ThresholdLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete mana and threshold program and no land-play choices.");
        if (PanoramaLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !PanoramaLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This Panorama needs both complete printed abilities and no land-play choices.");
        if (def.Name == BlightedWoodlandRecipe.Name
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !BlightedWoodlandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("Blighted Woodland needs both complete printed abilities and no land-play choices.");
        if (GenericBasicFetchLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !GenericBasicFetchLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This fetch land needs both complete printed abilities and no land-play choices.");
        if (def.Name == FabledPassageRecipe.Name
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !FabledPassageRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("Fabled Passage needs its complete conditional search and no land-play choices.");
        if (def.Name == EscapeTunnelRecipe.Name
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !EscapeTunnelRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("Escape Tunnel needs both complete printed abilities and no land-play choices.");
        if (def.Name == LandSearchActivationRecipe.VibrantCityscape
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !ImportedTextCoverage.Accept(_pool, def, unreadableLines: 0)))
            return ActionResult.Rejected("Vibrant Cityscape needs its complete printed search and no land-play choices.");
        if ((MirageFetchLandRecipe.Knows(def.Name) || LifePaymentFetchLandRecipe.Knows(def.Name))
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !ImportedTextCoverage.Accept(_pool, def, unreadableLines: 0)))
            return ActionResult.Rejected("This fetch land needs its complete printed program and no land-play choices.");
        if (EntryBounceManaLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !EntryBounceManaLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This plain bounce land needs its complete entry and mana program and no spell choices.");
        if (EntryPaymentLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !EntryPaymentLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete entry payment and mana program and no spell choices.");
        if (UrzaTronRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !UrzaTronRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This Urza land needs its complete mana program and no spell choices.");
        if (def.Name == TempleOfTheFalseGodRecipe.Name
            && (!TempleOfTheFalseGodRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This Temple needs its complete mana program and no land-play choices.");
        if (LocusLandRecipe.Knows(def.Name)
            && (!LocusLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This Locus needs its complete printed program and no land-play choices.");
        if (def.Name == PlanarNexusRecipe.Name
            && (!PlanarNexusRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Planar Nexus needs its complete printed program and no land-play choices.");
        if (UnblockableLandRecipe.Knows(def.Name)
            && (!UnblockableLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land needs its complete mana and evasion program and no land-play choices.");
        if (LandCountDualRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !LandCountDualRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This dual land needs its complete conditional entry and mana program and no spell choices.");
        if (BattleLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !BattleLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This battle land needs its complete subtype and entry program and no spell choices.");
        if (TurbulentLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !TurbulentLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This Turbulent land needs its complete subtype and entry program and no spell choices.");
        if (PlaneswalkerDualLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !PlaneswalkerDualLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This dual land needs its complete planeswalker entry and mana program and no spell choices.");
        if (DuskmournLifeLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !DuskmournLifeLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This dual land needs its complete life-threshold entry and mana program and no spell choices.");
        if (CheckLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !CheckLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This check land needs its complete subtype check and mana program and no spell choices.");
        if (TaintedLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !TaintedLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This Tainted land needs both printed mana abilities and no spell choices.");
        if (VergeLandRecipe.Knows(def.Name)
            && (!VergeLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This Verge needs both printed mana abilities and has no land-play choices.");
        if (HybridFilterLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !HybridFilterLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This filter land needs both printed mana abilities and no spell choices.");
        if (DepletionLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !DepletionLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This depletion land needs its complete entry and mana program and no spell choices.");
        if (VividLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !VividLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This Vivid land needs its complete charge and mana program and no spell choices.");
        if (MiningAndChargeLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !MiningAndChargeLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete counter and mana program and no spell choices.");
        if (IceAgeDepletionLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !IceAgeDepletionLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This depletion land needs its complete untap, upkeep and mana program and no spell choices.");
        if (TempestSkipUntapLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !TempestSkipUntapLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete mana and next-untap program and no spell choices.");
        if (CampusLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !CampusLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This Campus needs its complete tapped entry, mana and scry program and no spell choices.");
        if (ActivatedSurveilLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !ActivatedSurveilLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete entry, mana and surveil program and no spell choices.");
        if (PaidLootLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !PaidLootLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete entry, mana and draw-discard program and no spell choices.");
        if (def.Name == TerrainGeneratorRecipe.Name
            && (!TerrainGeneratorRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenPayment is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Terrain Generator needs its complete printed program and no land-play choices.");
        if (CreatureCounterLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !CreatureCounterLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This land needs its complete mana and creature-counter program and no spell choices.");
        if (IndestructibleArtifactLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !IndestructibleArtifactLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This artifact land needs its complete entry, indestructibility and mana program and no spell choices.");
        if (SurveilLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !SurveilLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This surveil land needs its complete subtype, tapped entry and surveil program and no spell choices.");
        if (PainManaLands.RequiresTappedEntry(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !ImportedTextCoverage.AcceptPainland(_pool, def)))
            return ActionResult.Rejected("This tapped pain land needs its complete entry and mana program and no spell choices.");
        if (EntryScryManaLandRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || action.ChosenPayment is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || !EntryScryManaLandRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This plain scry land needs its complete entry and mana program and no spell choices.");
        if (TargetTapDrawDiscardRecipe.Knows(def.Name)
            && (action.ChosenModes.Count != 0 || !TargetTapDrawDiscardRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This card's complete imported targeted tap draw-discard program is not supported.");
        if (TapDrawDiscardRecipe.Knows(def.Name)
            && (action.ChosenModes.Count != 0 || !TapDrawDiscardRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This card's complete imported tap draw-discard program is not supported.");
        if (ManaTapLootRecipe.Knows(def.Name)
            && (!ManaTapLootRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its printed draw-discard program and has no cast targets or modes.");
        if (PaidTapDrawRecipe.Knows(def.Name)
            && (action.ChosenModes.Count != 0 || !PaidTapDrawRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This card's complete imported paid tap draw program is not supported.");
        if (SwampCountManaRecipe.Knows(def.Name)
            && (!SwampCountManaRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || def.Name != SwampCountManaRecipe.Magus && action.ChosenPayment is not { Count: 0 }))
            return ActionResult.Rejected("This card requires its complete Swamp-count mana program and has no targets or modes.");
        if (AscendRecipe.Knows(def.Name) && (!AscendRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This ascend spell requires its complete printed program and has no targets or modes.");
        if (CreatureSelfPowerDamageRecipe.Knows(def.Name)
            && (action.ChosenModes.Count != 0 || !CreatureSelfPowerDamageRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This card's complete imported creature self-damage program is not supported.");
        if (ControlledLandCountDamageRecipe.Knows(def.Name) && (!ControlledLandCountDamageRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 1 } || action.PlayerTargets is not { Count: 0 } || action.StackTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land-count damage spell requires one creature target and has no modes or additional card costs.");
        if (LavaDamageRecipe.Knows(def.Name) && (!LavaDamageRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected($"{def.Name} requires its complete printed spell and has no modes or additional card costs.");
        if (FightSpellRecipe.Knows(def.Name)
            && (action.ChosenModes.Count != 0 || !FightSpellRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This card's complete imported creature fight program is not supported.");
        if (AlphaWallRemovalRecipe.IsCandidate(def.Name, def.SetCode)
            && (!AlphaWallRemovalRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("This printing requires its complete spell and has no modes or additional card costs.");
        if (NorthernPaladinRecipe.IsCandidate(def.Name, def.SetCode)
            && (!NorthernPaladinRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Northern Paladin is a targetless creature spell with no modes or additional card costs.");
        if (DwarvenWarriorsRecipe.IsCandidate(def.Name, def.SetCode)
            && (!DwarvenWarriorsRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Dwarven Warriors requires its complete targetless creature spell.");
        if (NoRegenerationDestructionRecipe.Knows(def.Name)
            && (action.ChosenModes is not { Count: 0 } || !NoRegenerationDestructionRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("This card requires its complete one-target destruction program and has no modes.");
        if (CreaturePowerDamageSpellRecipe.Knows(def.Name)
            && (!RecipeChosenModesAreEmptyOrHybrid(def, action.ChosenModes) || !CreaturePowerDamageSpellRecipe.Accept(_pool, def)
                || action.Targets is not { Count: 2 } || action.Targets[0] == action.Targets[1]))
            return ActionResult.Rejected("This card needs its complete creature power-damage program and two distinct targets.");
        if (ControlledCreatureCounterSpellRecipe.Knows(def.Name)
            && (!ControlledCreatureCounterSpellRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This card requires its complete creature-counter spell and has no targets or modes.");
        if (GaeasLiegeRecipe.IsCandidate(def.Name, def.SetCode)
            && (!GaeasLiegeRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Gaea's Liege has no spell targets, modes or additional costs.");
        var swampStats = SwampCreatureStatsRecipe.Knows(def.Name);
        var plagueRats = PlagueRatsRecipe.IsCandidate(def.Name, def.SetCode);
        var warlord = KeldonWarlordRecipe.IsCandidate(def.Name, def.SetCode);
        if ((swampStats || plagueRats || warlord || CreatureEntryCountDrawRecipe.Knows(def.Name))
            && (!(swampStats ? SwampCreatureStatsRecipe.Accept(_pool, def)
                : plagueRats ? PlagueRatsRecipe.Accept(_pool, def)
                : warlord ? KeldonWarlordRecipe.HasCastProgram(_pool, def) : CreatureEntryCountDrawRecipe.Accept(_pool, def))
                || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This card requires its complete creature program and has no targets or modes.");
        if (CountedAuraRecipe.Knows(def.Name)
            && (!CountedAuraRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 1 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This Aura requires its complete one-creature enchant program and has no modes.");
        if (def.Name == PrismaticOmenRecipe.Name
            && (!PrismaticOmenRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This card requires its complete land-type program and has no targets or modes.");
        if (def.Name == DryadAdditionalLandRecipe.Name
            && (!DryadAdditionalLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This card requires its complete land-type and land-play program and has no targets or modes.");
        if (StaticLandPlayRecipe.Knows(def.Name)
            && (!StaticLandPlayRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This card requires its complete land-play program and has no targets or modes.");
        if (def.Name == OptionalLandAbility.Ranger
            && (!OptionalLandAbility.AcceptRanger(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This card requires its complete land placement program and has no targets or modes.");
        // A known whole Investigate program must not fall back to an empty permanent cast.
        if (InvestigateRecipe.Knows(def.Name) && !ImportedTextCoverage.AcceptInvestigate(_pool, def))
            return ActionResult.Rejected("This card's complete imported Investigate program is not supported.");
        if (TwiddleRecipe.IsCandidate(def.Name, def.SetCode)
            && (!TwiddleRecipe.Accept(_pool, def) || action.Targets is not { Count: 1 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("Twiddle requires one permanent target and no casting mode.");
        if (def.Name == BrackishBlunderRecipe.Name
            && (!BrackishBlunderRecipe.Accept(_pool, def) || action.Targets is not { Count: 1 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("Brackish Blunder requires its complete printed program and one creature target.");
        if (def.Name == DivertDisasterRecipe.Name
            && (!DivertDisasterRecipe.Accept(_pool, def) || action.StackTargets is not { Count: 1 }
                || action.Targets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("Divert Disaster requires its complete printed program and one spell target.");
        if (TreasureSpellRecipe.Knows(def.Name))
        {
            if (action.ChosenModes.Count != 0)
                return ActionResult.Rejected("This Treasure spell has no modes.");
            if (!ImportedTextCoverage.Accept(_pool, def, 0))
                return ActionResult.Rejected("This card's complete imported Treasure spell program is not supported.");
        }
        if (def.Name == RiverguardReflexesRecipe.Name
            && (action.ChosenModes.Count != 0 || !RiverguardReflexesRecipe.Accept(_pool, def)))
            return ActionResult.Rejected("Riverguard's Reflexes requires its complete printed program and has no modes.");
        if (MagicCastingDiscardCosts.Knows(def.Name)
            && (action.ChosenModes.Count != 0 || !ImportedTextCoverage.Accept(_pool, def, 0)))
            return ActionResult.Rejected("This card's complete additional-discard casting program is not supported.");
        if (MagicCastingSacrificeCosts.Knows(def)
            && (action.ChosenModes.Count != 0 || !ImportedTextCoverage.Accept(_pool, def, 0)))
            return ActionResult.Rejected("This card's complete additional-sacrifice casting program is not supported.");
        if (_pool.HasUnavailableImportedIntimidateText(def) || _pool.HasUnavailableImportedFearText(def))
            return ActionResult.Rejected("This card's complete imported rules text is not supported.");
        if (_pool.HasUnavailableImportedEvasionText(def))
            return ActionResult.Rejected("This card's complete imported evasion text is not supported.");
        // An unread nonpermanent spell has no meaningful generic battlefield-entry behavior.
        // Refuse it before payment rather than resolving the pool's empty fallback effect.
        if ((def.HasType(MagicCardTypes.Instant) || def.HasType(MagicCardTypes.Sorcery)) && !_pool.HasSpell(def.Id)
            && _pool.SelectedAdventureProgram(def) is null)
            return ActionResult.Rejected("This spell's complete behavior is not supported.");
        // A modal spell's announced mode is consumed by its selected program (ModalSpells), not by these closed programs.
        var unannouncedModes = _pool.SelectedModalProgram(def) is null ? Kicker.OtherChoices(action.ChosenModes) : 0;
        // These closed removal programs have no mode consumer; preserve other programs' mode policy.
        if (unannouncedModes > 0
            && (def.HasType(MagicCardTypes.Instant) || def.HasType(MagicCardTypes.Sorcery))
            && _pool.AsSpellAbility(def).Effects is [DestroyEffect or ExileEffect] or [DestroyEffect or ExileEffect, ChangeLifeEffect]
                or [DestroyEffect or ExileEffect, DrawCardsEffect])
            return ActionResult.Rejected("This removal spell has no modes.");
        if (unannouncedModes > 0
            && def.HasType(MagicCardTypes.Instant)
            && (_pool.AsSpellAbility(def).Effects is [CounterTargetSpellEffect { Slot: 0 },
                ChangeLifeEffect { Value: StaticValue { Value: 3 or 5 }, Who: null }]
                or [CounterTargetSpellEffect { Slot: 0 }, LoseLifeStackControllerEffect { Slot: 0, Amount: 3 },
                    ChangeLifeEffect { Value: StaticValue { Value: 3 }, Who: null }]
                || IsCounterLifePaymentProgram(_pool.AsSpellAbility(def))))
            return ActionResult.Rejected("This counter-and-life spell has no modes.");
        if (unannouncedModes > 0
            && (def.HasType(MagicCardTypes.Instant) || def.HasType(MagicCardTypes.Sorcery))
            && _pool.AsSpellAbility(def).Effects is [DamageTargetEffect { Amount: StaticValue { Value: 2 } }, ChangeLifeEffect { Value: StaticValue { Value: 2 }, Who: null }]
                or [DamageTargetEffect { Amount: StaticValue { Value: 3 } }, ChangeLifeEffect { Value: StaticValue { Value: 3 }, Who: null }])
            return ActionResult.Rejected("This creature-damage-and-life spell has no modes.");
        if (unannouncedModes > 0
            && (def.HasType(MagicCardTypes.Instant) || def.HasType(MagicCardTypes.Sorcery))
            && !StreamOfLifeRecipe.Matches(def)
            && _pool.AsSpellAbility(def).Effects is [GainLifeTargetPlayerEffect]
                or [GainLifeTargetPlayerEffect { Value: StaticValue { Value: 4 } }, DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }]
                or [GainLifeTargetPlayerEffect { Value: StaticValue { Value: 7 } }, DrawTargetPlayerEffect { Count: 2 }])
            return ActionResult.Rejected("This healing spell has no modes.");
        if (unannouncedModes > 0
            && (def.HasType(MagicCardTypes.Instant) || def.HasType(MagicCardTypes.Sorcery))
            && _pool.AsSpellAbility(def).Effects is [ChangeLifeEffect { Value: NonnegativeValue { Base: TargetPower { Slot: 0 }
                or SumValue { Left: TargetPower { Slot: 0 }, Right: TargetToughness { Slot: 0 } } }, Who: null }])
            return ActionResult.Rejected("This target-power life spell has no modes.");
        if (unannouncedModes > 0
            && (def.HasType(MagicCardTypes.Instant) || def.HasType(MagicCardTypes.Sorcery))
            && _pool.AsSpellAbility(def).Effects is [GrantKeywordUntilEndOfTurnEffect {
                    Subject: KeywordGrantSubject.Target, TargetSlot: 0, Keywords: [MagicKeywords.Hexproof] },
                ChangeLifeEffect { Value: NonnegativeValue { Base: TargetToughness { Slot: 0 } }, Who: null }])
            return ActionResult.Rejected("This protection-and-life spell has no modes.");
        if (unannouncedModes > 0
            && (def.HasType(MagicCardTypes.Instant) || def.HasType(MagicCardTypes.Sorcery))
            && _pool.AsSpellAbility(def).Effects is [ChangeLifeEffect { Who: null, Value:
                SumValue { Left: CountBattlefieldCreatures, Right: CountBattlefieldArtifacts }
                or CountCreatureCardsInYourGraveyard or CountCreatureCardsInAllGraveyards
                or CountBattlefieldLands or CountTappedArtifactCreatureOrLandPermanents or ScaledValue { Factor: 2, Base: CountBattlefieldLands
                    or CountBasicLandTypeControlledByTargetPlayer { Slot: 0 }
                    or CountCreaturesYouControl { Kind: MagicFilter.PermanentKind.Creature } or CountCardsInHand { Yours: true } }
                or ScaledValue { Factor: 3, Base: CountBlackCreaturesControlledByTargetPlayer { Slot: 0 } } }])
            return ActionResult.Rejected("This count-life spell has no modes.");
        if (unannouncedModes > 0
            && (def.HasType(MagicCardTypes.Instant) || def.HasType(MagicCardTypes.Sorcery))
            && _pool.AsSpellAbility(def).Effects is [DrawCardsEffect { Value: CountAttackingCreatures or CountCreaturesYouControl or CountCreatureCardsInYourGraveyard or CountInstantOrSorceryCardsInYourGraveyard or CountIslandsYouControl or CountTappedCreaturesControlledByTargetPlayer or CountDistinctCreaturePowersYouControl or CountDistinctNonlandPermanentManaValuesYouControl or CountSubtypePermanents or GreatestControlledPermanentManaValue or TargetPower { Slot: 0 } }]
                or [ChooseCreatureTypeDrawEffect]
                or [DrawCardsEffect { Value: CountIslandsYouControl }, DiscardEffect { Count: 2, Whom: null }]
                or [DrawCardsEffect { Value: CountCreaturesYouControl { Kind: MagicFilter.PermanentKind.Creature } },
                    ChangeLifeEffect { Value: ScaledValue { Factor: 4, Base: CountControlledCreaturesWithPowerAtLeast { Minimum: 4 } }, Who: null }]
                or [DrawCardsEffect { Value: CountControlledCreaturesWithPowerAtLeast { Minimum: 4 } },
                    ModifyControlledCreatureStatsByValueEffect { Value: CountCardsInHand { Yours: true } }])
            return ActionResult.Rejected("This count-draw spell has no modes.");
        if (unannouncedModes > 0
            && _pool.AsSpellAbility(def).Effects is [DrawCardsEffect { Count: 3 or 4, Who: null }, HandLibraryTopEffect])
            return ActionResult.Rejected("This hand-to-library spell has no modes.");
        // The exact flat draw/hand-top program now performs both replacement stages at resolution,
        // including commanders moved by a response after casting; do not inspect zones at cast time.
        if (unannouncedModes > 0
            && (def.HasType(MagicCardTypes.Instant) || def.HasType(MagicCardTypes.Sorcery))
            && _pool.AsSpellAbility(def).Effects is [PreventAllCombatDamageUntilEndOfTurnEffect]
                or [PreventAllCombatDamageUntilEndOfTurnEffect, ChangeLifeEffect]
                or [ChangeLifeEffect, PreventAllCombatDamageUntilEndOfTurnEffect])
            return ActionResult.Rejected("This prevention spell has no modes.");
        if (unannouncedModes > 0 && IsCommanderLibraryEntryProgram(_pool.AsSpellAbility(def)))
            return ActionResult.Rejected("This library-entry spell has no modes.");
        if (unannouncedModes > 0 && IsLibraryPickGraveyardProgram(_pool.SpellEntryOf(def.Id)))
            return ActionResult.Rejected("This library-to-graveyard spell has no modes.");
        if (unannouncedModes > 0 && (IsCommanderFixedDrawProgram(_pool.AsSpellAbility(def))
                || IsCommanderDrawLifeProgram(_pool.AsSpellAbility(def)) || IsCommanderDrawDiscardProgram(_pool.AsSpellAbility(def))
                || IsCommanderTargetDrawProgram(_pool.AsSpellAbility(def))))
            return ActionResult.Rejected("This fixed-draw spell has no modes.");
        // CR 903.9b is a choice before movement, not a return offer after entering a hand/library.
        if (Commander is not null && action.Targets.Any(Commander.IsDesignatedCommander))
        {
            var ability = _pool.AsSpellAbility(def);
            var effects = ability.Effects;
            if (effects.Any(effect => effect is PutCreatureOnOwnersLibraryEffect or PutPermanentOnOwnersLibraryEffect
                    or PutSecondFromTopOfLibraryEffect or PutSecondFromTopWithControllerLifeEffect or PutAttackerOnLibraryBottomEffect)
                    && !IsCommanderLibraryEntryProgram(ability)
                || effects is [ReturnToHandEffect { ToController: false }, ScryOneEffect])
                return ActionResult.Rejected("This commander target requires an unsupported hand/library-replacement choice.");
        }
        // The pool's generic permanent fallback has no attach instruction. Do not charge a player
        // for an unread Aura that would enter without a host and immediately be put in a graveyard.
        if (AuraAttachment.IsAura(def) && !_pool.HasSpell(def.Id))
            return ActionResult.Rejected("This Aura's complete spell behavior is not supported.");
        if (EquipmentAttachment.IsEquipment(def) && !_pool.HasSpell(def.Id))
            return ActionResult.Rejected("This Equipment's complete spell behavior is not supported.");
        if (EquipmentAttachment.Read(def) is not null
            && (action.Targets.Count != 0 || action.StackTargets.Count != 0))
            return ActionResult.Rejected("This Equipment spell has no targets; equip targets are chosen on activation.");
        // CR 702.190a: a sneak cast happens any time you could cast an instant during your declare blockers step.
        var timing = (Sneak.IsChosen(action.ChosenModes) || FlashPayCast.IsChosen(action.ChosenModes)) && !IsLand(def) ? CardTiming.Instant : GetTiming(def);
        // "The next creature/sorcery card you cast this turn can be cast as though it had flash."
        if (timing == CardTiming.MainPhase && !IsLand(def)
            && (NextFlashGrant.Applies(state, action.Player, def, "creature")
                || NextFlashGrant.Applies(state, action.Player, def, "sorcery")
                // Heliod, the Warped Eclipse: "You may cast spells as though they had flash."
                || HeliodStatics.FlashFor(state, action.Player)
                || FlashPermissions.Allows(state, action.Player, def)))
            timing = CardTiming.Instant;
        if (IsLand(def) && action.ChosenPayment is { Count: > 0 })
            return ActionResult.Rejected("Playing a land cannot include an explicit spell payment.");
        if (timing==CardTiming.MainPhase
            && (!state.IsActivePlayer(action.Player) || state.Stack.Count>0))
            return ActionResult.Rejected(fromCommandZone
                ? "A main-phase commander requires your turn and an empty stack."
                : "A main-phase spell or land requires your turn and an empty stack.");

        // Preserve each card's timing inside implemented windows; untap is excluded above.
        var castable = timing switch
        {
            CardTiming.Any => !IsCombatStep(state),
            CardTiming.MainPhase => IsPrecombatOrPostcombatMain(state.Phase),
            CardTiming.Instant => true,
            CardTiming.EndStep => state.Phase == nameof(MagicPhase.End),
            _ => false,
        };

        if (!castable)
            return ActionResult.Rejected($"'{def.Name}' cannot be cast in the {state.Phase} phase.");

        if (card.HasSummoningSickness && false)
            return ActionResult.Rejected("That card is still summoning sick.");

        // Compare the live land play allowance with the player's actual plays before applying costs.
        var restriction = ModalDoubleFaced.IsBackChosen(action.ChosenModes)
            ? _pool.LandPlayRestriction(state, action.Player, TurnLandPlayBonus(state, action.Player))
            : _pool.GetRestriction(state, card, action.Player, IsLand(def) ? TurnLandPlayBonus(state, action.Player) : 0);
        if (restriction is not null)
            return ActionResult.Rejected(restriction);

        if (Casualty.IsChosen(action.ChosenModes) && (Kicker.OtherChoices(action.ChosenModes) > 0
                || CasualtyError(state, action.Player, card.Id, action.ChosenCostCards) is { } casualtyError))
            return ActionResult.Rejected("Casualty sacrifices one creature you control with enough power and has no other modes.");
        if (Emerge.CreatureIn(action.ChosenModes) is not null && (Kicker.OtherChoices(action.ChosenModes) > 0 || card.Zone.Kind != ZoneKind.Hand
                || Emerge.CostOf(state.Cards.GetDefinition(action.Card)) is null
                || EmergeError(state, action.Player, card.Id, action.ChosenModes, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("Emerge sacrifices one creature you control, from your hand, with no other modes.");
        if (WebSlinging.IsChosen(action.ChosenModes) && (Kicker.OtherChoices(action.ChosenModes) > 0 || card.Zone.Kind != ZoneKind.Hand
                || WebSlinging.CostOf(state.Cards.GetDefinition(action.Card)) is null
                || WebSlingingError(state, action.Player, card.Id, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("Web-slinging returns one tapped creature you control, from your hand, with no other modes.");
        if (BorderpostAltCost.IsChosen(action.ChosenModes) && (Kicker.OtherChoices(action.ChosenModes) > 0 || card.Zone.Kind != ZoneKind.Hand
                || BorderpostAltCost.CostOf(state.Cards.GetDefinition(action.Card)) is null
                || BorderpostError(state, action.Player, card.Id, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("The Borderpost alternative cost returns one basic land you control, from your hand, with no other modes.");
        if (Sneak.IsChosen(action.ChosenModes) && (Kicker.OtherChoices(action.ChosenModes) > 0
                || NinjaTeenSneak.CostFor(state, card, state.Cards.GetDefinition(action.Card), action.Player) is null
                || SneakError(state, action.Player, card.Id, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("Sneak returns one unblocked attacker you control during your declare blockers step, with no other modes.");
        if (Bargain.IsChosen(action.ChosenModes) && (!Kicker.IsKicked(action.ChosenModes) || Kicker.OtherChoices(action.ChosenModes) > 0
                || !Bargain.Has(state.Cards.GetDefinition(action.Card)) || BargainError(state, action.Player, card.Id, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("Bargain sacrifices one artifact, enchantment or token you control, with no other modes.");
        if (Conspire.IsChosen(action.ChosenModes) && (Kicker.OtherChoices(action.ChosenModes) > 0
                || ConspireError(state, action.Player, card.Id, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("Conspire taps two untapped creatures you control that share a color with the spell, with no other modes.");
        if (Teamwork.IsChosen(action.ChosenModes) && (Kicker.OtherChoices(action.ChosenModes) > 0
                || TeamworkError(state, action.Player, card.Id, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("Teamwork taps untapped creatures you control whose total power meets the printed number, with no other modes.");
        // Gift (optional): a gifted cast puts exactly one other hand card face down as a 2/2 creature.
        if (GiftCost.IsChosen(action.ChosenModes) && (Kicker.OtherChoices(action.ChosenModes) > 0
                || GiftCostError(state, action.Player, card.Id, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("Gift puts one card from your hand onto the battlefield face down as the additional cost.");
        // Vicious Offering's kicker: a kicked cast sacrifices exactly one eligible permanent.
        if (ViciousOffering.Of(def) && Kicker.IsKicked(action.ChosenModes)
            && (action.ChosenCostCards.Count != 1 || !ViciousOffering.Eligible(state, action.Player, card.Id, def).Contains(action.ChosenCostCards[0])))
            return ActionResult.Rejected(ViciousOffering.SacrificeErrorText(def));
        // Reveal additional cost (mandatory): a creature card from hand is revealed as announced.
        if (def.OracleText.Split('$').Select(field => field.Trim()).Any(field => RevealCastCost.IsLine(field, def.Name))
            && (!RevealCastCost.IsChosen(action.ChosenModes)
                || RevealCostError(state, action.Player, card.Id, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("As an additional cost, reveal a creature card from your hand.");
        // Discard-or-pay additional cost (mandatory): exactly one announced shape, paid as announced.
        if (DiscardOrPay.Of(def) is { } discardOrPay
            && (action.ChosenModes.Count(mode => mode.StartsWith(DiscardOrPay.ModePrefix, StringComparison.Ordinal)) != 1
                || (DiscardOrPay.IsDiscardChosen(action.ChosenModes)
                    ? DiscardOrPayError(state, action.Player, card.Id, action.ChosenCostCards) is not null
                    : action.ChosenCostCards.Count != 0
                        || (discardOrPay.IsLife && state.Player(action.Player).Life < discardOrPay.Amount))))
            return ActionResult.Rejected(discardOrPay.IsLife
                ? $"As an additional cost, discard a card or pay {discardOrPay.Amount} life."
                : "As an additional cost, discard a card or pay the printed amount.");
        // Sacrifice additional cost (mandatory): exactly one announced shape, paid as announced.
        if (CastSacrifice.Of(def) is { } castSacrifice)
        {
            var shapes = (CastSacrifice.IsSacrificeChosen(action.ChosenModes) ? 1 : 0)
                + (CastSacrifice.IsPayChosen(action.ChosenModes) ? 1 : 0)
                + (CastSacrifice.IsDiscardChosen(action.ChosenModes) ? 1 : 0);
            if (shapes != 1
                || (CastSacrifice.IsSacrificeChosen(action.ChosenModes)
                    ? CastSacrificeError(state, action.Player, card.Id, action.ChosenCostCards) is not null
                    : CastSacrifice.IsDiscardChosen(action.ChosenModes)
                        ? !castSacrifice.HasDiscardAlternative
                            || CastDiscardError(state, action.Player, card.Id, action.ChosenCostCards) is not null
                        : !castSacrifice.HasPayAlternative || action.ChosenCostCards.Count != 0))
                return ActionResult.Rejected("As an additional cost, sacrifice the printed permanents (or pay/discard as printed).");
        }
        // Return additional cost (mandatory): the printed permanents return to their owner's hand.
        if (CastReturn.Of(def) is { } castReturn
            && (!CastReturn.IsChosen(action.ChosenModes)
                || CastReturn.Error(state, action.Player, card.Id, action.ChosenCostCards, castReturn) is not null))
            return ActionResult.Rejected("As an additional cost, return the printed permanents to their owner's hand.");
        // Tap/blight-or-pay additional cost (mandatory): exactly one announced shape, paid as announced.
        if (CastTapOrPay.Of(def) is not null)
        {
            var tapOrPayShapes = (CastTapOrPay.IsTapChosen(action.ChosenModes) ? 1 : 0)
                + (CastTapOrPay.IsBlightChosen(action.ChosenModes) ? 1 : 0)
                + (CastTapOrPay.IsPayChosen(action.ChosenModes) ? 1 : 0);
            if (tapOrPayShapes != 1
                || (CastTapOrPay.IsTapChosen(action.ChosenModes)
                    ? CastTapError(state, action.Player, card.Id, action.ChosenCostCards) is not null
                    : CastTapOrPay.IsBlightChosen(action.ChosenModes)
                        ? CastBlightError(state, action.Player, card.Id, action.ChosenCostCards) is not null
                        : action.ChosenCostCards.Count != 0))
                return ActionResult.Rejected("As an additional cost, tap or blight as printed (or pay the printed amount).");
        }
        // Invigorate: the alternative cost needs a chosen opponent and a Forest under your control.
        if (InvigorateAlt.IsChosen(action.ChosenModes)
            && (InvigorateAlt.LifeOf(def) == 0 || !InvigorateAlt.ControlsForest(state, action.Player)
                || action.PlayerTargets.Count != 1
                || !OpponentsOf(state, action.Player).Contains(action.PlayerTargets[0])))
            return ActionResult.Rejected("Invigorate's alternative cost needs a Forest you control and one chosen opponent.");
        // Pitch casts: the chosen hand card is exiled and the printed life paid instead of mana.
        // A Shoal pitch announces X as the exiled card's mana value.
        if (PitchCast.IsChosen(action.ChosenModes)
            && (PitchCast.OfAny(def) is not { } pitch || card.Zone.Kind != ZoneKind.Hand
                || action.ChosenCostCards.Count != 1 || action.ChosenCostCards[0] == card.Id
                || (PitchCast.Of(def) is null) != Evoke.IsEvoked(action.ChosenModes)
                || !PitchCast.IsEligible(state, action.Player, action.ChosenCostCards[0], pitch)
                || (ShoalCast.IsShoal(def) && (!XCostActivation.TryRead(action.ChosenModes, out var pitchX)
                    || pitchX != _pool.GetManaCost(state.Cards.GetDefinition(action.ChosenCostCards[0])).TotalRequired))))
            return ActionResult.Rejected("A pitch cast exiles a matching card from your hand instead of paying mana.");
        // Flare casts: the chosen nontoken creature of the printed color is sacrificed instead of mana.
        if (Flare.IsChosen(action.ChosenModes)
            && (Flare.Of(def) is not { } flare || card.Zone.Kind != ZoneKind.Hand
                || action.ChosenCostCards.Count != 1
                || !Flare.IsEligible(state, action.Player, action.ChosenCostCards[0], flare)))
            return ActionResult.Rejected("A flare cast sacrifices a nontoken creature of the printed color instead of paying mana.");
        // Foil casts: an Island card and another card are discarded instead of mana.
        if (FoilCast.IsChosen(action.ChosenModes)
            && (FoilError(state, action.Player, card.Id, action.ChosenCostCards) is not null || card.Zone.Kind != ZoneKind.Hand))
            return ActionResult.Rejected("A foil cast discards an Island card and another card instead of paying mana.");
        // Exile casts (Weigh Down): a creature card from your graveyard is exiled as the mandatory additional cost.
        if (ExileCastCost.IsChosen(action.ChosenModes)
            && (!ExileCastCost.Of(def)
                || ExileCostError(state, action.Player, card.Id, action.ChosenCostCards) is not null))
            return ActionResult.Rejected("An exile cast exiles a creature card from your graveyard as an additional cost.");
        if (!ExileCastCost.IsChosen(action.ChosenModes) && ExileCastCost.Of(def))
            return ActionResult.Rejected("Exile a creature card from your graveyard as an additional cost.");
        // Splice: one revealed hand card whose untargeted program joins this spell for its splice cost.
        if (Splice.TryChosen(action.ChosenModes, out var spliceCard)
            && (action.ChosenModes.Count(mode => mode.StartsWith(Splice.ChoicePrefix, StringComparison.Ordinal)) != 1
                || !Splice.CanSplice(state, card, def, action.Player, spliceCard, _pool)))
            return ActionResult.Rejected("This spell cannot splice that card here.");
        // Dread Return: the flashback cost is sacrificing three creatures (a granted flashback replaces it whole).
        if (card.Zone == ZoneId.Of(ZoneKind.Graveyard, action.Player) && card.Owner == action.Player
            && Flashback.SacrificeCountOf(def) is { } sacrificeCount and > 0
            && Flashback.GrantedCost(state, card, def, _pool) is null
            && (action.ChosenCostCards.Count != sacrificeCount
                || action.ChosenCostCards.Distinct().Count() != sacrificeCount
                || action.ChosenCostCards.Contains(card.Id)
                || !action.ChosenCostCards.All(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } victim
                    && victim.Controller == action.Player && HasCurrentType(state, id, MagicCardTypes.Creature))))
            return ActionResult.Rejected($"Flashback sacrifices {sacrificeCount} creatures you control.");
        // Conflagrate: discard exactly the announced X other hand cards (main cast or flashback).
        if (ConflagrateRecipe.IsChosen(action.ChosenModes) && ConflagrateRecipe.Matches(def)
            && ConflagrateRecipe.DiscardError(state, action.Player, card.Id, action.ChosenModes, action.ChosenCostCards) is { } conflagrateError)
            return ActionResult.Rejected(conflagrateError);
        var castingCostCards = Escape.IsChosen(action.ChosenModes) || JumpStart.IsChosen(action.ChosenModes) || Retrace.IsChosen(action.ChosenModes) || ConflagrateRecipe.IsChosen(action.ChosenModes)
            || Casualty.IsChosen(action.ChosenModes) || Conspire.IsChosen(action.ChosenModes) || Teamwork.IsChosen(action.ChosenModes) || Sneak.IsChosen(action.ChosenModes) || Emerge.CreatureIn(action.ChosenModes) is not null
            || Bargain.IsChosen(action.ChosenModes) || flashbackSacrificeCast || PitchCast.IsChosen(action.ChosenModes) || Flare.IsChosen(action.ChosenModes) || FoilCast.IsChosen(action.ChosenModes) || InvigorateAlt.IsChosen(action.ChosenModes) || DiscardOrPay.IsDiscardChosen(action.ChosenModes) || CastSacrifice.IsChosen(action.ChosenModes) || CastReturn.IsChosen(action.ChosenModes) || CastTapOrPay.IsChosen(action.ChosenModes) || RevealCastCost.IsChosen(action.ChosenModes) || ExileCastCost.IsChosen(action.ChosenModes) || GiftCost.IsChosen(action.ChosenModes)
            || (ViciousOffering.Of(def) && Kicker.IsKicked(action.ChosenModes))
            || WebSlinging.IsChosen(action.ChosenModes) || BorderpostAltCost.IsChosen(action.ChosenModes) ? [] : action.ChosenCostCards;
        if ((MagicCastingSacrificeCosts.Knows(def)
                ? MagicCastingSacrificeCosts.Error(state, action.Player, card.Id, _pool.SpellEntryOf(def.Id), castingCostCards)
                : MagicCastingDiscardCosts.Error(state, action.Player, card.Id, _pool.SpellEntryOf(def.Id), castingCostCards)) is { } discardError)
            return ActionResult.Rejected(discardError);

        MagicMana.ManaCost cost;
        using (MagicMana.ForSpell(def, XValue.TryRead(action.ChosenModes, out var announcedX) ? announcedX : null))
        {
            var costCheck=SpellCostFor(state,card,def,action.Player,action.ChosenModes,out cost,action.Targets,action.PlayerTargets.Count,action.StackTargets)
                ?? SpellManaError(state, action.Player, cost, allowChannel: action.ChosenPayment is { Count: 0 });

            if (costCheck is not null)
                return ActionResult.Rejected(costCheck);

            var paymentCheck = ValidateChosenCastPayment(state, action, cost);
            if (!paymentCheck.Accepted) return paymentCheck;
        }

        // Phyrexian life payments must be covered by the caster's life total (CR 107.4f).
        if (def.PrintedManaCost is { } phyrexianCost && PhyrexianMana.ColorsOf(phyrexianCost) is { } phyrexianColors
            && PhyrexianMana.MaskOf(action.ChosenModes, phyrexianColors.Count) is { } phyrexianMask
            && state.Player(action.Player).Life < 2 * PhyrexianMana.LifeCount(phyrexianMask))
            return ActionResult.Rejected("Not enough life to pay this spell's phyrexian life costs.");

        // Toxic Deluge: X must be announced and covered by the caster's life total.
        if (ToxicDeluge.IsAdditionalXLife(def)
            && (!XValue.TryRead(action.ChosenModes, out var announcedLifeX) || announcedLifeX < 0
                || announcedLifeX > state.Player(action.Player).Life))
            return ActionResult.Rejected("Toxic Deluge requires announcing X no greater than your life total.");

        if (AuraAttachment.SupportedEnchantTarget(def) is not null
            && action.Targets.Any(target => !AuraAttachment.CanTargetHost(state, action.Player, target, def, Teams)))
            return ActionResult.Rejected("Illegal Aura target: the creature cannot be targeted by this caster.");

        if (HasColorProtectedSpellTarget(state, card.Id, action.Targets,
                selectedFace is null ? null : ProtectionColorsForDefinition(def), spell: true))
            return ActionResult.Rejected("A target has protection from this spell's color characteristics.");

        if (Overload.IsChosen(action.ChosenModes) && Overload.Program(def, _pool.AsSpellAbility(def)) is null)
            return ActionResult.Rejected("This spell cannot be overloaded.");
        if (Awaken.IsChosen(action.ChosenModes) && Awaken.CostOf(def) is null)
            return ActionResult.Rejected("This spell cannot be awakened.");
        // An awakened cast appends its target land after the spell's own targets (Awaken).
        var targetSpecs = Overload.IsChosen(action.ChosenModes) ? []
            : blastMode?.Ability.Targets ?? (bestow ? [MagicTargets.Creature] : _pool.GetTargetSpecs(def));
        if (Awaken.IsChosen(action.ChosenModes))
            targetSpecs = [.. targetSpecs, Awaken.LandTarget];
        // "Destroy X target Mountains." (Volcanic Eruption): the chosen count is the announced
        // X, or every legal Mountain when fewer exist than X (CR 601.2c).
        if (targetSpecs is [AnnouncedXTargetsSpec xTargets] && XValue.TryRead(action.ChosenModes, out var volcanoX))
        {
            var legalMountains = xTargets.GetLegalTargets(state, action.Player)
                .Count(mountain => CanTargetByShroudAndHexproof(state, action.Player, mountain, Teams));
            if (action.Targets.Count != Math.Min(volcanoX, legalMountains)
                || action.Targets.Distinct().Count() != action.Targets.Count)
                return ActionResult.Rejected("Choose X target Mountains.");
        }
        return ValidateTargets(state, targetSpecs,
            action.Targets, action.StackTargets, action.Player,
            // Invigorate's alternative cost names the opponent in the player-target channel; it is not a spell target.
            InvigorateAlt.IsChosen(action.ChosenModes) ? [] : action.PlayerTargets);
    }

    private static bool IsCombatStep(MatchState state) =>
        state.Phase == nameof(MagicPhase.Combat)
        && state.PhaseContext is MagicCombatContext combat
        && combat.Current != CombatStep.None;

    /// <summary>
    /// Checks an action's targets against what the ability says it wants.
    /// </summary>
    /// <param name="specs">The ability's printed targets, in slot order.</param>
    /// <param name="targets">Cards chosen for the slots that want cards.</param>
    /// <param name="stackTargets">Stack items chosen for the slots that want spells.</param>
    /// <param name="chooser">The player making the choice, for anything that depends on who they are.</param>
    /// <remarks>
    /// Card and stack targets are counted together, because they share slot numbering: an ability
    /// that targets a creature and then a spell needs one of each, and validating the two lists
    /// separately would let a player send a spell where a creature belongs and be accepted.
    /// </remarks>
    private ActionResult ValidateTargets(
        MatchState state,
        IReadOnlyList<ITargetSpec> specs,
        IReadOnlyList<CardInstanceId> targets,
        IReadOnlyList<StackItemId> stackTargets,
        PlayerId chooser) => ValidateTargets(state, specs, targets, stackTargets, chooser, Array.Empty<PlayerId>());

    private ActionResult ValidateTargets(MatchState state, IReadOnlyList<ITargetSpec> specs,
        IReadOnlyList<CardInstanceId> targets, IReadOnlyList<StackItemId> stackTargets,
        PlayerId chooser, IReadOnlyList<PlayerId> playerTargets)
    {
        if (playerTargets is null) return ActionResult.Rejected("Player targets must be a list.");
        // "another target creature with the same controller" (Bioshift): two different objects under one controller.
        if (specs is [_, EntryPermanentTargetSpec { SameControllerAsFirst: true }] && targets.Count == 2
            && (targets[0] == targets[1] || state.Cards.TryGet(targets[0]) is not { } first || state.Cards.TryGet(targets[1]) is not { } second
                || first.Controller != second.Controller))
            return ActionResult.Rejected($"Illegal target {targets[1]}.");
        if (specs is [DividedDamageTargetSpec divided])
            return ValidateDividedTargets(state, divided, targets, stackTargets, chooser, playerTargets);
        if (specs is [DividedDamageAmongSpec among])
            return ValidateDividedAmongTargets(state, among, targets, stackTargets, chooser, playerTargets);
        if (specs is [DividedCountersAmongSpec dividedCounters])
            return ValidateDividedCountersAmongTargets(state, dividedCounters, targets, stackTargets, chooser, playerTargets);
        if (specs is [OneOrTwoDamageTargetsSpec oneOrTwo])
            return ValidateOneOrTwoDamageTargets(state, oneOrTwo, targets, stackTargets, chooser, playerTargets);
        if (specs is [EvenDivideTargetsSpec evenDivide])
            return ValidateEvenDivideTargets(state, evenDivide, targets, stackTargets, chooser, playerTargets);
        if (specs is [AnnouncedXTargetsSpec announcedX])
            return ValidateAnnouncedXTargets(state, announcedX, targets, stackTargets, chooser, playerTargets);
        if (specs is [UpToTargetsSpec upTo])
            return ValidateUpToTargets(state, upTo, targets, stackTargets, chooser, playerTargets);
        if (specs is [CardsInSingleGraveyardTargetSpec singleGraveyard])
            return ValidateCardsInSingleGraveyardTargets(state, singleGraveyard, targets, stackTargets, chooser, playerTargets);
        if (specs is [AnyNumberPlayerTargetsSpec])
            return ValidateAnyNumberPlayerTargets(state, targets, stackTargets, playerTargets, chooser);
        if (specs is [SchemeTargetSlots schemeSlots])
            return ValidateSchemeTargets(state, schemeSlots, targets, stackTargets, chooser, playerTargets);
        if (specs is [GraveyardHandReturnTargets graveyard])
            return graveyard.HasTargetShape(targets, stackTargets, playerTargets)
                && targets.All(id => graveyard.IsLegalTarget(state, chooser, id))
                && graveyard.TargetsShareCreatureType(state, targets)
                    ? ActionResult.AcceptedResult
                    : ActionResult.Rejected($"Choose {graveyard.Describe()}.");
        // Single-spec damage/player abilities take exactly one target in their channel; a combined modal
        // program concatenates several specs (card, player and stack channels side by side) and the slot
        // walk below validates each spec in its own channel.
        if (specs is [DamageTargetSpec]
            && (stackTargets.Count != 0 || targets.Count + playerTargets.Count != 1))
            return ActionResult.Rejected("This damage ability needs exactly one card or player target.");
        if (specs is [PlayerTargetSpec]
            && (targets.Count != 0 || stackTargets.Count != 0 || playerTargets.Count != 1))
            return ActionResult.Rejected("This player-target ability needs exactly one player and no other targets.");
        // "up to one target ...": choosing no target is legal (CR 601.2c).
        if (UpToOneTarget.AllowsNone(specs) && targets.Count == 0 && stackTargets.Count == 0 && playerTargets.Count == 0)
            return ActionResult.AcceptedResult;
        if (specs.Count == 0)
            return targets.Count == 0 && stackTargets.Count == 0 && playerTargets.Count == 0
                ? ActionResult.AcceptedResult
                : ActionResult.Rejected("This spell or ability has no targets.");

        var required = specs.Sum(s => s is TargetSpec t ? t.Count : 1);

        // A multi-spec program with an "up to N" slot (Torrent of Souls) takes anywhere from
        // that slot's minimum to its maximum; every other slot is exact.
        if (specs.Any(s => s is UpToTargetsSpec))
        {
            var minTotal = specs.Sum(s => s switch { TargetSpec t => t.Count, UpToTargetsSpec u => u.Min, _ => 1 });
            var maxTotal = specs.Sum(s => s switch { TargetSpec t => t.Count, UpToTargetsSpec u => u.Max, _ => 1 });
            var total = targets.Count + stackTargets.Count + playerTargets.Count;
            if (total < minTotal || total > maxTotal)
                return ActionResult.Rejected($"Needs between {minTotal} and {maxTotal} target(s), got {total}.");
        }
        else if (targets.Count + stackTargets.Count + playerTargets.Count != required)
            return ActionResult.Rejected($"Needs exactly {required} target(s), got {targets.Count + stackTargets.Count + playerTargets.Count}.");

        // Walk the slots in order, keeping player, stack and physical-card channels distinct.
        // A PlayerTargetSpec consumes a player and a StackTargetSpec a stack item. An item that has already left is
        // rejected here rather than at resolution, so a counter cannot be aimed at a spell that is
        // no longer there.
        var cardIndex = 0;
        var stackIndex = 0;
        var playerIndex = 0;
        HashSet<(ITargetSpec, CardInstanceId)>? grouped = null;

        for (var i = 0; i < specs.Count; i++)
        {
            if (specs[i] is UpToTargetsSpec upToSlot)
            {
                // Consume between Min and Max card targets, leaving later slots their minimum.
                var laterMin = specs.Skip(i + 1).Sum(s => s switch { TargetSpec t => t.Count, UpToTargetsSpec u => u.Min, _ => 0 });
                var available = targets.Count - cardIndex - laterMin;
                var take = Math.Clamp(available, 0, upToSlot.Max);
                if (take < upToSlot.Min)
                    return ActionResult.Rejected($"Choose at least {upToSlot.Min} target(s) for {upToSlot.Describe()}.");
                for (var taken = 0; taken < take; taken++)
                {
                    var chosen = targets[cardIndex];
                    if (!upToSlot.Single.IsLegalTarget(state, chosen, chooser)
                        || targets.Take(cardIndex).Contains(chosen))
                        return ActionResult.Rejected($"Illegal target {chosen}.");
                    if (!CanTargetByShroudAndHexproof(state, chooser, chosen, Teams))
                        return ActionResult.Rejected("The permanent cannot be targeted by this player.");
                    cardIndex++;
                }
                continue;
            }
            if (specs[i] is DamageTargetSpec damageSpec)
            {
                if (playerTargets.Count == 1)
                {
                    if (PlayerShroudStatics.HoldsFor(state, playerTargets[0]))
                        return ActionResult.Rejected("The selected player has shroud.");
                    if (GainPlayerHexproofUntilEndOfTurnEffect.Holds(state, playerTargets[0])
                        || PlayerHexproofStatics.HoldsFor(state, playerTargets[0], chooser, Teams))
                        return ActionResult.Rejected("The selected player has hexproof.");
                    if (PlayerProtection.FromEverything(state, playerTargets[0]))
                        return ActionResult.Rejected("The selected player has protection from everything.");
                    if (!damageSpec.GetLegalPlayerTargets(state, chooser).Contains(playerTargets[0]))
                        return ActionResult.Rejected("The selected player is not a legal damage target.");
                    continue;
                }
                // Validate the selected object directly; rebuilding its whole menu is quadratic in offer generation.
                if (!damageSpec.IsLegalPermanentTarget(state, targets[0], chooser))
                    return ActionResult.Rejected("The selected permanent is not a legal damage target.");
                // Continue through the ordinary physical-target protection checks below.
            }
            if (specs[i] is ISpellOrPermanentTarget hybrid)
            {
                // The choice sits in exactly one channel; a remaining stack choice for this slot is
                // consumed from the stack, anything else is the battlefield permanent.
                if (stackIndex < stackTargets.Count && hybrid.GetLegalStackTargets(state, chooser).Contains(stackTargets[stackIndex]))
                {
                    stackIndex++;
                    continue;
                }
                if (cardIndex >= targets.Count)
                    return ActionResult.Rejected($"Target slot {i} needs a spell or a nonland permanent.");
                if (state.Cards.TryGet(targets[cardIndex]) is null || !hybrid.IsLegalTarget(state, targets[cardIndex], chooser))
                    return ActionResult.Rejected($"Illegal target {targets[cardIndex]}.");
                if (!CanTargetByShroudAndHexproof(state, chooser, targets[cardIndex], Teams))
                    return ActionResult.Rejected("The permanent cannot be targeted by this player.");
                cardIndex++;
                continue;
            }
            if (specs[i] is PlayerTargetSpec playerSpec)
            {
                if (playerIndex >= playerTargets.Count
                    || PlayerShroudStatics.HoldsFor(state, playerTargets[playerIndex])
                    || GainPlayerHexproofUntilEndOfTurnEffect.Holds(state, playerTargets[playerIndex])
                    || PlayerHexproofStatics.HoldsFor(state, playerTargets[playerIndex], chooser, Teams)
                    || PlayerProtection.FromEverything(state, playerTargets[playerIndex])
                    || !playerSpec.GetLegalPlayerTargets(state, chooser, Teams).Contains(playerTargets[playerIndex]))
                    return ActionResult.Rejected("The selected player is not a legal target.");
                playerIndex++;
                continue;
            }
            if (specs[i] is StackTargetSpec stack)
            {
                if (stackIndex >= stackTargets.Count)
                    return ActionResult.Rejected($"Target slot {i} needs a spell or ability on the stack.");

                // Checked against the spec's own legal list, not merely "is it on the stack". A
                // client's answer is untrusted input: without this, Negate could be aimed at an
                // opponent's creature spell, the cast would be accepted, and the card would silently
                // do nothing - the exact failure Counterspell's own test was written to prevent.
                if (!stack.GetLegalStackTargets(state, chooser).Contains(stackTargets[stackIndex]))
                {
                    var legal = stack.Describe();
                    return ActionResult.Rejected(
                        $"Target {stackTargets[stackIndex]} is not a legal target for {legal}.");
                }

                stackIndex++;
                continue;
            }

            if (cardIndex >= targets.Count)
                return ActionResult.Rejected($"Target slot {i} needs a card.");

            // A removed physical object is illegal before any spec predicate dereferences it.
            if (state.Cards.TryGet(targets[cardIndex]) is not { } targetCard)
                return ActionResult.Rejected($"Illegal target {targets[cardIndex]}.");
            // Phased out (CR 702.26): treated as though it does not exist, so it cannot be targeted.
            if (targetCard.PhasedOut)
                return ActionResult.Rejected($"Illegal target {targets[cardIndex]}: it is phased out.");

            if (specs[i] is TargetSpec single && !single.IsLegalTarget(state, targets[cardIndex], chooser))
                return ActionResult.Rejected($"Illegal target {targets[cardIndex]}.");

            if (specs[i] is ArtifactCreatureOrLandTargetSpec union && !union.IsLegalTarget(state, targets[cardIndex]))
                return ActionResult.Rejected($"Illegal target {targets[cardIndex]}.");

            if (specs[i] is BattlefieldLandTargetSpec land && !land.IsLegalTarget(state, targets[cardIndex]))
                return ActionResult.Rejected($"Illegal target {targets[cardIndex]}.");

            if (specs[i] is EntryPermanentTargetSpec entry && !entry.IsLegalTarget(state, targets[cardIndex], chooser, Teams))
                return ActionResult.Rejected($"Illegal target {targets[cardIndex]}.");

            if (!CanTargetByShroudAndHexproof(state, chooser, targets[cardIndex], Teams))
                return ActionResult.Rejected("The permanent cannot be targeted by this player.");

            // CR 115.3: one "N target" word names N different objects.
            if (MultiTargetGroup.IsGroup(specs[i]) && !(grouped ??= new()).Add((specs[i], targets[cardIndex])))
                return ActionResult.Rejected("The same object cannot be chosen twice for one target word.");

            cardIndex++;
        }

        return ActionResult.AcceptedResult;
    }

    /// <summary>Checks the ordinary activation windows represented by this module.</summary>
    private static string? AbilityPhaseError(MatchState state, ActivatedAbility? ability = null)
    {
        // CR 117.1b / 605.3a: ordinary and mana abilities may be activated with priority,
        // including upkeep, draw and end steps. Untap has no priority (CR 502.4).
        if (state.PhaseContext is null && state.Phase is
            nameof(MagicPhase.Upkeep) or nameof(MagicPhase.Draw) or
            nameof(MagicPhase.PrecombatMain) or nameof(MagicPhase.PostcombatMain) or
            nameof(MagicPhase.End))
            return null;

        // CR 507.2 / 508.2 / 509.2: combat priority windows allow ordinary and mana abilities.
        if (state.Phase == nameof(MagicPhase.Combat)
            && state.PhaseContext is MagicCombatContext combat && combat.Current.IsPriorityWindow())
            return null;

        return $"Abilities cannot be activated during the {state.Phase} step in this implementation.";
    }

    public bool AllowsActionDuringDecision(MatchState state, GameAction action)
    {
        // CR 104.3a: conceding is immediate, even while another player owes a choice.
        if (action is ConcedeAction)
            return true;

        if (action is TakeSpecialAction { PermissionId: ChannelPayment })
            return HasManaPaymentWindow(state, action.Player);
        if (action is not ActivateAbilityAction activate || !HasManaPaymentWindow(state, action.Player))
            return false;

        var card = state.Cards.TryGet(activate.Card);
        if (card is null || card.Zone.Kind != ZoneKind.Battlefield || card.Controller != action.Player || card.IsFaceDown)
            return false;

        return GetCurrentActivatedAbilities(state, card)
            .Any(ability => ability.Id == activate.AbilityId && ability.IsManaAbility);
    }

    private bool HasManaPaymentWindow(MatchState state, PlayerId player)
    {
        if (state.PendingDecisions.Count != 1) return false;
        var request = state.PendingDecisions[0];
        if (request.Kind != DecisionKind.PayMana || request.Player != player
            || !TryGetPaymentCost(state, request.Id, out var payer, out _) || payer != player
            || !state.PendingPayments.ContainsKey(request.Id))
            return false;
        var boundSpell = _unpaidSpells.TryGetValue(request.Id, out var spell)
            && state.Stack.Any(entry => entry.Id == spell.Entry && entry.SourceCard == spell.Card);
        var boundEffect = TryGetOpenPayment(state, request.Id, NullRuntime.Instance, out var effect) && effect.Modal is null
            && state.Stack.Any(entry => entry.Id == effect.Entry.Id && entry.SourceCard == effect.Entry.SourceCard);
        return boundSpell || boundEffect || TryGetSpellbombPayment(state, request, out _) || TryGetOptionalPayment(state, request, out _, out _);
    }

    public int ApplyPlayerDamage(MatchState state, IEffectRuntime runtime, PlayerDamage damage)
    {
        // Artist's Talent: noncombat damage to an opponent from a source its controller controls
        // deals that much plus the bonus instead (a damage replacement, before prevention).
        if (NoncombatDamageBonus.ForPlayer(state, damage) is > 0 and var bonus)
            damage = damage with { Amount = damage.Amount + bonus };
        // Furnace of Rath / Dictate of the Twin Gods: double every damage event (once per
        // such permanent). The ordering against the Artist's Talent bonus above is the
        // source controller's choice; the bonus applies first here.
        if (damage.Amount > 0)
        {
            var doubled = DamageDoublingStatics.Doubled(state, damage.Amount);
            if (doubled != damage.Amount)
            {
                runtime.Log($"Damage to {damage.Target} is doubled by a damage-doubling permanent.");
                damage = damage with { Amount = doubled };
            }
        }
        var canPrevent = damage.Amount > 0 && !DamageCantBePreventedThisTurnEffect.Applies(state);
        // Rith's Charm / Dromoka's Command: all damage a chosen or targeted source would deal this turn.
        if (canPrevent && PreventAllDamageBySource.Applies(state, damage.Source))
        {
            runtime.Log($"Damage from {state.Cards.GetDefinition(damage.Source).Name} to {damage.Target} is prevented for the turn.");
            return 0;
        }
        // Static prevention shields printed on permanents (DamagePreventionStatics).
        if (canPrevent && DamagePreventionStatics.PreventsPlayerDamage(state, damage.Source, damage.Target, damage.IsCombat))
        {
            runtime.Log($"Damage to {damage.Target} is prevented by a static shield.");
            return 0;
        }
        // Safe Passage: all damage to the player and creatures they control is prevented this turn.
        if (canPrevent && PreventAllDamageToYouAndControlledCreaturesEffect.PreventsPlayerDamage(state, damage.Target))
        {
            runtime.Log($"Damage to {damage.Target} is prevented by an all-damage prevention effect.");
            return 0;
        }
        // CR 615: a "prevent the next N damage" shield (Conservator) absorbs damage before it
        // lands; the shield is keyed by turn and used up as it prevents.
        if (canPrevent)
        {
            var shieldKey = PreventNextDamageToYouEffect.Key(state.TurnNumber);
            var shield = state.Player(damage.Target).Resources[shieldKey];
            if (shield > 0)
            {
                var prevented = Math.Min(shield, damage.Amount);
                state.Player(damage.Target).Resources.Set(shieldKey, shield - prevented);
                damage = damage with { Amount = damage.Amount - prevented };
                runtime.Log(FormattableString.Invariant($"Damage to {damage.Target} is prevented ({prevented} prevented)."));
                if (damage.Amount == 0) return 0;
            }
        }
        // Thunderstaff: an untapped Thunderstaff the target controls prevents 1 combat damage
        // from a creature.
        if (canPrevent && damage.Amount > 0 && damage.IsCombat && ThunderstaffStatics.PreventsOne(state, damage))
        {
            damage = damage with { Amount = damage.Amount - 1 };
            runtime.Log($"1 combat damage to {damage.Target} is prevented by Thunderstaff.");
            if (damage.Amount == 0) return 0;
        }
        // CR 702.16: protection from everything prevents all damage to the protected player.
        if (canPrevent && damage.Amount > 0 && PlayerProtection.FromEverything(state, damage.Target))
        {
            runtime.Log($"Damage to {damage.Target} is prevented by protection from everything.");
            return 0;
        }
        // CR 615.7: a "next time this source would deal damage to you" shield prevents this damage and is used up.
        if (canPrevent && damage.Amount > 0 && ChooseSourceShieldEffect.TryConsume(state, damage.Source, damage.Target))
        {
            runtime.Log($"Damage from {state.Cards.GetDefinition(damage.Source).Name} to {damage.Target} is prevented.");
            return 0;
        }
        // Reverse Damage: the same one-shot shield, but the prevented damage is gained as life.
        if (canPrevent && damage.Amount > 0 && ReverseDamageChoiceEffect.TryConsume(state, damage.Source, damage.Target))
        {
            runtime.Log($"Damage from {state.Cards.GetDefinition(damage.Source).Name} to {damage.Target} is prevented; {damage.Target} gains {damage.Amount} life.");
            runtime.GainLife(damage.Target, damage.Amount);
            return 0;
        }
        // CR 615: prevented combat damage never causes life loss, lifelink or Commander history.
        if (canPrevent && damage.IsCombat && (PreventAllCombatDamageUntilEndOfTurnEffect.Applies(state)
            || PreventAllCombatDamageToPlayersThisTurnEffect.Applies(state)
            || PreventCombatDamageToYouAndControlledCreaturesThisTurnEffect.PreventsPlayer(state, damage.Target)
            || PreventCombatDamageByTargetEffect.Applies(state, damage.Source)
            || PreventCombatDamageByCreaturesWithoutPlusOneCounterThisTurnEffect.Prevents(state, damage.Source)
                || PreventCombatDamageByGroupThisTurnEffect.Prevents(state, damage.Source)
            || PreventCombatDamageByCreaturesOtherThanTargetThisTurnEffect.Prevents(state, damage.Source)
            || PreventCombatDamageToAndByTargetEffect.Applies(state, damage.Source)))
            return 0;
        // Veteran Bodyguard: combat damage from an unblocked creature that would be dealt
        // to its controller is dealt to the untapped Bodyguard instead (after prevention,
        // so a shield that stops the damage leaves nothing to redirect).
        if (damage.Amount > 0 && damage.IsCombat
            && VeteranBodyguardStatics.RedirectTarget(state, damage) is { } bodyguard)
        {
            var redirected = DealSourceDamageToPermanent(state, runtime, damage.Source, bodyguard.Id,
                damage.Amount, "Veteran Bodyguard", combat: true);
            runtime.Log($"Damage to {damage.Target} is dealt to {state.Cards.GetDefinition(bodyguard.Id).Name} instead.");
            return redirected;
        }
        // Worship / Ali from Cairo: damage that would reduce the life total below the floor stops there.
        // Infect replaces the life loss with poison counters, so the floor does not cap its amount.
        if (damage.Amount > 0 && !SourceHasDamageKeyword(state, damage.Source, MagicKeywords.Infect)
            && LifeFloorStatics.FloorFor(state, damage.Target) is { } floor)
        {
            var capped = Math.Max(0, Math.Min(damage.Amount, state.Player(damage.Target).Life - floor));
            if (capped < damage.Amount)
            {
                runtime.Log($"Damage to {damage.Target} is reduced so their life total does not drop below {floor}.");
                damage = damage with { Amount = capped };
            }
        }
        // Track creatures that dealt damage to a player this turn (Reciprocate, Retaliate).
        if (damage.Amount > 0 && !state.Player(damage.Target).HasLost
            && state.Cards.TryGet(damage.Source) is not null && HasCurrentType(state, damage.Source, MagicCardTypes.Creature))
            DealtDamageToPlayerThisTurn.Mark(state, damage.Source, damage.Target);
        // CR 120.3a: the supported plain damage result is life loss. The instruction/event retain
        // source and combat identity; direct LoseLife callers remain distinct, non-damage operations.
        var recipient = _damageLifelinkBatch?.SourceOverride is { } original && original.Source == damage.Source
            ? original.Recipient : LifelinkRecipient(state, damage.Source);
        // Eye for an Eye: if the stamped source is dealing this damage to you, its
        // controller takes the same amount after the damage lands (consumed here so
        // the amount is the final, post-replacement one).
        CardInstanceId eyeCard = default;
        var eyeBurns = damage.Amount > 0
            && EyeForAnEyeStatics.TryConsume(state, damage.Source, damage.Target, out eyeCard);
        // CR 702.90b: damage from a source with infect gives poison counters instead of causing life loss.
        if (SourceHasDamageKeyword(state, damage.Source, MagicKeywords.Infect))
            PoisonDamage.Give(state, runtime, damage.Target, damage.Amount);
        else
            runtime.LoseLife(damage.Target, damage.Amount);
        // CR 702.164c: toxic adds poison counters to combat damage dealt to a player.
        if (damage.IsCombat) PoisonDamage.Give(state, runtime, damage.Target, PoisonDamage.ToxicOf(state, damage.Source));
        // CR 120.3f: this is a damage consequence, never an ordinary LoseLife side effect.
        RecordDamageLife(state, runtime, damage.Source, recipient, damage.Amount);
        RecordPlayerDamaged(state, damage.Target, damage.Amount);
        RecordDealtDamageToOpponent(state, damage);
        CollectPlayerDamageTriggers(state, runtime, damage);
        if (eyeBurns && damage.Controller.IsValid
            && state.TryGetPlayer(damage.Controller, out var eyeVictim) && !eyeVictim.HasLost)
        {
            runtime.Log($"Eye for an Eye deals {damage.Amount} damage to {damage.Controller}.");
            runtime.DealDamageToPlayer(new PlayerDamage(eyeCard, damage.Target, damage.Controller, damage.Amount));
        }
        // CR 903.10a: only actual combat damage by this designated physical commander counts.
        if (damage.IsCombat && Commander?.IsDesignatedCommander(damage.Source) == true)
            Commander.RecordDamageTaken(state, damage.Target, damage.Amount, damage.Source, kampfschaden: true);
        return damage.Amount;
    }

    // Priority is checked separately by ValidateActivate. This is an announcement, not resolution, condition.
    private static bool IsSorceryActivationWindow(MatchState state, PlayerId player) =>
        state.IsActivePlayer(player) && state.Stack.Count == 0 && state.PhaseContext is null
        && IsPrecombatOrPostcombatMain(state.Phase);

    private static bool CanActivateWithoutControl(CardDefinition definition, ActivatedAbility ability) =>
        VariableEntryCreatureActivations.AllowsAnyPlayer(definition, ability) || FlailingCreatureRecipe.Supports(definition, ability)
        || MongerDamageRecipe.Supports(definition, ability) || SailmongerRecipe.Supports(definition, ability)
        || PublicDefensiveActivationRecipe.Supports(definition, ability) || PublicDiscardActivationRecipe.Supports(definition, ability)
        || (PublicTimedActivationRecipe.AllowsPublicActivation(definition.Name) && PublicTimedActivationRecipe.Supports(definition, ability))
        || PublicKeywordLossRecipe.Supports(definition, ability)
        || PublicLandAndGraveyardActivationRecipe.Supports(definition, ability) || GlitteringCatRecipe.Supports(definition, ability)
        || InfiniteHourglassRecipe.SupportsActivation(definition, ability) || ArmageddonClockRecipe.SupportsActivation(definition, ability);

    private ActionResult ValidateActivate(MatchState state, ActivateAbilityAction action)
    {
        if (AskCostCards.IsDeferred(action)) return ValidateCostCardsAskedAfterwards(state, action);
        if (!HoldsPriority(state, action.Player) && !AllowsActionDuringDecision(state, action))
            return ActionResult.Rejected($"It is {state.PriorityPlayer}'s priority.");

        if (state.Cards.TryGet(action.Card) is not { } card)
            return ActionResult.Rejected($"Unknown card {action.Card}.");

        // CR 602.2b / 107.3a: one activation announces one X, as one cast does.
        if (action.ChosenModes.Count(mode => mode.StartsWith("x:", StringComparison.Ordinal)) > 1)
            return ActionResult.Rejected("Choose a value for X.");

        // CR 902.7: a vanguard card's abilities function from the command zone (MagicRules.Vanguard.cs).
        if (card.Zone.Kind == ZoneKind.CommandZone && IsVanguardActivation(state, action))
            return ValidateVanguardActivation(state, action, card);
        // CR 702.49d: commander ninjutsu also functions from the command zone (MagicRules.CommanderNinjutsu.cs).
        if (card.Zone.Kind == ZoneKind.CommandZone && IsCommandZoneNinjutsuActivation(state, action))
            return ValidateCommandZoneNinjutsu(state, action, card);

        if (card.Zone.Kind == ZoneKind.Hand)
            return ValidateCyclingFromHand(state, action, card);
        if (card.Zone.Kind == ZoneKind.Graveyard)
            return ValidateGraveyardActivation(state, action, card);
        if (card.Zone.Kind != ZoneKind.Battlefield)
            return ActionResult.Rejected("Abilities can only be activated from the battlefield in this slice.");
        // CR 702.37e: turning a face-down permanent face up is a special action.
        if (card.IsFaceDown && Morph.IsUnmorphId(action.AbilityId))
            return ValidateUnmorph(state, action, card);
        if (card.IsFaceDown && ManifestTurnUp.IsId(action.AbilityId))
            return ValidateManifestTurnUp(state, action, card);

        // Concealed printed characteristics do not supply the current land-type grants either.
        // CR708.2: knowing the underlying face does not make those abilities available.
        if (card.IsFaceDown)
            return ActionResult.Rejected("Printed abilities are unavailable while this permanent is face down.");


        var def = state.Cards.GetDefinition(action.Card);
        var ability = GetCurrentActivatedAbilities(state, card).FirstOrDefault(a => a.Id == action.AbilityId);
        // CR 602.2: an exact printed permission can let a noncontroller activate this ability.
        if (card.Controller != action.Player && (ability is null || !CanActivateWithoutControl(def, ability)))
            return ActionResult.Rejected("You do not control that permanent.");
        if (ability is null)
            return ActionResult.Rejected($"'{def.Name}' has no activated ability '{action.AbilityId}'.");
        if (!HasPrintedAbilities(card))
        {
            // The granted tap ability is not one of this land's printed costs, targets or modes.
            if (action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 } || action.StackTargets is not { Count: 0 })
                return ActionResult.Rejected("An intrinsic land mana ability has no targets or other choices.");
            return ValidateActivationCostsAndTargets(state, action, card, def, ability);
        }
        if (ability.Id == BlessingRecipe.PumpId
            && (!BlessingRecipe.Matches(def) || !BlessingRecipe.IsPump(ability)
                || action.Targets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("Blessing's activation has no targets or choices.");
        if (InstillEnergyRecipe.IsActivationId(ability.Id)
            && ValidateInstillActivation(state, card, ability, action) is { Accepted: false } instillError) return instillError;
        if (GaeasLiegeRecipe.IsCandidate(def.Name, def.SetCode)
            && (!GaeasLiegeRecipe.Accept(_pool, def) || GaeasLiegeRecipe.ActivationSource(ability) != def.Id
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 1 } || action.PlayerTargets is not { Count: 0 } || action.StackTargets is not { Count: 0 }))
            return ActionResult.Rejected("Gaea's Liege requires exactly one land target and no modes or additional costs.");
        if (TheHiveRecipe.IsPrintedActivation(def, ability)
            && (!TheHiveRecipe.Supports(def, ability) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("The Hive's printed ability has no targets or choices.");
        if (NevinyrralsDiskRecipe.Source(ability) is { } disk && (disk != def.Id || !NevinyrralsDiskRecipe.Accept(_pool, def)
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Nevinyrral's Disk's printed ability has no targets or choices.");
        if (PaidTeamBoostRecipe.Knows(def.Name)
            && (!PaidTeamBoostRecipe.Accept(_pool, def) || !PaidTeamBoostRecipe.IsActivation(ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This team boost requires its printed ability and has no targets or choices.");
        if (SelfFlyingRecipe.Knows(def.Name, def.SetCode)
            && (!SelfFlyingRecipe.Accept(_pool, def) || !SelfFlyingRecipe.Supports(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This flight ability has no targets or choices.");
        if (FlailingCreatureRecipe.Knows(def.Name)
            && (!FlailingCreatureRecipe.Accept(_pool, def) || !FlailingCreatureRecipe.Supports(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature's printed stat activations have no targets or choices.");
        if (PublicKeywordLossRecipe.Knows(def.Name)
            && (!PublicKeywordLossRecipe.Accept(_pool, def) || !PublicKeywordLossRecipe.Supports(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This keyword-loss activation has no targets or choices.");
        if (GlitteringCatRecipe.Knows(def.Name)
            && (!GlitteringCatRecipe.Accept(_pool, def) || !GlitteringCatRecipe.Supports(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This prevention-loss activation has no targets or choices.");
        if (def.Name == InfiniteHourglassRecipe.Name
            && (state.Phase != nameof(MagicPhase.Upkeep) || !InfiniteHourglassRecipe.Accept(_pool, def)
                || !InfiniteHourglassRecipe.SupportsActivation(def, ability) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This time-counter activation is only available during upkeep and has no targets or choices.");
        if (def.Name == ArmageddonClockRecipe.Name
            && (state.Phase != nameof(MagicPhase.Upkeep) || !ArmageddonClockRecipe.Accept(_pool, def)
                || !ArmageddonClockRecipe.SupportsActivation(def, ability) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This doom-counter activation is only available during upkeep and has no targets or choices.");
        if (MongerDamageRecipe.Knows(def.Name)
            && (!MongerDamageRecipe.Accept(_pool, def) || !MongerDamageRecipe.Supports(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature's printed damage activation has no targets or choices.");
        if (def.Name == SailmongerRecipe.Name
            && (!SailmongerRecipe.Accept(_pool, def) || !SailmongerRecipe.Supports(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 1 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Sailmonger's printed ability requires exactly one creature target and no other choices.");
        if (PublicDefensiveActivationRecipe.Knows(def.Name)
            && (!PublicDefensiveActivationRecipe.Accept(_pool, def) || !PublicDefensiveActivationRecipe.Supports(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets?.Count != ability.Targets.Count || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This permanent's printed defensive ability does not accept those choices.");
        if (PublicDiscardActivationRecipe.Knows(def.Name)
            && (!PublicDiscardActivationRecipe.Accept(_pool, def) || !PublicDiscardActivationRecipe.Supports(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 1 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This ability requires one card to discard and has no targets or modes.");
        if (PublicTimedActivationRecipe.Knows(def.Name, def.SetCode))
        {
            if (!PublicTimedActivationRecipe.Accept(_pool, def) || !PublicTimedActivationRecipe.Supports(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets?.Count != ability.Targets.Count)
                return ActionResult.Rejected("This timed activation requires its printed targets and no other choices.");
            if (def.Name == PublicTimedActivationRecipe.Well
                && (!state.IsActivePlayer(action.Player) || state.Phase != nameof(MagicPhase.Draw)))
                return ActionResult.Rejected("Activate Well of Knowledge only during your draw step.");
            if (def.Name == PublicTimedActivationRecipe.Monger && !IsSorceryActivationWindow(state, action.Player))
                return ActionResult.Rejected("Activate Scandalmonger only as a sorcery.");
            if (def.Name == PublicTimedActivationRecipe.Scepter && !state.IsActivePlayer(action.Player))
                return ActionResult.Rejected("Activate Disrupting Scepter only during your turn.");
        }
        if (PublicLandAndGraveyardActivationRecipe.Knows(def.Name))
        {
            var revel = PublicLandAndGraveyardActivationRecipe.IsRevel(ability);
            if (!PublicLandAndGraveyardActivationRecipe.Accept(_pool, def) || !PublicLandAndGraveyardActivationRecipe.Supports(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards?.Count != (revel ? 0 : 1)
                || action.Targets?.Count != (revel ? 1 : 0) || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 })
                return ActionResult.Rejected("This enchantment activation requires its exact printed target or cost and no other choices.");
            if (revel && !IsSorceryActivationWindow(state, action.Player))
                return ActionResult.Rejected("Activate Endbringer's Revel only as a sorcery.");
        }
        if (CreatureSacrificePumpRecipe.Knows(def.Name)
            && (!CreatureSacrificePumpRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature's printed pump activation has no modes or targets.");
        if (CreatureSacrificeCounterRecipe.Knows(def.Name)
            && (!CreatureSacrificeCounterRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature's printed sacrifice-counter activation has no modes or targets.");
        if (def.Name == VampiricRitesRecipe.Name
            && (!VampiricRitesRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("The printed Vampiric Rites activation has no modes or targets.");
        if (def.Name == GoblinBombardmentRecipe.Name
            && (!GoblinBombardmentRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.Targets is null || action.StackTargets is not { Count: 0 } || action.PlayerTargets is null))
            return ActionResult.Rejected("Goblin Bombardment requires its complete printed activation with one damage target and no modes.");
        if (def.Name == AttritionRecipe.Name)
        {
            if (!AttritionRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.Targets is not { Count: 1 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 })
                return ActionResult.Rejected("Attrition requires its complete printed activation with one creature target and no modes.");
            if (HasColorProtectedSpellTarget(state, card.Id, action.Targets))
                return ActionResult.Rejected("Protection prevents this creature from being targeted by Attrition.");
        }
        if (def.Name == SealOfDoomRecipe.Name)
        {
            if (!SealOfDoomRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 1 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 })
                return ActionResult.Rejected("Seal of Doom requires its complete printed self-sacrifice activation and one creature target.");
            if (HasColorProtectedSpellTarget(state, card.Id, action.Targets))
                return ActionResult.Rejected("Protection prevents this creature from being targeted by Seal of Doom.");
        }
        if (def.Name == ExecutionersCapsuleRecipe.Name)
        {
            if (!ExecutionersCapsuleRecipe.Accept(_pool, def) || !ExecutionersCapsuleRecipe.SupportsSelected(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 1 } || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 })
                return ActionResult.Rejected("Executioner's Capsule requires its complete printed activation and one creature target.");
            if (HasColorProtectedSpellTarget(state, card.Id, action.Targets))
                return ActionResult.Rejected("Protection prevents this creature from being targeted by Executioner's Capsule.");
        }
        if (def.Name == StrongholdAssassinRecipe.Name)
        {
            if (!StrongholdAssassinRecipe.Accept(_pool, def) || !StrongholdAssassinRecipe.SupportsSelected(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.Targets is not { Count: 1 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 })
                return ActionResult.Rejected("Stronghold Assassin requires its complete printed activation and one creature target.");
            if (HasColorProtectedSpellTarget(state, card.Id, action.Targets))
                return ActionResult.Rejected("Protection prevents this creature from being targeted by Stronghold Assassin.");
        }
        if (AlphaWallRemovalRecipe.IsTeamActivation(ability)
            && (!AlphaWallRemovalRecipe.Accept(_pool, def) || !AlphaWallRemovalRecipe.SupportsTeamActivation(def, ability)
                || action.Targets is not { Count: 1 }
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Dwarven Demolition Team requires its printed tap ability and one Wall target.");
        if (RoyalAssassinRecipe.IsActivation(ability)
            && (!RoyalAssassinRecipe.Accept(_pool, def) || !RoyalAssassinRecipe.SupportsActivation(def, ability) || action.Targets is not { Count: 1 }
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Royal Assassin requires its exact printed activation and one tapped creature target.");
        if (NorthernPaladinRecipe.IsActivation(ability)
            && (!NorthernPaladinRecipe.Accept(_pool, def) || !NorthernPaladinRecipe.SupportsActivation(def, ability)
                || action.Targets is not { Count: 1 }
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Northern Paladin requires its printed mana and tap costs and one black permanent target.");
        if (DwarvenWarriorsRecipe.IsActivation(ability)
            && (!DwarvenWarriorsRecipe.Accept(_pool, def) || !DwarvenWarriorsRecipe.SupportsActivation(def, ability)
                || action.Targets is not { Count: 1 }
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Dwarven Warriors requires its printed tap ability and one creature target.");
        if (def.Name == HaywireMiteRecipe.Name
            && (!HaywireMiteRecipe.Accept(_pool, def) || !HaywireMiteRecipe.SupportsActivation(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 1 } || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Haywire Mite requires its printed self-sacrifice activation and one noncreature target.");
        if (GraveyardSacrificeExileRecipe.Knows(def.Name)
            && (!GraveyardSacrificeExileRecipe.Accept(_pool, def) || !GraveyardSacrificeExileRecipe.SupportsActivation(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 1 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature requires its printed self-sacrifice activation and exactly one graveyard card.");
        if (def.Name == GraveyardSweepRecipe.Crypt && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!GraveyardSweepRecipe.AcceptCrypt(_pool, def) || !GraveyardSweepRecipe.IsCryptActivation(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 1 }))
            return ActionResult.Rejected("Tormod's Crypt must tap and sacrifice itself to target exactly one player.");
        if (def.Name == SentinelTotemRecipe.Name && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!SentinelTotemRecipe.Accept(_pool, def) || !SentinelTotemRecipe.SupportsSweep(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Sentinel Totem's printed activation taps and exiles itself without any targets.");
        if (def.Name == RelicOfProgenitusRecipe.Name && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!RelicOfProgenitusRecipe.Accept(_pool, def)
                || !(RelicOfProgenitusRecipe.SupportsChoice(def, ability) && action.PlayerTargets is { Count: 1 }
                    || RelicOfProgenitusRecipe.SupportsSweep(def, ability) && action.PlayerTargets is { Count: 0 })
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 }))
            return ActionResult.Rejected("Relic of Progenitus requires its exact printed activation and target shape.");
        if (def.Name == CrookOfCondemnationRecipe.Name && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!CrookOfCondemnationRecipe.Accept(_pool, def)
                || !(CrookOfCondemnationRecipe.IsTargeted(ability) && action.Targets is { Count: 1 }
                    || CrookOfCondemnationRecipe.IsSweep(ability) && action.Targets is { Count: 0 })
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 } || action.StackTargets is not { Count: 0 }))
            return ActionResult.Rejected("Crook of Condemnation requires its exact printed activation and target shape.");
        if (def.Name == ScrabblingClawsRecipe.Name && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!ScrabblingClawsRecipe.Accept(_pool, def)
                || !(ScrabblingClawsRecipe.SupportsChoice(def, ability) && action.PlayerTargets is { Count: 1 } && action.Targets is { Count: 0 }
                    || ScrabblingClawsRecipe.SupportsExileDraw(def, ability) && action.PlayerTargets is { Count: 0 } && action.Targets is { Count: 1 })
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 } || action.StackTargets is not { Count: 0 }))
            return ActionResult.Rejected("Scrabbling Claws requires its exact printed activation and target shape.");
        if (def.Name == PhyrexianFurnaceRecipe.Name && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!PhyrexianFurnaceRecipe.Accept(_pool, def)
                || !(PhyrexianFurnaceRecipe.SupportsTap(def, ability) && action.PlayerTargets is { Count: 1 } && action.Targets is { Count: 0 }
                    || PhyrexianFurnaceRecipe.SupportsExileDraw(def, ability) && action.PlayerTargets is { Count: 0 } && action.Targets is { Count: 1 })
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 } || action.StackTargets is not { Count: 0 }))
            return ActionResult.Rejected("Phyrexian Furnace requires its exact printed activation and target shape.");
        if (def.Name == LanternOfTheLostRecipe.Name && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!LanternOfTheLostRecipe.Accept(_pool, def) || !LanternOfTheLostRecipe.SupportsSweep(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Lantern of the Lost requires its exact printed activation without targets.");
        if (def.Name == NihilSpellbombRecipe.Name && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!NihilSpellbombRecipe.Accept(_pool, def) || !NihilSpellbombRecipe.SupportsSweep(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 1 }))
            return ActionResult.Rejected("Nihil Spellbomb must tap and sacrifice itself to target exactly one player.");
        if (def.Name == AetherSpellbombRecipe.Name && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!AetherSpellbombRecipe.Accept(_pool, def) || AetherSpellbombRecipe.Source(ability) != def.Id
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets?.Count != (AetherSpellbombRecipe.IsBounce(ability) ? 1 : 0)
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Aether Spellbomb requires its printed sacrifice activation and target shape.");
        if (def.Name == SoulGuideLanternRecipe.Name && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!SoulGuideLanternRecipe.Accept(_pool, def) || !SoulGuideLanternRecipe.SupportsActivation(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Soul-Guide Lantern's printed activations tap and sacrifice it without any targets.");
        if (SupplyArtifactRecipe.Knows(def.Name) && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!SupplyArtifactRecipe.Accept(_pool, def) || !SupplyArtifactRecipe.SupportsActivation(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact requires its printed sacrifice activation without targets.");
        if (ManaConversionArtifactRecipe.Knows(def.Name) && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!ManaConversionArtifactRecipe.Accept(_pool, def) || !ManaConversionArtifactRecipe.SupportsActivation(def, ability)
                || action.ChosenModes?.Count != ManaConversionArtifactRecipe.ModeCount(ability) || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact requires its exact printed sacrifice ability and mana choice.");
        if (CreatureControlArtifactRecipe.Knows(def.Name) && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!CreatureControlArtifactRecipe.Accept(_pool, def) || !CreatureControlArtifactRecipe.SupportsActivation(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 1 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This activation requires its printed tap and sacrifice costs and one target creature.");
        if (DistinctManaArtifactRecipe.Knows(def.Name) && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!DistinctManaArtifactRecipe.Accept(_pool, def) || !DistinctManaArtifactRecipe.SupportsActivation(def, ability)
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact requires its exact printed mana ability without targets.");
        if (FoodDrawArtifactRecipe.Knows(def.Name) && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!FoodDrawArtifactRecipe.Accept(_pool, def) || !FoodDrawArtifactRecipe.SupportsActivation(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This Food activation requires its printed costs and has no choices.");
        if (ScrySacrificeArtifactRecipe.Knows(def.Name) && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!ScrySacrificeArtifactRecipe.Accept(_pool, def) || !ScrySacrificeArtifactRecipe.SupportsActivation(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact requires its printed sacrifice activation without choices.");
        if (OmenEnchantmentRecipe.Knows(def.Name) && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!OmenEnchantmentRecipe.Accept(_pool, def) || !OmenEnchantmentRecipe.SupportsActivation(def, ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This Omen requires its printed sacrifice activation without choices.");
        if (RepeatableGraveyardExileRecipe.Knows(def.Name) && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!RepeatableGraveyardExileRecipe.Accept(_pool, def) || !RepeatableGraveyardExileRecipe.SupportsSelected(def, ability)
                || action.ChosenModes?.Count != (ability.IsManaAbility ? 1 : 0) || action.Targets?.Count != (ability.IsManaAbility ? 0 : 1)
                || action.ChosenCostCards is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This activation requires its exact printed mana choice or one eligible graveyard card.");
        if (GoblinSacrificePumpRecipe.Knows(def.Name)
            && (!GoblinSacrificePumpRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.Targets is not { Count: 1 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This Goblin sacrifice activation requires one creature target and no modes.");
        if (def.Name == SkirkProspectorRecipe.Name
            && (!SkirkProspectorRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Skirk Prospector's printed mana activation has no targets or modes.");
        if (CreatureSacrificeCreatureRecipe.Knows(def.Name)
            && (!CreatureSacrificeCreatureRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature's printed activation has no modes or targets.");
        if (CreatureEntryCountDrawRecipe.HasTokenActivation(def.Name) && ability.Id.StartsWith(def.Id + ":", StringComparison.Ordinal)
            && (!CreatureEntryCountDrawRecipe.Accept(_pool, def) || !CreatureEntryCountDrawRecipe.IsTokenActivation(ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This creature's printed token activation has no targets or choices.");
        if (CreatureSacrificeAltarRecipe.Knows(def.Name)
            && (!CreatureSacrificeAltarRecipe.Accept(_pool, def)
                || action.ChosenModes?.Count != CreatureSacrificeAltarRecipe.ModeCount(def.Name)
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This altar requires its complete printed mana ability, its printed color choice and no targets.");
        if (SacrificeManaArtifactRecipe.Knows(def.Name)
            && (!SacrificeManaArtifactRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 1 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This mana ability requires exactly one color and no targets or selected cost cards.");
        if (MonolithArtifactRecipe.Knows(def.Name)
            && (!MonolithArtifactRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This artifact's abilities require the printed program and have no modes, targets or selected costs.");
        if (ArtifactCountManaRecipe.Knows(def.Name)
            && (!ArtifactCountManaRecipe.Accept(_pool, def)
                || action.ChosenModes?.Count != (ability.Id == def.Id + ArtifactCountManaRecipe.ColoredSuffix ? 1 : 0)
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This printed mana source has no targets or selected cost cards; its colored ability needs one mana color.");
        if (def.Name == MoxAmberRecipe.Name
            && (!MoxAmberRecipe.Accept(_pool, def) || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Mox Amber requires its complete printed mana ability, with no targets or selected cost cards.");
        if (def.Name == ManaCryptRecipe.Name
            && (!ManaCryptRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Mana Crypt's mana ability requires the complete printed program and has no modes, targets or selected costs.");
        if (def.Name == OptionalLandAbility.Ranger)
        {
            if (!OptionalLandAbility.AcceptRanger(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 })
                return ActionResult.Rejected("This land placement ability has no targets or modes and requires its complete printed program.");
            if (!IsSorceryActivationWindow(state, action.Player))
                return ActionResult.Rejected("This land placement ability can only be activated as a sorcery.");
        }
        if (def.Id == MapTokenRecipe.Token.DefinitionId)
        {
            if (!card.IsToken || !MapTokenRecipe.Supports(def, ability) || action.Targets is not { Count: 1 }
                || action.PlayerTargets is not { Count: 0 } || action.StackTargets is not { Count: 0 }
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 })
                return ActionResult.Rejected("Map requires its printed sacrifice ability and exactly one creature target.");
            if (!IsSorceryActivationWindow(state, action.Player))
                return ActionResult.Rejected("Map can only be activated as a sorcery.");
        }
        // Each intrinsic basic-land ability already identifies exactly one color. Unlike a
        // printed alternative-color producer, it has no mode within that activation.
        if (action.ChosenModes is not { Count: 0 } && IntrinsicLandTypes.Any(entry => ReferenceEquals(entry.Ability, ability)))
            return ActionResult.Rejected("An intrinsic land mana ability has no modes.");
        if (TapDrawDiscardRecipe.Knows(def.Name) && !TapDrawDiscardRecipe.Accept(_pool, def))
            return ActionResult.Rejected("This card's complete imported tap draw-discard program is not supported.");
        if (ManaTapLootRecipe.Knows(def.Name)
            && (!ManaTapLootRecipe.Accept(_pool, def) || !ManaTapLootRecipe.IsProgram(ability)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This draw-discard activation has no targets, modes, or selected costs.");
        if (TargetTapDrawDiscardRecipe.Knows(def.Name) && !TargetTapDrawDiscardRecipe.Accept(_pool, def))
            return ActionResult.Rejected("This card's complete imported targeted tap draw-discard program is not supported.");
        if (PaidTapDrawRecipe.Knows(def.Name) && !PaidTapDrawRecipe.Accept(_pool, def))
            return ActionResult.Rejected("This card's complete imported paid tap draw program is not supported.");
        if (TaintedLandRecipe.Knows(def.Name) && !TaintedLandRecipe.Accept(_pool, def))
            return ActionResult.Rejected("This Tainted land's complete imported mana program is not supported.");
        if (VergeLandRecipe.Knows(def.Name)
            && (!VergeLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This Verge needs its complete mana program; its abilities have no targets or modes.");
        if (EntryPaymentLandRecipe.Knows(def.Name) && !EntryPaymentLandRecipe.Accept(_pool, def))
            return ActionResult.Rejected("This land's complete entry payment and mana program is not supported.");
        if (SelfSacrificeLandDestructionRecipe.Knows(def.Name)
            && (!SelfSacrificeLandDestructionRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("This land has no modes or chosen cost cards and needs both printed abilities.");
        if (UnblockableLandRecipe.Knows(def.Name)
            && (!UnblockableLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land needs both printed abilities and has no modes or additional choices.");
        if (MemorialDrawAndTokensRecipe.Knows(def.Name)
            && (!MemorialDrawAndTokensRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("This Memorial has no modes or chosen cost cards and needs both printed abilities.");
        if (GraveyardSalvageLandRecipe.Knows(def.Name)
            && (!GraveyardSalvageLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land needs both printed abilities and has no modes or additional choices.");
        if (def.Name == CommandBeaconRecipe.Name
            && (!CommandBeaconRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Command Beacon's printed abilities have no modes or targets.");
        if ((FlyingTokenLandRecipe.Knows(def.Name) || FixedTokenLandRecipe.Knows(def.Name))
            && (!(FlyingTokenLandRecipe.Accept(_pool, def) || FixedTokenLandRecipe.Accept(_pool, def)) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land needs its complete mana and token program; neither ability has targets or modes.");
        if (BlightedDamageLifeLandRecipe.Knows(def.Name)
            && (!BlightedDamageLifeLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is null || action.StackTargets is not { Count: 0 } || action.PlayerTargets is null))
            return ActionResult.Rejected("This land needs both printed abilities and has no modes or chosen cost cards.");
        if (SacrificeDrawLandRecipe.Knows(def.Name)
            && (!SacrificeDrawLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land needs its complete mana and draw program; neither ability has targets or modes.");
        if (CreatureSacrificeLandRecipe.Knows(def.Name)
            && (!CreatureSacrificeLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land needs both printed abilities; neither has targets or modes.");
        if (def.Name == ScavengerGroundsRecipe.Name
            && (!ScavengerGroundsRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Scavenger Grounds needs both printed abilities; neither has targets or modes.");
        if (ConditionalDrawLandRecipe.Knows(def.Name)
            && (!ConditionalDrawLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land needs its complete mana and conditional draw program; neither ability has targets or modes.");
        if (ThresholdLandRecipe.Knows(def.Name)
            && (!ThresholdLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 }))
            return ActionResult.Rejected("This land needs its complete threshold program and has no modes or selected cost cards.");
        if (PanoramaLandRecipe.Knows(def.Name)
            && (!PanoramaLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This Panorama needs both complete printed abilities; neither activation has targets or modes.");
        if (def.Name == BlightedWoodlandRecipe.Name
            && (!BlightedWoodlandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Blighted Woodland needs both complete printed abilities; neither activation has targets or modes.");
        if (GenericBasicFetchLandRecipe.Knows(def.Name)
            && (!GenericBasicFetchLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This fetch land needs both complete printed abilities; neither activation has targets or modes.");
        if (def.Name == FabledPassageRecipe.Name
            && (!FabledPassageRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Fabled Passage needs its complete conditional search and has no targets or modes.");
        if (def.Name == EscapeTunnelRecipe.Name
            && (!EscapeTunnelRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 }
                || action.Targets is null || action.Targets.Count != ability.Targets.Count))
            return ActionResult.Rejected("Escape Tunnel needs both complete printed abilities and only the printed target choices.");
        if (def.Name == LandSearchActivationRecipe.VibrantCityscape
            && (!LandSearchActivationRecipe.Supports(def, ability) || !ImportedTextCoverage.Accept(_pool, def, unreadableLines: 0)
                || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Vibrant Cityscape's printed ability has no additional activation choices.");
        if ((MirageFetchLandRecipe.Knows(def.Name) || LifePaymentFetchLandRecipe.Knows(def.Name))
            && (!ImportedTextCoverage.Accept(_pool, def, unreadableLines: 0) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This fetch land's printed ability has no additional activation choices.");
        if (UrzaTronRecipe.Knows(def.Name)
            && (!UrzaTronRecipe.Accept(_pool, def)
                || ability.Effects is [AddUrzaTronManaEffect] && action.ChosenModes is not { Count: 0 }))
            return ActionResult.Rejected("This Urza land needs its complete mana program; its printed ability has no modes.");
        if (def.Name == TempleOfTheFalseGodRecipe.Name
            && (!TempleOfTheFalseGodRecipe.Accept(_pool, def)
                || ability.Id == def.Id + TempleOfTheFalseGodRecipe.Suffix
                && (action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
                    || action.Targets is not { Count: 0 }
                    || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 })))
            return ActionResult.Rejected("This Temple needs its complete mana program; its printed ability has no choices.");
        if (LocusLandRecipe.Knows(def.Name)
            && (!LocusLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 }
                || action.PlayerTargets is null || action.PlayerTargets.Count != (LocusLandRecipe.IsTrenchpostMill(ability) ? 1 : 0)))
            return ActionResult.Rejected("This Locus needs its complete printed program and only its printed targets.");
        if (def.Name == PlanarNexusRecipe.Name
            && (!PlanarNexusRecipe.Accept(_pool, def)
                || action.ChosenModes?.Count != (PlanarNexusRecipe.IsFilter(def, ability) ? 1 : 0)
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Choose a color only for the paid Planar Nexus filter; neither ability has targets.");
        if (HybridFilterLandRecipe.Knows(def.Name)
            && (!HybridFilterLandRecipe.Accept(_pool, def)
                || HybridFilterLandRecipe.IsColorlessActivation(ability) && action.ChosenModes is not { Count: 0 }))
            return ActionResult.Rejected("This filter land needs both printed mana abilities; its colorless ability has no modes.");
        if (DepletionLandRecipe.Knows(def.Name) && !DepletionLandRecipe.Accept(_pool, def))
            return ActionResult.Rejected("This depletion land's complete imported program is not supported.");
        if (VividLandRecipe.Knows(def.Name)
            && (!VividLandRecipe.Accept(_pool, def)
                || ability.Id == def.Id + VividLandRecipe.FixedSuffix && action.ChosenModes is not { Count: 0 }))
            return ActionResult.Rejected("This Vivid land needs both printed mana abilities; its fixed ability has no modes.");
        if (ability.Costs is [TapCost, RemoveChargeCounterCost]
            && (action.ChosenModes is not { Count: 1 } || VividLandRecipe.PayableCounter(card) is null))
            return ActionResult.Rejected("Choose one color and remove a charge counter for this activation.");
        if (MiningAndChargeLandRecipe.Knows(def.Name)
            && (!MiningAndChargeLandRecipe.Accept(_pool, def)
                || ability.Id == def.Id + MiningAndChargeLandRecipe.FixedSuffix && action.ChosenModes is not { Count: 0 }))
            return ActionResult.Rejected("This land needs its complete mana program; its colorless ability has no modes.");
        if (ability.Costs is [TapCost, RemoveMiningCounterCost]
            && (action.ChosenModes is not { Count: 1 } || MiningAndChargeLandRecipe.PayableMiningCounter(card) is null))
            return ActionResult.Rejected("Choose one color and remove a mining counter for this activation.");
        if (IceAgeDepletionLandRecipe.Knows(def.Name) && !IceAgeDepletionLandRecipe.Accept(_pool, def))
            return ActionResult.Rejected("This depletion land's complete untap, upkeep and mana program is not supported.");
        if (TempestSkipUntapLandRecipe.Knows(def.Name)
            && (!TempestSkipUntapLandRecipe.Accept(_pool, def)
                || TempestSkipUntapLandRecipe.IsColorless(ability) && action.ChosenModes is not { Count: 0 }))
            return ActionResult.Rejected("This land needs both printed mana abilities; the colorless ability has no modes.");
        if (SwampCountManaRecipe.Knows(def.Name)
            && (!SwampCountManaRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }))
            return ActionResult.Rejected("This card requires its complete Swamp-count mana program and has no modes.");
        if (VariableEntryCreatureActivations.DefinitionId(ability) is null && ability.Costs.OfType<RemovePlusOneCounterCost>().Any()
            && RemovePlusOneCounterCost.PayableCounter(card) is null)
            return ActionResult.Rejected("This activation needs a +1/+1 counter on it to remove.");
        if (ability.Costs.OfType<RemoveCountersCost>().Any(cost => !cost.CanPay(card)))
            return ActionResult.Rejected("This activation needs more counters on it to remove.");
        if (ability.Costs.OfType<UnattachSourceCost>().Any() && !card.IsAttached)
            return ActionResult.Rejected("This activation requires this Equipment to be attached to a creature.");
        if (CounterMana.Error(card, ability, action.ChosenModes) is { } counterManaError)
            return ActionResult.Rejected(counterManaError);
        if (SacrificeSubtypeMana.Error(card, ability, action.ChosenModes) is { } sacrificeManaError)
            return ActionResult.Rejected(sacrificeManaError);
        if (ability.Costs.OfType<LoyaltyCost>().Any(cost => !cost.CanPay(card)))
            return ActionResult.Rejected("This loyalty ability needs more loyalty counters to remove.");
        if (ability.Costs.OfType<RandomDiscardCost>().Any() && state.Zone(ZoneId.Of(ZoneKind.Hand, action.Player)).Order.Count == 0)
            return ActionResult.Rejected("A card in hand is needed to discard at random.");
        if (ability.Costs.OfType<EnergyCost>().Sum(cost => cost.Count) is > 0 and var energyPayment
            && Energy.Of(state, action.Player) < energyPayment)
            return ActionResult.Rejected("Not enough energy to activate this ability.");
        if (ability.Costs is [TapCost, RemoveDepletionCounterCost]
            && (action.ChosenModes is not { Count: 0 } || DepletionLandRecipe.PayableCounter(card) is null))
            return ActionResult.Rejected("This activation has no modes and requires a depletion counter to remove.");
        if (VariableEntryCreatureActivations.DefinitionId(ability) is { } variableSource
            && (variableSource != def.Id || !VariableEntryCreatureActivations.AcceptSource(_pool, def, ability)
                || action.ChosenCostCards is not { Count: 0 }
                || !VariableEntryCreatureActivations.HasPrintedChoices(ability, action.Targets, action.StackTargets,
                    action.PlayerTargets, action.ChosenModes)
                || ability.Costs.OfType<RemovePlusOneCounterCost>().Any() && RemovePlusOneCounterCost.PayableCounter(card) is null))
            return ActionResult.Rejected("This activation requires its printed choices and costs.");
        if (VariableEntryCreatureActivations.RequiresSorceryTiming(ability) && !IsSorceryActivationWindow(state, action.Player))
            return ActionResult.Rejected("This ability can only be activated as a sorcery.");
        if (CampusLandRecipe.Knows(def.Name)
            && (!CampusLandRecipe.Accept(_pool, def)
                || CampusLandRecipe.IsScryActivation(ability) && action.ChosenModes is not { Count: 0 }))
            return ActionResult.Rejected("This Campus requires its complete printed program; its scry activation has no modes.");
        if (ActivatedSurveilLandRecipe.Knows(def.Name)
            && (!ActivatedSurveilLandRecipe.Accept(_pool, def)
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
                || ability.Effects is not [AddManaOfEitherEffect] && action.ChosenModes is not { Count: 0 }))
            return ActionResult.Rejected("This land requires its complete printed program; only its printed mana choices have modes.");
        if (PaidLootLandRecipe.Knows(def.Name)
            && (!PaidLootLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land requires its complete printed program; its abilities have no targets or modes.");
        if (CreatureCounterLandRecipe.Knows(def.Name)
            && (!CreatureCounterLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land requires its complete printed program; its abilities have no targets or modes.");

        if (def.Name == TerrainGeneratorRecipe.Name
            && (!TerrainGeneratorRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("Terrain Generator needs its complete printed program; neither ability has targets or modes.");
        if (EntryCombatLandRecipe.Knows(def.Name)
            && (!EntryCombatLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This land requires its complete printed program; its mana ability has no targets or modes.");
        if (EntryTokenLandRecipe.Knows(def.Name)
            && (!EntryTokenLandRecipe.Accept(_pool, def) || action.ChosenModes is not { Count: 0 }
                || action.ChosenCostCards is not { Count: 0 } || action.Targets is not { Count: 0 }
                || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }))
            return ActionResult.Rejected("This token-producing land requires its complete printed program; its mana ability has no targets or modes.");

        if (IsCommanderIndependentActivatedDrawProgram(ability) && action.ChosenModes.Count != 0)
            return ActionResult.Rejected("This draw activation has no modes.");

        return ValidateActivationCostsAndTargets(state, action, card, def, ability);
    }

    private ActionResult ValidateActivationCostsAndTargets(MatchState state, ActivateAbilityAction action, CardInstance card,
        CardDefinition def, ActivatedAbility ability)
    {
        if (MagicActivationCardCosts.Error(state, action.Player, card.Id, ability, action.ChosenCostCards) is { } cardCostError)
            return ActionResult.Rejected(cardCostError);
        if (DualManaChoices.Error(state, action.Player, ability, action.ChosenModes,
            player => ((IGameRules)this).OpponentsOf(state, player), action.Card) is { } colorError)
            return ActionResult.Rejected(colorError);

        var sourceSacrifices = ability.Costs.OfType<SacrificeCost>().ToArray();
        if (sourceSacrifices.Length > 1 || sourceSacrifices.Any(cost => cost.Count != 1))
            return ActionResult.Rejected("Only one source sacrifice is supported for this activation cost.");

        // CR 119.4: life is a cost paid on activation, not a mana resource or damage.
        long lifePayment = 0;
        foreach (var cost in ability.Costs)
        {
            if (cost is LifeCost life)
            {
                if (life.LifeAmount < 0) return ActionResult.Rejected("The ability life cost is invalid.");
                lifePayment += life.LifeAmount;
            }
            else if (cost is CommanderColorLifeCost colorLife)
                lifePayment += colorLife.AmountFor(state, action.Player);
        }
        if (lifePayment > 0 && state.Player(action.Player).Life < lifePayment)
            return ActionResult.Rejected("Not enough life to activate this ability.");

        // A mill cost needs that many cards on top of the library to mill (CR 701.13, 602.2b).
        if (ability.Costs.OfType<MillCost>().Any(cost => state.Zone(ZoneId.Of(ZoneKind.Library, action.Player)).Order.Count < cost.Count))
            return ActionResult.Rejected("Your library does not have enough cards to pay this mill cost.");

        if (ability.Effects.OfType<EquipEffect>().Any())
        {
            if (!IsSorceryActivationWindow(state, action.Player))
                return ActionResult.Rejected("Equip can only be activated as a sorcery.");
            if (HasCurrentType(state, card.Id, MagicCardTypes.Creature) || action.Targets.Count != 1
                || !EquipmentAttachment.CanTargetHost(state, action.Player, action.Targets[0], card)
                || !ability.Effects.OfType<EquipEffect>().All(equip => equip.Admits(state, action.Targets[0])))
                return ActionResult.Rejected("Equip requires a legal target creature you control.");
        }

        // CR 302.6: sickness restricts a creature's tap-symbol costs, not all of its abilities.
        if (card.HasSummoningSickness && HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && ability.Costs.Any(cost => cost is TapCost or UntapSourceCost) && !HasHaste(state, card))
            return ActionResult.Rejected("That permanent is summoning sick.");
        if (!card.IsTapped && ability.Costs.OfType<UntapSourceCost>().Any())
            return ActionResult.Rejected("That permanent is untapped.");

        // CR 605.3a: the exception is bound to the module-owned casting/effect payment.
        var phaseError = AllowsActionDuringDecision(state, action) ? null : AbilityPhaseError(state);
        if (phaseError is not null)
            return ActionResult.Rejected(phaseError);

        if (card.IsTapped && ability.Costs.OfType<TapCost>().Any())
            return ActionResult.Rejected("That permanent is already tapped.");

        // CR 602.5b: "activate this ability only if" is a limit on activating, checked before the
        // costs are paid. Checked here rather than inside the effect because the legal-action list
        // runs through this same validation - so a Temple of the False God with four lands is not
        // offered as activatable, exactly as the sheet says, and a player cannot commit a mana and a
        // tap to something that was never allowed to be activated.
        if (ability.Activation.Count != 0)
        {
            // Use the same living, team-aware opponents as the actual match without exposing write operations.
            var readOnly = new ReadOnlyRuntime(state, player => OpponentsOf(state, player));
            var probe = new EffectContext(state, action.Player, ActivationProbe.For(card.Id), readOnly);
            foreach (var condition in ability.Activation)
                if (!condition.IsMet(probe))
                    return ActionResult.Rejected($"'{ability.Name}' cannot be activated unless {condition.Describe()}.");
        }

        MagicMana.ManaCost manaCost;
        try { manaCost = MagicCardPool.AbilityManaCost(ability, action.ChosenModes); }
        catch (Exception error) when (error is OverflowException or ArgumentException)
        {
            return ActionResult.Rejected("The ability mana cost is invalid or exceeds the supported amount.");
        }
        // "Equip abilities you activate cost {2} less to activate." (Fighter Class): the generic part
        // of an equip cost shrinks before affordability is asked.
        manaCost = EquipCostReduction.Reduced(state, ability, action.Player, manaCost);
        manaCost = ActivationCostReductionForEach.Reduced(state, card, ability, manaCost);
        // Gloom / Suppression Field: standing taxes on activated abilities.
        manaCost = ActivatedAbilityTax.Increased(state, card, ability, manaCost);
        using (MagicMana.ForAbility(state.Cards.GetDefinition(action.Card)))
            if (MagicMana.CanPay(state, action.Player, manaCost) is { } manaError)
                return ActionResult.Rejected("Not enough mana: " + manaError);

        if (HasColorProtectedSpellTarget(state, card.Id, action.Targets))
            return ActionResult.Rejected("A target has protection from this ability's source.");
        if (AnotherTargetRule.TargetsOwnSource(ability, card.Id, action.Targets))
            return ActionResult.Rejected("This ability targets another object; it cannot target its own source.");
        return ValidateTargets(state, ability.Targets, action.Targets, action.StackTargets, action.Player, action.PlayerTargets);
    }

    private ActionResult ValidateAttack(MatchState state, DeclareAttackersAction attack) => ValidateAttack(state, attack, requirements: true);

    /// <param name="requirements">Whether "attacks each combat if able" and "can't attack alone" - rules about the whole
    /// declaration - are checked; false asks only whether each declared creature may attack at all.</param>
    private ActionResult ValidateAttack(MatchState state, DeclareAttackersAction attack, bool requirements)
    {
        if (state.PhaseContext is not MagicCombatContext attackPhase)
            return ActionResult.Rejected("Creatures can only attack in the combat phase.");
        if (attackPhase.Current != CombatStep.DeclareAttackers)
            return ActionResult.Rejected("Attackers must be declared first.");
        if (attack.Player != AttackDeclarationPlayer(state, attackPhase))
            return ActionResult.Rejected("Only the declaring player chooses attackers.");
        if (requirements && SilentArbiterStatics.LimitsAttackers(state) && attack.Attackers.Count > 1)
            return ActionResult.Rejected("No more than one creature can attack each combat (Silent Arbiter).");
        // CR 805.10b: with shared team turns the active team declares one combined attack.
        if (requirements && attackPhase.AttackingTeam is not null)
            return ValidateTeamAttack(state, attack, attackPhase);
        // CR 800.4h/j: transfer the rule choice, not the active seat or its permanents.
        // With no active player, the successor cannot declare its own creatures attacking.
        if (attackPhase.AttackingTeam is null && state.Player(attackPhase.AttackingPlayer).HasLost && attack.Attackers.Count != 0)
            return ActionResult.Rejected("A departed active player's declaration must be empty.");
        // CR 802.3: with the attack multiple players option each creature attacks a defending player of its own.
        if (requirements && attackPhase.AttackingTeam is null && AttacksMultiplePlayers(state))
            return ValidateMultiplayerAttack(state, attack, attackPhase);
        // A per-creature player list is recorded with the action even where one defending player is attacked (MagicRules.AttackDeclarationStructure.cs).
        if (requirements && AttackedPlayersStructureRefusal(attack) is { } aimedError)
            return ActionResult.Rejected(aimedError);

        var chosenDefender = _beginningOfCombat && attackPhase.DefendingTeam is null && !OpenedWithoutDefender(state, attackPhase);
        if (chosenDefender && attack.Defender.IsValid && attack.Defender != attackPhase.DefendingPlayer)
            return ActionResult.Rejected("The defending player was already chosen for this combat.");
        var defender = chosenDefender || attack.Defender.IsValid || attack.Attackers.Count != 0
            ? DeclaredDefender(state, attackPhase, attack) : PlayerId.None;
        if ((attack.Defender.IsValid || chosenDefender && attack.Attackers.Count != 0)
            && !DefendingPlayers(state, attack.Player).Contains(defender))
            return ActionResult.Rejected(
                $"Seat {defender} is not a player {attack.Player} may attack.");
        bool? defenderControlsIsland = null;

        // CR 508.1a chooses creatures, not repeated entries for the same physical object.
        // Reject the command rather than silently changing its costs, triggers or declared intent.
        var declared = new HashSet<CardInstanceId>();
        foreach (var id in attack.Attackers)
        {
            if (!declared.Add(id))
                return ActionResult.Rejected("A creature can only be declared as an attacker once.");
            if (state.Cards.TryGet(id) is not { } card)
                return ActionResult.Rejected($"Unknown card {id}.");
            if (card.Zone.Kind != ZoneKind.Battlefield || (attackPhase.AttackingTeam is null
                    ? card.Controller != attack.Player
                    : !attackPhase.OnAttackingSide(card.Controller) || state.Player(card.Controller).HasLost))
                return ActionResult.Rejected($"{id} is not a creature you control.");
            if (SicknessPreventsAttack(state, card))
                return ActionResult.Rejected($"{card.DefinitionId} is summoning sick.");
            if (card.IsTapped)
                return ActionResult.Rejected($"{card.DefinitionId} is tapped.");

            var def = state.Cards.GetDefinition(id);
            if (!HasCurrentType(state, id, MagicCardTypes.Creature))
                return ActionResult.Rejected($"{def.Name} is not a creature.");

            if (card.HasTurnBound(CannotAttackOrBlockUntilEndOfTurnEffect.Kind))
                return ActionResult.Rejected("The chosen creature cannot attack this turn.");
            if (card.HasTurnBound(CannotAttackUntilNextTurnEffect.Kind))
                return ActionResult.Rejected("The chosen creature cannot attack until its controller's next turn.");
            if (Detain.Is(state, card))
                return ActionResult.Rejected("The chosen creature is detained.");
            if (CannotAttackOnTurnEffect.Bars(state, card))
                return ActionResult.Rejected("The chosen creature cannot attack during its controller's next turn.");

            if (!IsFaceDownObject(card) && DefenderIslandAttackRecipe.NeedsIsland(def)
                && !(defenderControlsIsland ??= defender.IsValid && CountCurrentLands(state, defender, MagicBasicLands.Island) > 0))
                return ActionResult.Rejected($"{def.Name} can only attack a player who controls an Island.");
            if (!IsFaceDownObject(card) && AttackLandRequirement.Of(def) is { } requiredLand
                && !(defender.IsValid && CountCurrentLands(state, defender, requiredLand) > 0))
                return ActionResult.Rejected($"{def.Name} can only attack a player who controls a {requiredLand}.");
            if (!IsFaceDownObject(card) && AttackConditionStatics.Of(def) is { } conditionGate
                && !conditionGate.Allows(state, card, defender))
                return ActionResult.Rejected($"{def.Name} can't attack: {conditionGate.Printed}");
            // Ensnaring Bridge: creatures with power greater than the number of cards in their
            // controller's hand can't attack.
            if (!IsFaceDownObject(card) && EnsnaringBridgeStatics.Active(state)
                && PowerOf(state, card) > state.Zone(ZoneId.Of(ZoneKind.Hand, card.Controller)).Order.Count)
                return ActionResult.Rejected($"{def.Name} can't attack: its power exceeds the number of cards in its controller's hand (Ensnaring Bridge).");

            // Sandwurm Convergence: "Creatures with flying can't attack you or planeswalkers you control."
            if (!IsFaceDownObject(card) && defender.IsValid && SandwurmStatics.Forbids(state, card, defender))
                return ActionResult.Rejected($"{def.Name} can't attack that player or their planeswalkers (Sandwurm Convergence).");
            // Blazing Archon: "Creatures can't attack you."
            if (!IsFaceDownObject(card) && defender.IsValid && BlazingArchonStatics.Forbids(state, defender))
                return ActionResult.Rejected($"{def.Name} can't attack that player (Blazing Archon).");
            // Reverence: "Creatures with power 2 or less can't attack you."
            if (!IsFaceDownObject(card) && defender.IsValid && ReverenceStatics.Forbids(state, card, defender))
                return ActionResult.Rejected($"{def.Name} can't attack that player (Reverence).");

            // CR 508.1d und die Aura-Prohibition: "Enchanted creature can't attack you or
            // planeswalkers you control" wird hier geprueft, an der Stelle, an der der Angreifer
            // UND sein Ziel benannt werden. Spaeter waere der Kampf bereits eroeffnet und der
            // Angriff stuende drin, den die Regeln nie zugelassen haben.
            //
            // Das Sitz-Ziel wird schon weiter oben gegen die Sitz-Liste geprueft; eine Aura, die
            // einen bestimmten Sitz ausschliesst, braucht denselben Vergleich an derselben
            // Stelle - sonst nimmt die Validierung einen Angriff an, den die Karte verbietet.
            foreach (var prohibition in AttachedAuraBonus.AttachedTo(state, id)
                         .Where(a => !a.IsFaceDown)
                         .SelectMany(a => MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(a.Id))
                             .OfType<AttackProhibitionEffect>().Select(effect => (Source: a.Id, Effect: effect))))
            {
                var ziel = attack.Defender.IsValid ? attack.Defender : attack.Player;

                if (!prohibition.Effect.MayAttack(id, ziel, state, prohibition.Source))
                {
                    return ActionResult.Rejected(
                        $"{def.Name} {prohibition.Effect.Describe()} (from {state.Cards.GetDefinition(prohibition.Source).Name}).");
                }
            }
            if (DefenderPreventsAttacking(state, card, def))
                return ActionResult.Rejected($"{def.Name} has defender and cannot attack.");
            // Evil Eye of Orms-by-Gore / Urborg: "Non-Eye creatures you control can't attack."
            if (!IsFaceDownObject(card) && EvilEyeStatics.ForbidsAttack(state, card))
                return ActionResult.Rejected($"{def.Name} can't attack while its controller controls an Evil Eye (non-Eye creatures can't attack).");
            // Akron Legionnaire: "Except for creatures named Akron Legionnaire and artifact creatures, creatures you control can't attack."
            if (!IsFaceDownObject(card) && AkronLegionnaireStatics.ForbidsAttack(state, card))
                return ActionResult.Rejected($"{def.Name} can't attack while Akron Legionnaire restricts attacks.");
            // Moat: "Creatures without flying can't attack."
            if (!IsFaceDownObject(card) && MoatStatics.ForbidsAttack(state, card))
                return ActionResult.Rejected($"{def.Name} can't attack because it doesn't have flying (Moat).");
            if (!IsFaceDownObject(card) && KeywordAttackGate.Forbidding(state, card) is { } attackKeywords)
                return ActionResult.Rejected($"{def.Name} can't attack without {string.Join(" or ", attackKeywords)}.");
            // Light of Day: "Black creatures can't attack or block."
            if (!IsFaceDownObject(card) && LightOfDayStatics.Forbids(state, card))
                return ActionResult.Rejected($"{def.Name} can't attack because black creatures can't attack or block (Light of Day).");
            // Song of Serenity: "Creatures that are enchanted can't attack or block."
            if (!IsFaceDownObject(card) && SongOfSerenityStatics.Forbids(state, card))
                return ActionResult.Rejected($"{def.Name} can't attack because enchanted creatures can't attack or block (Song of Serenity).");
            // Kulrath Knight: "Creatures your opponents control with counters on them can't attack or block."
            if (!IsFaceDownObject(card) && KulrathKnightStatics.Forbids(state, card))
                return ActionResult.Rejected($"{def.Name} can't attack because creatures with counters can't attack or block (Kulrath Knight).");
            // Paper Tiger / Rock Lobster / Scissors Lizard: named-creature combat ban.
            if (!IsFaceDownObject(card) && NamedCreatureCombatBanStatics.Forbids(state, card))
                return ActionResult.Rejected($"{def.Name} can't attack or block (named-creature ban).");
            // Peacekeeper: "Creatures can't attack."
            if (!IsFaceDownObject(card) && PeacekeeperStatics.Active(state))
                return ActionResult.Rejected($"{def.Name} can't attack (Peacekeeper).");
            if (!IsFaceDownObject(card) && _takenExtraTurn is not null
                && PrintedRestrictions.CannotAttackDuringExtraTurns(def.OracleText, def.Name))
                return ActionResult.Rejected($"{def.Name} can't attack during extra turns.");
            if (!IsFaceDownObject(card)
                && PrintedRestrictions.CannotAttackIfAttackedDuringYourLastTurn(def.OracleText, def.Name)
                && card.TurnBound.Any(e => e.Kind == "magic.attacked-during-your-last-turn" && e.ExpiresOnTurn > state.TurnNumber))
                return ActionResult.Rejected($"{def.Name} can't attack because it attacked during your last turn.");
            // Dandan: "can't attack unless defending player controls an Island."
            if (!IsFaceDownObject(card) && DandanStatics.ForbidsAttack(state, card, defender))
                return ActionResult.Rejected($"{def.Name} can't attack unless the defending player controls an Island.");
            if (!IsFaceDownObject(card) && defender.IsValid
                && PrintedRestrictions.CannotAttackIfDefendingPlayerControlsUntappedCreatureWithPower(def.OracleText, def.Name) is { } attackGate
                && state.Battlefields.Any(c => c.Controller == defender
                    && !c.IsTapped
                    && HasCurrentType(state, c.Id, MagicCardTypes.Creature)
                    && (attackGate.OrLess ? PowerOf(state, c) <= attackGate.N : PowerOf(state, c) >= attackGate.N)))
                return ActionResult.Rejected($"{def.Name} can't attack because the defending player controls an untapped creature meeting its restriction.");
            if (GenericAura.Restricts(state, card, aura => aura.CantAttack))
                return ActionResult.Rejected($"{def.Name} can't attack (an attached Aura).");
            if (StaticCreatureGrants.Restricts(state, card, program => program.CantAttack))
                return ActionResult.Rejected($"{def.Name} can't attack (a conditional ability).");
            if (GenericAura.ForbidsAttacking(state, card, defender))
                return ActionResult.Rejected($"{def.Name} can't attack that player or their planeswalkers (an attached Aura).");
            // Promise of Loyalty: a creature with a vow counter can't attack the spell's caster.
            if (PromiseOfLoyaltyEffect.VowForbidsAttack(card, defender))
                return ActionResult.Rejected($"{def.Name} can't attack you while it has a vow counter.");
            // Island Sanctuary: while protected, only flying or islandwalk creatures may attack.
            if (!IsFaceDownObject(card) && IslandSanctuaryStatics.IsProtected(state, defender)
                && !HasBlockingKeyword(state, card, MagicKeywords.Flying)
                && !HasBlockingKeyword(state, card, MagicKeywords.Islandwalk))
                return ActionResult.Rejected($"{def.Name} can't attack that player while Island Sanctuary protects them (only flying or islandwalk creatures can).");
        }

        foreach (var declaredId in declared)
        {
            if (state.Cards.TryGet(declaredId) is not { } declaredCard || IsFaceDownObject(declaredCard)) continue;
            var declaredDef = state.Cards.GetDefinition(declaredId);
            if (AttackSetConditionStatics.Of(declaredDef) is { } setGate && !setGate.Allows(state, declaredCard, declared))
                return ActionResult.Rejected($"{declaredDef.Name} can't attack: {setGate.Printed}");
        }

        if (ValidateAttackBands(state, attack.AttackBands, declared) is { } bandError)
            return ActionResult.Rejected(bandError);
        if (ValidateAttackedPermanents(state, attack, defender, declared) is { } walkerError)
            return ActionResult.Rejected(walkerError);
        if (Saddle.Error(state, attack) is { } saddleError)
            return ActionResult.Rejected(saddleError);
        if (Enlist.Error(state, attack) is { } enlistError)
            return ActionResult.Rejected(enlistError);
        if (Exert.Error(state, attack) is { } exertError)
            return ActionResult.Rejected(exertError);

        // CR 508.1h: combine every applicable cost before accepting the declaration.
        // This model uses int mana amounts; reject unrepresentable totals, never wrap to a free attack.
        var genericCost = 0;
        if (attack.Attackers.Count > 0)
        {
            try
            {
                var tax = AttackTaxOf(state, defender);
                if (tax is not null) genericCost = checked(tax.PerCreature * attack.Attackers.Count);
            }
            catch (OverflowException)
            {
                return ActionResult.Rejected("The total attack cost exceeds the supported mana amount.");
            }
        }

        // CR 506.5: "can't attack alone" - it may not be the only creature declared as an attacker. The printed
        // restriction belongs to a face-up creature; a bestowed Aura can also impose it on its host.
        if (requirements && attack.Attackers.Count == 1 && state.Cards.Get(attack.Attackers[0]) is { } lone
            && state.Cards.GetDefinition(lone.Id) is var loneDefinition
            && (!IsFaceDownObject(lone) && AloneRestriction.CantAttackAlone(loneDefinition) || CannotAttackAlone(state, lone, loneDefinition)))
            return ActionResult.Rejected($"{(IsFaceDownObject(lone) ? "The face-down creature" : loneDefinition.Name)} can't attack alone.");

        // CR 508.1d: a creature that "attacks each combat if able" has to be declared when adding it is legal and costs nothing.
        if (requirements && genericCost == 0 && !state.Player(attackPhase.AttackingPlayer).HasLost)
        {
            foreach (var creature in state.Battlefields)
            {
                if (creature.Controller != attack.Player || declared.Contains(creature.Id) || IsFaceDownObject(creature)
                    || !CanAttack(creature, state)
                    || !RequiresAttackDeclaration(state, creature)) continue;
                // A requirement with a cost to attack is not enforced (CR 508.1d); an unrepresentable tax is a cost too.
                bool taxed;
                try { taxed = AttackTaxOf(state, defender) is not null; }
                catch (OverflowException) { taxed = true; }
                if (taxed) break;
                var wider = attack with { Attackers = [.. attack.Attackers, creature.Id], Defender = defender };
                if (ValidateAttack(state, wider, requirements: false).Accepted)
                    return ActionResult.Rejected($"{state.Cards.GetDefinition(creature.Id).Name} attacks each combat if able.");
            }
        }

        // CR 701.15b / 508.1d: a goaded attacker must attack a player other than its goader if able.
        if (requirements && genericCost == 0 && !state.Player(attackPhase.AttackingPlayer).HasLost
            && defender.IsValid && attack.Attackers.Count > 0
            && GoadTargetRequirementError(state, attack,
                attack.Attackers.ToDictionary(id => id, _ => defender), DefendingPlayers(state, attack.Player)) is { } goadError)
            return ActionResult.Rejected(goadError);

        // CR 702.141a / 508.1d: an encore token attacks the opponent, not a planeswalker, if able (MagicRules.EncoreAttacks.cs).
        if (requirements && genericCost == 0 && !state.Player(attackPhase.AttackingPlayer).HasLost
            && EncoreDuelAttackError(state, attack, defender) is { } encoreError)
            return ActionResult.Rejected(encoreError);

        return ValidateChosenAttackPayment(state, attack, genericCost);
    }

    /// <summary>
    /// The supported current source colors used by protection, not the mana actually paid.
    /// </summary>
    /// <remarks>
    /// CR 105.2 / 202.2: every color matters, including either color of a multicolored source.
    /// The existing definition colors include imported indicators. Modeled face-down objects and
    /// Devoid have no colors (CR 708.2 / 702.114a); symbols and names share one normalization.
    /// </remarks>
    internal static IReadOnlyList<string> CurrentColorSymbols(MatchState state, CardInstanceId id)
    {
        var card = state.Cards.Get(id);
        if ((card.IsFaceDown && card.Zone.Kind is ZoneKind.Battlefield or ZoneKind.Stack)
            || HasBlockingKeyword(state, card, MagicKeywords.Devoid))
            return Array.Empty<string>();
        // Deathlace cycle: "becomes <color>" replaces the object's colors while it is a
        // spell or permanent (the tag rides the card; devoid above still wins).
        if (BecomeColorStatics.ColorOf(card) is { } became)
            return [MagicKeywords.ProtectionColors.SymbolToName(became) == "blue" ? "U" : became[0].ToString()];
        // A self-animation that names colors sets them (layer 5).
        if (SelfAnimation.Of(state, card) is { Colors.Count: > 0 } animation) return animation.Colors;
        // CR 202.2: hybrid and Phyrexian symbols are colored too (HybridMana.Colors).
        return AddedCharacteristics.WithColors(card, CurrentSplitFace(state, id) is { } face
            ? HybridMana.WithHybridColors(XmageCatalogLoader.NormaliseColours(XmageCardText.ManaColorsOf(face.PrintedManaCost)), face.PrintedManaCost)
            : state.Cards.GetDefinition(id) is var definition ? HybridMana.WithHybridColors(definition.ManaColors, definition.PrintedManaCost) : []);
    }

    public static bool HasCurrentColor(MatchState state, CardInstanceId id, string color)
    {
        var wanted = MagicKeywords.ProtectionColors.SymbolToName(color);
        foreach (var symbol in CurrentColorSymbols(state, id))
            if (MagicKeywords.ProtectionColors.SymbolToName(symbol) == wanted) return true;
        return false;
    }

    /// <summary>
    /// Whether this object is currently hidden, which is the only state in which a card's printed
    /// characteristics are not its characteristics.
    /// </summary>
    /// <remarks>
    /// CR 708.2 (a face-down permanent) and CR 708.4 (a face-down spell) replace the printed values;
    /// a face-down card in a hidden zone does not - a card that is merely unlooked-at is still the
    /// card it is printed as (CR 708.6 says the face-down status ends when it leaves the battlefield
    /// or the stack). Restricting on the zone is what keeps "look at my hand" questions honest.
    /// </remarks>
    private static bool IsFaceDownObject(CardInstance card) =>
        card.IsFaceDown && card.Zone.Kind is ZoneKind.Battlefield or ZoneKind.Stack;

    /// <summary>
    /// The types a permanent has right now (CR 205.2), as the words its type line carries.
    /// </summary>
    /// <remarks>
    /// <para>
    /// CR 708.2a is why this is a question and not a field read: a face-down permanent's
    /// characteristics are the face-down creature's - one base type, no subtypes, no supertypes, no
    /// color, no text - whatever is printed underneath it. A predicate that read
    /// <c>definition.Types</c> itself would answer for the card in the table rather than for the
    /// permanent on the battlefield, and those stop being the same object the moment somebody turns
    /// one face down. That is not a corner case: it is Terror's target list changing while the spell
    /// is on the stack.
    /// </para>
    /// <para>
    /// This is also where milestone M5's layer work lands (CR 613.3 layer 3, CR 613.4 layer 6):
    /// type-changing and copy effects change the answer here, and every leaf that asks this question
    /// follows without being touched. That is the reason no predicate reads the definition directly.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<string> CurrentTypeSymbols(MatchState state, CardInstanceId id)
    {
        var card = state.Cards.Get(id);
        // Phased out (CR 702.26): treated as though it does not exist.
        if (card.PhasedOut) return Array.Empty<string>();
        var types = UnanimatedTypeSymbols(state, card);
        // A self-animation ("~ becomes a 2/1 blue Faerie creature until end of turn") adds its types (SelfAnimation).
        if (!IsFaceDownObject(card) && SelfAnimation.Of(state, card) is { } animation) types = animation.Apply(types);
        // "Target land becomes the basic land type of your choice until end of turn" (Jinx): the
        // stamped basic type replaces the land's other basic types (LandTypeStamp).
        if (!IsFaceDownObject(card) && LandTypeStamp.Of(state, card) is { } stampedType)
            types = [.. types.Where(type => !MagicBasicLands.All.Contains(type, StringComparer.OrdinalIgnoreCase)
                && !type.Equals("Wastes", StringComparison.OrdinalIgnoreCase)), stampedType];
        // Gourmand's Talent: artifacts its controller's Talent... during that player's turn are Foods too.
        if (!IsFaceDownObject(card) && GourmandTalent.Applies(state, card, types)
            && !types.Contains("Food", StringComparer.OrdinalIgnoreCase))
            types = [.. types, "Food"];
        // Jandor, Fortuned Traveler: Beast/Camel/Horse/Elephant/Wolf creatures its controller controls are Mounts too.
        if (!IsFaceDownObject(card) && JandorMountGrant.Applies(state, card, types))
            types = [.. types, "Mount"];
        // Job select Equipment: "Equipped creature ... is a Knight in addition to its other types."
        if (!IsFaceDownObject(card))
        {
            var grantedTypes = EquipmentTypeGrants.TypesOf(state, id)
                .Where(type => !types.Contains(type, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (grantedTypes.Length > 0) types = [.. types, .. grantedTypes];
        }
        // Living Lands: "All Forests are 1/1 creatures that are still lands."
        if (!IsFaceDownObject(card) && LivingLandsStatics.Applies(state, card)
            && !types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase))
            types = [.. types, MagicCardTypes.Creature];
        // Titania's Song: "Each noncreature artifact ... becomes an artifact creature ...".
        if (!IsFaceDownObject(card) && TitaniaSongStatics.Applies(state, card)
            && !types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase))
            types = [.. types, MagicCardTypes.Creature];
        return Animated(state, card, types) ? AddAnimatedCreatureType(types) : types;
    }

    private static IReadOnlyList<string> UnanimatedTypeSymbols(MatchState state, CardInstance card)
    {
        // The face-down face is a creature and nothing else (CR 708.2a) - not "the printed types with
        // the extras taken out", because the printed types are not part of what it currently is.
        if (IsFaceDownObject(card)) return new[] { MagicCardTypes.Creature };
        if (IsBestowedAura(state, card)) return BestowRecipe.AuraTypes;
        if (CurrentSplitFace(state, card.Id) is { } face) return AddedCharacteristics.WithTypes(card, face.Types);
        // "It's an enchantment." (the Enduring return): the permanent's type is the named one.
        if (card.Tags.Contains(EnduringReturn.ReplacementTag)) return EnduringReturn.Types;
        var definition = state.Cards.GetDefinition(card.Id);
        // "... is a black Zombie in addition to its other colors and types" (AddedCharacteristics).
        var types = AddedCharacteristics.WithTypes(card, definition.HasType(MagicCardTypes.Land) ? ProjectLandTypes(state, card) ?? definition.Types : definition.Types);
        // Saheeli's Artistry: a copy token that's an artifact in addition to its other types (CR 707.2, copiable value).
        if (card.Tags.Contains(TokenCopy.ArtifactInAdditionTag)
            && !types.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase))
            types = [MagicCardTypes.Artifact, .. types];
        // Stone by Sunlight: the target is an artifact in addition to its other types until end of turn.
        if (AddArtifactTypeAndIndestructibleTargetEffect.Applies(state, card)
            && !types.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase))
            types = [.. types, MagicCardTypes.Artifact];
        // Impending (CR 702.176a): "It's not a creature for as long as it has a time counter on it."
        return Impending.NotACreature(card) || Devotion.NotACreature(state, card)
            ? types.Where(type => !type.Equals(MagicCardTypes.Creature, StringComparison.OrdinalIgnoreCase)).ToArray()
            : types;
    }

    // Layer 4: an animated artifact (Animate Artifact) or a crewed Vehicle is also a creature.
    private static bool Animated(MatchState state, CardInstance card, IReadOnlyList<string> unanimatedTypes) =>
        AnimateArtifactRecipe.Animates(state, card, unanimatedTypes) || Crew.IsCrewed(state, card, unanimatedTypes)
        || Station.IsCreature(state, card, unanimatedTypes);

    private static IReadOnlyList<string> AddAnimatedCreatureType(IReadOnlyList<string> types)
    {
        var animated = types.ToList();
        animated.Insert(animated.FindIndex(type => type.Equals(MagicCardTypes.Artifact, StringComparison.OrdinalIgnoreCase)) + 1,
            MagicCardTypes.Creature);
        return animated;
    }

    /// <summary>
    /// The subtypes a permanent has right now (CR 205.2, CR 205.3m).
    /// </summary>
    /// <remarks>
    /// Derived from <see cref="CurrentTypeSymbols"/>, so the face-down answer is empty without being
    /// special-cased in two places: reading subtypes out of a type line that says only "Creature"
    /// finds none. The vocabulary is the creature-type list; a word from another subtype set (a land
    /// type, an artifact type) is not in the engine's vocabulary yet, so a manifest naming one stays
    /// a gap and falls back to the interpreter instead of becoming a predicate that answers "no" to
    /// every permanent.
    /// </remarks>
    public static IReadOnlySet<string> CurrentSubtypeSymbols(MatchState state, CardInstanceId id)
    {
        var card = state.Cards.Get(id);
        // "Target creature becomes the creature type of your choice until end of turn." (Trickery Charm).
        if (CreatureTypeOverride.Of(state, card) is { } overridden)
            return new HashSet<string>([overridden], StringComparer.OrdinalIgnoreCase);
        // "loses all abilities and becomes a <type>": the animation's creature types replace all old ones.
        if (SelfAnimation.Of(state, card) is { LosesAllAbilities: true, Subtypes.Count: > 0 } animated)
            return new HashSet<string>(animated.Subtypes, StringComparer.OrdinalIgnoreCase);
        // A face-down object loses printed changeling, but effects can still grant changeling.
        var symbols = card.HasGranted(MagicKeywords.Changeling)
            || HasPrintedAbilities(card) && state.Cards.GetDefinition(id).HasKeyword(MagicKeywords.Changeling)
            // Maskwood Nexus: creatures its controller controls are every creature type.
            || !IsFaceDownObject(card) && HasCurrentType(state, id, MagicCardTypes.Creature) && MaskwoodNexus.ActiveFor(state, card)
            // Amorphous Axe / Runed Stalactite: equipped creature is every creature type.
            || !IsFaceDownObject(card) && HasCurrentType(state, id, MagicCardTypes.Creature) && EquipmentAttachment.MakesEveryCreatureType(state, id)
            ? new HashSet<string>(CreatureTypes.All, StringComparer.OrdinalIgnoreCase)
            : CreatureTypes.Read(CurrentTypeSymbols(state, id));
        // Duplicant also has the last imprinted creature card's creature types.
        if (!IsFaceDownObject(card) && DuplicantStatics.LastImprintedCreature(state, card) is { } imprinted)
        {
            var union = new HashSet<string>(symbols, StringComparer.OrdinalIgnoreCase);
            foreach (var subtype in CreatureTypes.Read(imprinted.Types))
                union.Add(subtype);
            return union;
        }
        return symbols;
    }

    /// <summary>
    /// The supertypes a permanent has right now (CR 205.4) - and not, per the same rule, types.
    /// </summary>
    public static IReadOnlyList<string> CurrentSupertypeSymbols(MatchState state, CardInstanceId id)
    {
        List<string>? found = null;

        var notLegendary = state.Cards.Get(id).Tags.Contains(TokenCopy.NotLegendaryTag);
        foreach (var word in CurrentTypeSymbols(state, id))
        {
            // A copy created "except it's legendary" has no legendary supertype (CR 707.9b).
            if (MagicSupertypes.Canonical(word) is { } supertype
                && !(notLegendary && supertype.Equals("Legendary", StringComparison.OrdinalIgnoreCase)))
                (found ??= new List<string>()).Add(supertype);
        }

        return found ?? (IReadOnlyList<string>)Array.Empty<string>();
    }

    /// <summary>Whether something is of a type right now (CR 205.2), in any casing.</summary>
    public static bool HasCurrentType(MatchState state, CardInstanceId id, string type)
    {
        var card = state.Cards.Get(id);
        if (card.PhasedOut) return false;
        var types = UnanimatedTypeSymbols(state, card);
        if (!IsFaceDownObject(card) && SelfAnimation.Of(state, card) is { } animation) types = animation.Apply(types);
        if (!IsFaceDownObject(card) && GourmandTalent.Applies(state, card, types)
            && !types.Contains("Food", StringComparer.OrdinalIgnoreCase))
            types = [.. types, "Food"];
        if (!IsFaceDownObject(card) && JandorMountGrant.Applies(state, card, types))
            types = [.. types, "Mount"];
        if (!IsFaceDownObject(card))
        {
            var grantedTypes = EquipmentTypeGrants.TypesOf(state, id)
                .Where(grantedType => !types.Contains(grantedType, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (grantedTypes.Length > 0) types = [.. types, .. grantedTypes];
        }
        // Living Lands: "All Forests are 1/1 creatures that are still lands."
        if (!IsFaceDownObject(card) && LivingLandsStatics.Applies(state, card)
            && !types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase))
            types = [.. types, MagicCardTypes.Creature];
        // Titania's Song: "Each noncreature artifact ... becomes an artifact creature ...".
        if (!IsFaceDownObject(card) && TitaniaSongStatics.Applies(state, card)
            && !types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase))
            types = [.. types, MagicCardTypes.Creature];
        return types.Contains(type, StringComparer.OrdinalIgnoreCase)
            || type.Equals(MagicCardTypes.Creature, StringComparison.OrdinalIgnoreCase) && Animated(state, card, types);
    }

    /// <summary>Whether something has a subtype right now (CR 205.2, CR 205.3m).</summary>
    public static bool HasCurrentSubtype(MatchState state, CardInstanceId id, string subtype) =>
        LandSubtypes.Contains(subtype) ? HasCurrentLandSubtype(state, state.Cards.Get(id), subtype)
            : CurrentSubtypeSymbols(state, id).Contains(CreatureTypes.Normalize(subtype));

    /// <summary>Whether something has a supertype right now (CR 205.4).</summary>
    public static bool HasCurrentSupertype(MatchState state, CardInstanceId id, string supertype) =>
        CurrentSupertypeSymbols(state, id)
            .Contains(MagicSupertypes.Canonical(supertype) ?? supertype, StringComparer.OrdinalIgnoreCase);

    internal static IReadOnlyList<string> ProtectionSourceColors(MatchState state, CardInstanceId id) =>
        NormalizeProtectionColors(CurrentColorSymbols(state, id));

    internal static IReadOnlyList<string> ProtectionColorsForDefinition(CardDefinition definition) =>
        definition.HasKeyword(MagicKeywords.Devoid) ? [] : NormalizeProtectionColors(definition.ManaColors);

    private static IReadOnlyList<string> NormalizeProtectionColors(IReadOnlyList<string> colors) => colors
            .Select(MagicKeywords.ProtectionColors.SymbolToName)
            .Where(color => MagicKeywords.ProtectionColors.All.Contains(color, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>
    /// Current printed or granted keywords used to determine a permanent's protection.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Granted protection lives on the instance rather than its definition, so both printed
    /// and temporary protection colours must be consulted by blocking and damage checks.
    /// </para>
    /// <para>
    /// Both sources, because they are the same rule from two directions: a card that prints
    /// "protection from red" and a card that is handed protection from red are protected the same
    /// way, and asking only one of them protects half the cards that are protected.
    /// </para>
    /// </remarks>
    private static IEnumerable<string> ProtectionKeywordsOf(MatchState state, CardInstanceId id, CardInstanceId? exceptAura = null) =>
        PrintedAndTurnProtection(state, id).Concat(GenericAura.ProtectionGrants(state, id, exceptAura))
            .Concat(EquipmentAttachment.ProtectionGrants(state, id))
            .Concat(Soulbond.ProtectionGrants(state, id));

    private static IEnumerable<string> PrintedAndTurnProtection(MatchState state, CardInstanceId id)
    {
        var karte = state.Cards.Get(id);
        var def = state.Cards.GetDefinition(id);

        if (def is null)
            return Array.Empty<string>();

        return (IsFaceDownObject(karte) || karte.HasTurnBound(LiegeForest) || SelfAnimation.HasNoAbilities(karte)
                ? Array.Empty<string>() : def.Keywords)
            .Concat(karte is null
                ? Array.Empty<string>()
                : karte.TurnBound
                    .Where(e => e.Keyword is not null)
                    .Select(e => e.Keyword!));
    }

    /// <summary>
    /// Whether a source's normalized, distinct colors match this permanent's protection (CR 702.16).
    /// </summary>
    /// <remarks>
    /// Colorless sources match no color-based protection. Multicolored is a separate quality from each color.
    /// </remarks>
    internal static bool ProtectedFrom(MatchState state, CardInstanceId id, IReadOnlyList<string> sourceColors,
        CardInstanceId? exceptWard = null)
    {
        if (sourceColors.Count == 0)
            return false;
        return ProtectionKeywordsOf(state, id, exceptWard).Any(keyword =>
            keyword == MagicKeywords.ProtectionFromMulticolored && sourceColors.Count > 1
            || MagicKeywords.ProtectionColors.ColorOf(keyword) is { } color && sourceColors.Contains(color, StringComparer.Ordinal))
            // Ward is a continuous grant and can protect a host with no printed or turn-bound keywords.
            || WardRecipe.GrantsProtection(state, id, sourceColors, exceptWard);
    }

    private static bool HasColorProtectedSpellTarget(MatchState state, CardInstanceId source, IReadOnlyList<CardInstanceId> targets,
        IReadOnlyList<string>? announcedColors = null, bool spell = false)
    {
        IReadOnlyList<string>? colors = null;
        foreach (var id in targets)
        {
            // Continuous grants such as Ward do not appear on the target's printed or turn-bound keywords.
            if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield }) continue;
            // A source that ceased to exist and left no colors behind cannot be asked for its current ones (CR 113.7a).
            colors ??= announcedColors ?? (state.Cards.TryGet(source) is null ? [] : ProtectionSourceColors(state, source));
            if (ProtectedFrom(state, id, colors) || ProtectedFromSource(state, id, source)) return true;
            if (spell && PermanentsCantBeTargetedByOpponentSpellColorsEffect.Applies(state, source, id)) return true;
        }
        return false;
    }

    /// <summary>
    /// Protection from a quality of the source itself (ProtectionQuality: "from artifacts", "from Demons", "from everything"),
    /// the part of CR 702.16 that a source's colours alone cannot answer.
    /// </summary>
    internal static bool ProtectedFromSource(MatchState state, CardInstanceId id, CardInstanceId source)
    {
        if (!source.IsValid || source == id || state.Cards.TryGet(source) is not { } card) return false;
        IReadOnlyList<string>? colors = null;
        foreach (var keyword in ProtectionKeywordsOf(state, id))
            if (keyword.StartsWith(MagicKeywords.Protection + ":", StringComparison.Ordinal)
                && ProtectionQuality.Protects(state, keyword, card, colors ??= ProtectionSourceColors(state, source)))
                return true;
        return false;
    }

    private ActionResult ValidateBlock(MatchState state, DeclareBlockersAction block)
    {
        var eligibility = ValidateBlockAssignments(state, block);
        if (!eligibility.Accepted) return eligibility;
        if (SilentArbiterStatics.LimitsBlockers(state) && block.Assignments.Select(a => a.Blocker).Distinct().Count() > 1)
            return ActionResult.Rejected("No more than one creature can block each combat (Silent Arbiter).");
        // CR 702.111b: count distinct assigned creatures per attacker, not across the declaration.
        foreach (var group in block.Assignments.GroupBy(assignment => assignment.Attacker))
            if (group.Count() == 1 && HasBlockingKeyword(state, state.Cards.Get(group.Key), MagicKeywords.Menace))
                return ActionResult.Rejected("A creature with menace requires two or more blockers.");
            else if (group.Count() < MinimumBlockers(state, state.Cards.Get(group.Key)))
                return ActionResult.Rejected(AllCreaturesBlockRule.Required(state, state.Cards.Get(group.Key)) is not null
                    ? "This creature can't be blocked unless all creatures defending player controls block it."
                    : "This creature can't be blocked except by two or more creatures.");
        var blockContext = (MagicCombatContext)state.PhaseContext!;
        var required = PlanRequiredBlocks(state, blockContext,
            blockContext.AttackerChoosesBlockers && !blockContext.IsSplitAttack ? blockContext.DefendingPlayer : block.Player);
        if (required is not null && required.Score(block.Assignments) < required.Score(required.Assignments))
            return ActionResult.Rejected("Declare blocks that satisfy the maximum number of blocking requirements.");
        return eligibility;
    }

    /// <summary>Checks individual assignments for planning; this is not permission to submit an incomplete group.</summary>
    private ActionResult ValidateBlockAssignments(MatchState state, DeclareBlockersAction block,
        HashSet<CardInstanceId>? attacked = null)
    {
        if (state.PhaseContext is not MagicCombatContext blockPhase)
            return ActionResult.Rejected("Blocking only happens in combat.");
        if (blockPhase.Current != CombatStep.DeclareBlockers)
            return ActionResult.Rejected("It is not the declare blockers step.");
        // CR 509.1: only the defending player performs this turn-based action,
        // including an explicit declaration of no blockers. Other seats wait.
        if (!blockPhase.DefendingPlayer.IsValid || block.Player != BlockDeclarationPlayer(state, blockPhase))
            return ActionResult.Rejected("Only the defending player declares blockers.");
        // CR 800.4h transfers the rule choice, not control of the successor's creatures.
        // No objects remain under a departed player's control after CR 800.4a.
        if (blockPhase.DefendingTeam is null && !blockPhase.IsSplitAttack && state.Player(blockPhase.DefendingPlayer).HasLost && block.Assignments.Count > 0)
            return ActionResult.Rejected("A departed defender has no creatures that may block.");

        var usedBlockers = block.Assignments.Count > 1 ? new HashSet<CardInstanceId>() : null;
        var usedPairs = block.Assignments.Count > 1 ? new HashSet<BlockAssignment>() : null;
        attacked ??= blockPhase.Attackers.ToHashSet();

        foreach (var pair in block.Assignments)
        {
            if (pair is null) return ActionResult.Rejected("A blocking assignment cannot be empty.");
            var (blockerId, attackerId) = pair;
            if (state.Cards.TryGet(blockerId) is not { } blocker)
                return ActionResult.Rejected($"Unknown blocker {blockerId}.");
            if (usedPairs?.Add(pair) == false || usedBlockers?.Add(blockerId) == false && BlockingRequirementCount(state, blocker) == 0
                && block.Assignments.Count(other => other?.Blocker == blockerId) > AdditionalBlocks.Capacity(state, blocker))
                return ActionResult.Rejected($"Blocker {blockerId} is assigned twice.");
            // CR 805.10d: with shared team turns the defending team blocks with all its creatures.
            // Odric: the attacking player declares, but the blockers are still the defender's.
            if (blocker.Zone.Kind != ZoneKind.Battlefield || !OnBlockingSide(state, blockPhase, blocker.Controller,
                    blockPhase.AttackerChoosesBlockers && !blockPhase.IsSplitAttack ? blockPhase.DefendingPlayer : block.Player))
                return ActionResult.Rejected($"{blockerId} is not a creature you control.");
            if (!CanBlock(blocker, state, attackerId))
                return ActionResult.Rejected($"{blocker.DefinitionId} cannot block.");
            if (!attacked.Contains(attackerId))
                return ActionResult.Rejected($"{attackerId} is not attacking.");
            // CR 802.4a: a defending player's creatures block only creatures attacking that player or their planeswalkers.
            if (blockPhase.IsSplitAttack && blockPhase.DefenderOf(attackerId) != block.Player)
                return ActionResult.Rejected("A creature can block only a creature that attacks its controller or a planeswalker its controller controls.");

            foreach (var restriction in AttachedAuraBonus.AttachedTo(state, blockerId).Where(a => !a.IsFaceDown)
                         .SelectMany(a => MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(a.Id))
                             .OfType<AuraControllerBlockRestriction>().Select(effect => (Source: a.Id, Effect: effect))))
                if (!restriction.Effect.MayBlock(state, restriction.Source, blockerId, attackerId))
                    return ActionResult.Rejected("This creature cannot block the Aura controller's creatures.");


            // CR 702.9b / 702.17b: flying requires a flying or reach blocker.
            var attacker = state.Cards.Get(attackerId);
            if (HasBlockingKeyword(state, attacker, MagicKeywords.Flying)
                && !HasBlockingKeyword(state, blocker, MagicKeywords.Flying)
                && !HasBlockingKeyword(state, blocker, MagicKeywords.Reach)
                && !BlockPermissionStatics.AllowsReachAgainst(state, blocker, attacker))
                return ActionResult.Rejected("A flying attacker requires a blocker with flying or reach.");

            if (EvasionBlockRestriction(state, attacker, blocker) is { } evasionError)
                return ActionResult.Rejected(evasionError);

            if (!CanBlockIntimidate(state, attackerId, blockerId))
                return ActionResult.Rejected("Intimidate requires an artifact creature or a blocker sharing a color with the attacker.");

            if (!CanBlockFear(state, attackerId, blockerId))
                return ActionResult.Rejected("Fear requires an artifact creature or a black creature as blocker.");

            // Protection, unlike hexproof, restricts blocking and checks every source color.
            if (ProtectedFrom(state, attackerId, ProtectionSourceColors(state, blockerId)) || ProtectedFromSource(state, attackerId, blockerId))
                return ActionResult.Rejected("Protection prevents this creature from blocking that attacker.");

            // Beide muessen hier bekannt sein - Blocker und Angreifer - weil die Regel eine
            // Ausnahme nennen kann ("except by creatures with defender"), und die Ausnahme ist
            // eine Eigenschaft des Blockers.
            foreach (var prohibition in AttachedAuraBonus.AttachedTo(state, attackerId)
                         .Where(a => !a.IsFaceDown)
                         .SelectMany(a => MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(a.Id)))
                         .OfType<BlockProhibitionEffect>())
            {
                if (!prohibition.MayBeBlockedBy(attackerId, blockerId, state))
                {
                    return ActionResult.Rejected(
                        $"{state.Cards.GetDefinition(attackerId).Name} {prohibition.Describe()}");
                }
            }
            if (EquipmentAttachment.MakesUnblockable(state, attackerId))
                return ActionResult.Rejected($"{state.Cards.GetDefinition(attackerId).Name} can't be blocked.");
        }

        foreach (var blockerId in block.Assignments.Select(pair => pair.Blocker).Distinct())
        {
            if (state.Cards.TryGet(blockerId) is not { } blockerCard || IsFaceDownObject(blockerCard)) continue;
            var blockerDef = state.Cards.GetDefinition(blockerId);
            if (BlockConditionStatics.SetOf(blockerDef) is { } blockSetGate && !blockSetGate.Allows(state, blockerCard, block.Assignments))
                return ActionResult.Rejected($"{blockerDef.Name} can't block: {blockSetGate.Printed}");
        }

        // CR 500-style ceiling: "can't be blocked by more than one creature" caps how many of the
        // defender's creatures may answer one attacker. Judged per group, because one declaration can
        // answer several attackers and each group is judged against its own attacker.
        foreach (var group in block.Assignments.GroupBy(assignment => assignment.Attacker))
        {
            if (group.Count() <= 1) continue;
            if (MaxBlockersFor(state, state.Cards.Get(group.Key)) is not { } limit) continue;
            if (group.Count() > limit)
                return ActionResult.Rejected("A creature can't be blocked by more than one creature.");
        }

        // CR 506.5: "can't block alone" - it may not be the only creature declared as a blocker.
        // The blocker set is tracked only for multi-assignment declarations, so read the distinct blockers here.
        if (block.Assignments.Select(pair => pair.Blocker).Distinct().ToArray() is [var loneId]
            && state.Cards.Get(loneId) is { } lone && !IsFaceDownObject(lone)
            && AloneRestriction.CantBlockAlone(state.Cards.GetDefinition(lone.Id)))
            return ActionResult.Rejected($"{state.Cards.GetDefinition(lone.Id).Name} can't block alone.");

        return ActionResult.AcceptedResult;
    }

    /// <summary>
    /// Only the player a question was asked of may answer it.
    /// </summary>
    /// <remarks>
    /// <b>The one check every answer needs before its own handler sees it.</b> A search asks one
    /// player to pick a card; a second player answering it would move a card out of the wrong
    /// library. There was no check for this at all, and it is not a theoretical hole: the engine
    /// told the driver which player owed an answer and then accepted the answer from whoever
    /// happened to submit one.
    ///
    /// Ownership, selection counts and offered options are validated against the server request here;
    /// the kind-specific handler validates the effect and available resources.
    /// </remarks>
    private ActionResult ValidateDecisionAnswer(
        MatchState state, PlayerId answeringPlayer, ApplyDecisionAction answer)
    {
        if (answer.Request.Id != answer.Answer.Id)
            return ActionResult.Rejected("The answer does not belong to the question it was sent with.");

        // Ownership, shape and options come from the authoritative request, not a client copy.
        var request = state.FindPendingDecision(answer.Answer.Id);
        if (request is null)
            return ActionResult.Rejected($"Decision {answer.Answer.Id} is not open any more.");
        if (request.Player != answeringPlayer)
            return ActionResult.Rejected($"That question was asked of {request.Player}, not of {answeringPlayer}.");
        if (OathbreakerHeldMoveRefusal(state, request, answer.Answer) is { } heldMove)
            return ActionResult.Rejected(heldMove);
        if (Commander is not null && state.Stack.LastOrDefault() is { } entry
            && IsCommanderActivatedDrawDiscardContinuation(entry, request) && ResolveOutcome(state).Concluded)
            return ActionResult.Rejected("The match ended before this Commander draw/discard choice could resolve.");
        if (IsBlockerPileDecision(request))
            return ValidateBlockerPileAnswer(state, request, answer.Answer, out _);
        if (request.AbilityId == BlockerPileCapAbility)
            return ValidateBlockerPileCapAnswer(state, request, answer.Answer, out _);
        if (PlanechaseRules.IsQuestion(request))
        {
            var planar = ValidatePlanarAnswer(state, request, answer.Answer);
            return planar.Success ? ActionResult.AcceptedResult : ActionResult.Rejected(planar.Error!);
        }
        if (UndercityRules.IsQuestion(request))
        {
            var result = ValidateUndercityAnswer(state, request, answer.Answer);
            return result.Success ? ActionResult.AcceptedResult : ActionResult.Rejected(result.Error!);
        }
        if (IsSchemeQuestion(request))
        {
            var scheme = ValidateSchemeAnswer(state, request, answer.Answer);
            return scheme.Success ? ActionResult.AcceptedResult : ActionResult.Rejected(scheme.Error!);
        }
        if (IsBoundCounterPayment(request.AbilityId)
            && !TryGetOpenPayment(state, request.Id, NullRuntime.Instance, out _))
            return ActionResult.Rejected("This counterspell payment is no longer bound to its resolving spell.");
        if (IsEntryLandPaymentQuestion(request.AbilityId) && !TryGetEntryLandPayment(state, request, NullRuntime.Instance, out _))
            return ActionResult.Rejected("This entry-land payment is no longer bound to its resolving trigger.");
        if (IsColoredUpkeepPayment(request.AbilityId) && !TryGetColoredUpkeepPayment(state, request, NullRuntime.Instance, out _))
            return ActionResult.Rejected(ForceUpkeep.IsQuestion(request.AbilityId)
                ? "This Force of Nature payment is no longer bound to its resolving trigger."
                : "This Phantasmal Forces payment is no longer bound to its resolving trigger.");
        if (IsCharmPayment(request.AbilityId) && !TryGetCharmPayment(state, request, NullRuntime.Instance, out _))
            return ActionResult.Rejected("This Alpha lucky charm payment is no longer bound to its resolving trigger.");
        if (SpellbombDrawPaymentEffect.IsQuestion(request.AbilityId) && !TryGetSpellbombPayment(state, request, out _))
            return ActionResult.Rejected("This Nihil Spellbomb payment is no longer bound to its resolving trigger.");
        if (OptionalPaymentEffect.IsQuestion(request.AbilityId) && !TryGetOptionalPayment(state, request, out _, out _))
            return ActionResult.Rejected("This optional payment is no longer bound to its resolving ability.");

        if (AskCostCards.IsQuestion(request) && CostCardAnswerError(state, request, answer.Answer) is { } costCardError)
            return ActionResult.Rejected(costCardError);
        if (AskTargets.IsQuestion(request) && AskedTargetAnswerError(state, request, answer.Answer) is { } targetError)
            return ActionResult.Rejected(targetError);

        var validation = DecisionValidator.Validate(request, answer.Answer);
        if (!validation.Success)
            return ActionResult.Rejected(validation.Error ?? "Invalid decision answer.");
        if (IsTwiddleQuestion(request.AbilityId) && !IsValidTwiddleChoice(state, request))
            return ActionResult.Rejected("This Twiddle choice is no longer bound to its resolving spell and target.");
        if (IsDefenderChoice(request) && !ChosenCombatDefender(state, request, answer.Answer).IsValid)
            return ActionResult.Rejected("That defending player is no longer available.");
        if (_unpaidSpells.TryGetValue(request.Id, out var unpaid) && answer.Answer.SelectedOptionIds[0] != DecisionOptions.Decline
            && SpellCastingCardCostError(state, unpaid) is { } discardPaymentError)
            return ActionResult.Rejected(discardPaymentError);
        if (AskX.IsQuestion(request) && AskXAnswerError(state, request, answer.Answer) is { } askXError)
            return ActionResult.Rejected(askXError);
        if (unpaid is not null && answer.Answer.SelectedOptionIds[0] == DecisionOptions.AutoPay && OffersAutoPay(request)
            && AutoPaySources(state, unpaid) is null)
            return ActionResult.Rejected("Your mana and untapped mana sources cannot pay this cost.");
        if (IsBalanceChoice(request.AbilityId))
        {
            var valid = ValidateBalanceChoice(state, request, answer.Answer);
            if (!valid.Success) return ActionResult.Rejected(valid.Error!);
        }
        if (request.AbilityId == LegendRuleAbility)
        {
            var legend = ValidateLegendAnswer(state, request, answer.Answer);
            if (!legend.Success) return ActionResult.Rejected(legend.Error ?? "Invalid legend-rule answer.");
        }
        if (IsOathbreakerReplacementQuestion(request))
        {
            var oathbreaker = ValidateOathbreakerReplacement(state, request, answer.Answer);
            if (!oathbreaker.Success) return ActionResult.Rejected(oathbreaker.Error ?? "Invalid Oathbreaker answer.");
        }
        // CR 903.9b / Oathbreaker 906.10 asked before a resolution moves the card (MagicRules.CommanderMoveQuestions.cs).
        if (IsCommanderMoveQuestion(request) && ValidateCommanderMoveQuestion(state, request, answer.Answer) is { Success: false } commanderMove)
            return ActionResult.Rejected(commanderMove.Error!);
        if (IsGraveyardOrderQuestion(request.AbilityId))
        {
            var order = ValidateGraveyardOrder(state, request, answer.Answer);
            if (!order.Success) return ActionResult.Rejected(order.Error ?? "Invalid graveyard order.");
        }
        if (request.AbilityId == EntryTriggerOrderAbility)
        {
            var order = ValidateEntryTriggerOrder(state, request, answer.Answer);
            if (!order.Success) return ActionResult.Rejected(order.Error ?? "Invalid entry-trigger order.");
        }
        if (IsEntryReturnTargetQuestion(request))
        {
            var target = ValidateEntryReturnTarget(state, request, answer.Answer);
            if (!target.Success) return ActionResult.Rejected(target.Error ?? "Invalid entry-trigger target.");
        }
        if (IsOptionalEntryReturnQuestion(request))
        {
            var optional = ValidateOptionalEntryReturn(state, request, answer.Answer);
            if (!optional.Success) return ActionResult.Rejected(optional.Error ?? "Invalid optional return.");
        }
        if (SacrificeRequest.IsSacrifice(request))
        {
            var sacrifice = SacrificeRequest.Validate(state, request, answer.Answer);
            if (!sacrifice.Success)
                return ActionResult.Rejected(sacrifice.Error ?? "Invalid sacrifice answer.");
        }
        if (DiscardRequest.IsDiscard(request))
        {
            var discard = DiscardRequest.Validate(state, request, answer.Answer);
            if (!discard.Success)
                return ActionResult.Rejected(discard.Error ?? "Invalid discard answer.");
        }
        if (HandPickDiscardRequest.IsPick(request))
        {
            var pick = HandPickDiscardRequest.Validate(state, request, answer.Answer);
            if (!pick.Success)
                return ActionResult.Rejected(pick.Error ?? "Invalid discard choice.");
        }
        if (AsEntersLifePayment.IsQuestion(request))
        {
            var payment = AsEntersLifePayment.Validate(state, request, answer.Answer);
            if (!payment.Success)
                return ActionResult.Rejected(payment.Error ?? "Invalid entry life payment answer.");
        }
        if (AsEntersColorChoice.IsQuestion(request))
        {
            var color = AsEntersColorChoice.Validate(state, request, answer.Answer);
            if (!color.Success)
                return ActionResult.Rejected(color.Error ?? "Invalid entry color choice.");
        }
        if (AsEntersBasicLandTypeChoice.IsQuestion(request))
        {
            var landType = AsEntersBasicLandTypeChoice.Validate(state, request, answer.Answer);
            if (!landType.Success)
                return ActionResult.Rejected(landType.Error ?? "Invalid entry basic land type choice.");
        }
        if (SyphonMindEffect.IsQuestion(request))
        {
            var syphon = SyphonMindEffect.Validate(state, request, answer.Answer);
            if (!syphon.Success)
                return ActionResult.Rejected(syphon.Error ?? "Invalid discard choice.");
        }
        if (Soulbond.IsQuestion(request))
        {
            var pairing = Soulbond.Validate(state, request, answer.Answer);
            if (!pairing.Success)
                return ActionResult.Rejected(pairing.Error ?? "Invalid soulbond pairing choice.");
        }
        if (OptionalUntapChoice.IsQuestion(request))
        {
            var untapChoice = OptionalUntapChoice.Validate(state, request, answer.Answer);
            if (!untapChoice.Success)
                return ActionResult.Rejected(untapChoice.Error ?? "Invalid untap choice.");
        }
        if (TimeVaultSkip.IsQuestion(request))
        {
            var vaultSkip = TimeVaultSkip.Validate(state, request, answer.Answer);
            if (!vaultSkip.Success)
                return ActionResult.Rejected(vaultSkip.Error ?? "Invalid turn-skip choice.");
        }
        if (AsEntersCreatureTypeChoice.IsQuestion(request))
        {
            var creatureType = AsEntersCreatureTypeChoice.Validate(state, request, answer.Answer);
            if (!creatureType.Success)
                return ActionResult.Rejected(creatureType.Error ?? "Invalid entry creature type choice.");
        }
        if (PrimalClayForms.IsQuestion(request))
        {
            var clayForm = PrimalClayForms.Validate(state, request, answer.Answer);
            if (!clayForm.Success)
                return ActionResult.Rejected(clayForm.Error ?? "Invalid Primal Clay form choice.");
        }
        if (Devour.IsQuestion(request))
        {
            var devour = Devour.Validate(state, request, answer.Answer);
            if (!devour.Success)
                return ActionResult.Rejected(devour.Error ?? "Invalid devour choice.");
        }
        if (EntryCounterChoice.IsQuestion(request))
        {
            var counterChoice = EntryCounterChoice.Validate(state, request, answer.Answer);
            if (!counterChoice.Success)
                return ActionResult.Rejected(counterChoice.Error ?? "Invalid entry counter choice.");
        }
        if (AsEntersReveal.IsQuestion(request))
        {
            var reveal = AsEntersReveal.Validate(state, request, answer.Answer);
            if (!reveal.Success)
                return ActionResult.Rejected(reveal.Error ?? "Invalid entry reveal answer.");
        }
        if (OptionalLandRequest.IsLand(request))
        {
            var land = OptionalLandRequest.Validate(state, request, answer.Answer);
            if (!land.Success)
                return ActionResult.Rejected(land.Error ?? "Invalid optional land answer.");
        }
        if (IsBeaconQuestion(request))
        {
            var beacon = ValidateBeaconAnswer(state, request, answer.Answer);
            if (!beacon.Success) return ActionResult.Rejected(beacon.Error ?? "Invalid Command Beacon answer.");
        }
        if (IsCounterDestinationChoice(request.AbilityId))
        {
            var replacement = ValidateCounterDestinationAnswer(state, request, answer.Answer);
            if (!replacement.Success) return ActionResult.Rejected(replacement.Error ?? "Invalid counterspell destination answer.");
        }
        if (IsCounterUntapQuestion(request.AbilityId))
        {
            var untap = ValidateCounterUntapAnswer(state, request, answer.Answer);
            if (!untap.Success) return ActionResult.Rejected(untap.Error ?? "Invalid land untap answer.");
        }
        if (IsCommanderBattlefieldReplacement(request))
        {
            var replacement = ValidateCommanderBattlefieldReplacement(state, request, answer.Answer);
            if (!replacement.Success)
                return ActionResult.Rejected(replacement.Error ?? "Invalid Commander destination replacement answer.");
        }
        if (IsCommanderTurnDrawReplacement(request))
        {
            var replacement = ValidateCommanderTurnDraw(state, request, answer.Answer);
            if (!replacement.Success)
                return ActionResult.Rejected(replacement.Error ?? "Invalid Commander turn-draw replacement answer.");
        }
        if (IsDredgeTurnDraw(request))
        {
            var dredge = ValidateDredgeTurnDraw(state, request, answer.Answer);
            if (!dredge.Success)
                return ActionResult.Rejected(dredge.Error ?? "Invalid dredge answer.");
        }
        if (IsDredgeDraw(request))
        {
            var dredge = ValidateDredgeDraw(state, request, answer.Answer);
            if (!dredge.Success)
                return ActionResult.Rejected(dredge.Error ?? "Invalid dredge answer.");
        }
        if (IsArcaneDenialChoice(request))
        {
            var arcane = ValidateArcaneDenialChoice(state, request, answer.Answer);
            if (!arcane.Success)
                return ActionResult.Rejected(arcane.Error ?? "Invalid Arcane Denial answer.");
        }
        if (AnyPlayerMayPay.IsChoice(request))
        {
            var anyPay = ValidateAnyPlayerPay(state, request, answer.Answer);
            if (!anyPay.Success)
                return ActionResult.Rejected(anyPay.Error ?? "Invalid payment answer.");
        }
        if (IsOptionalTriggerDrawChoice(request.AbilityId))
        {
            var draw = ValidateOptionalTriggerDrawChoice(state, request, answer.Answer);
            if (!draw.Success) return ActionResult.Rejected(draw.Error!);
        }
        if (IsCommanderDrawReplacement(request))
        {
            var replacement = ValidateCommanderDrawReplacement(state, request, answer.Answer);
            if (!replacement.Success)
                return ActionResult.Rejected(replacement.Error ?? "Invalid Commander draw replacement answer.");
        }
        if (HandLibraryTopRequest.IsChoice(request))
        {
            var placement = HandLibraryTopRequest.Validate(state, request, answer.Answer,
                Commander is null ? null : Commander.IsDesignatedCommander, card => _commanderReturnMoves.GetValueOrDefault(card), IncarnationOf);
            if (!placement.Success)
                return ActionResult.Rejected(placement.Error ?? "Invalid hand-to-library answer.");
        }
        if (LibraryPickBottomRequest.IsPick(request))
        {
            var pick = LibraryPickBottomRequest.Validate(state, request, answer.Answer);
            if (!pick.Success)
                return ActionResult.Rejected(pick.Error ?? "Invalid library choice answer.");
        }
        if (UnityLibraryChoice.IsQuestion(request))
        {
            var pick = ValidateUnityAnswer(state, request, answer.Answer);
            if (!pick.Success) return ActionResult.Rejected(pick.Error ?? "Invalid Unity library answer.");
        }
        if (CreatureTypeDrawRequest.IsChoice(request))
        {
            var choice = CreatureTypeDrawRequest.Validate(state, request, answer.Answer);
            if (!choice.Success)
                return ActionResult.Rejected(choice.Error ?? "Invalid creature-type draw answer.");
        }
        if (ChosenTypeTopCardRequest.IsLook(request))
        {
            var look = ChosenTypeTopCardRequest.Validate(state, request, answer.Answer);
            if (!look.Success)
                return ActionResult.Rejected(look.Error ?? "Invalid chosen-type upkeep answer.");
        }
        if (AsEntersCopy.IsChoice(request))
        {
            var copy = AsEntersCopy.Validate(state, request, answer.Answer);
            if (!copy.Success)
                return ActionResult.Rejected(copy.Error ?? "Invalid copy entry answer.");
        }
        if (ChosenTypeEntry.IsChoice(request))
        {
            var choice = ChosenTypeEntry.Validate(state, request, answer.Answer);
            if (!choice.Success)
                return ActionResult.Rejected(choice.Error ?? "Invalid creature-type entry answer.");
        }
        if (IsIdealSearchChoice(request.AbilityId))
        {
            var search = ValidateIdealSearchAnswer(state, request, answer.Answer);
            if (!search.Success) return ActionResult.Rejected(search.Error ?? "Invalid Enduring Ideal search answer.");
        }
        if (IsAnimateDeadWarpChoice(request.AbilityId))
        {
            var choice = ValidateAnimateDeadWarpAnswer(state, request, answer.Answer);
            if (!choice.Success)
                return ActionResult.Rejected(choice.Error ?? "Invalid revealed-card entry answer.");
        }
        if (ChosenTypeWarpEntry.IsChoice(request))
        {
            var choice = ChosenTypeWarpEntry.Validate(state, request, answer.Answer);
            if (!choice.Success)
                return ActionResult.Rejected(choice.Error ?? "Invalid revealed-card entry answer.");
        }
        if (IsArtifactEntryQuestion(request.AbilityId))
        {
            var choice = ValidateArtifactEntryChoice(state, request, answer.Answer);
            if (!choice.Success)
                return ActionResult.Rejected(choice.Error ?? "Invalid artifact entry answer.");
        }
        if (IsBlackViseEntry(request) && !ValidateBlackViseEntry(state, request, answer.Answer).Success)
            return ActionResult.Rejected("That Black Vise entry choice is no longer available.");
        if (BlackViseWarpEntry.IsChoice(request) && !ValidateBlackViseWarpEntry(state, request, answer.Answer).Success)
            return ActionResult.Rejected("That revealed Black Vise entry choice is no longer available.");
        if (AuraWarpEntry.IsChoice(request.AbilityId) && !ValidateAuraWarpEntry(state, request, answer.Answer).Success)
            return ActionResult.Rejected("That revealed Aura attachment choice is no longer available.");
        if (IsJourneyEntry(request.AbilityId) && !ValidateJourneyEntry(state, request, answer.Answer).Success)
            return ActionResult.Rejected("That Otherworldly Journey entry choice is no longer available.");
        if (IsTawnosChoice(request.AbilityId) && !ValidateTawnosChoice(state, request, answer.Answer).Success)
            return ActionResult.Rejected("That Tawnos Endures choice is no longer available.");
        if (SelfMillTwoRequest.IsMill(request))
        {
            var mill = SelfMillTwoRequest.Validate(state, request, answer.Answer);
            if (!mill.Success)
                return ActionResult.Rejected(mill.Error ?? "Invalid mill order answer.");
        }
        if (RelicGraveyardChoice.IsChoice(request.AbilityId) && !TrySelectRelicGraveyardCard(state, request, answer.Answer, out _, out _))
            return ActionResult.Rejected("The resolving Relic graveyard choice is no longer available.");
        if (TargetPlayerMillRequest.IsMill(request))
        {
            var mill = TargetPlayerMillRequest.Validate(state, request, answer.Answer);
            if (!mill.Success)
                return ActionResult.Rejected(mill.Error ?? "Invalid target-player mill order answer.");
        }
        if (SurveilOneRequest.IsSurveil(request))
        {
            var surveil = SurveilOneRequest.Validate(state, request, answer.Answer);
            if (!surveil.Success)
                return ActionResult.Rejected(surveil.Error ?? "Invalid surveil answer.");
        }
        if (EntryRummageRequest.IsChoice(request.AbilityId, request.Prompt))
        {
            var rummage = EntryRummageRequest.Validate(state, request, answer.Answer);
            if (!rummage.Success) return ActionResult.Rejected(rummage.Error ?? "Invalid optional discard answer.");
        }
        if (ExploreChoice.IsChoice(request.AbilityId, request.Prompt))
        {
            var explore = ExploreChoice.Validate(state, request, answer.Answer);
            if (!explore.Success)
                return ActionResult.Rejected(explore.Error ?? "Invalid Explore answer.");
        }
        if (ScryOneRequest.IsScry(request))
        {
            var scry = ScryOneRequest.Validate(state, request, answer.Answer);
            if (!scry.Success)
                return ActionResult.Rejected(scry.Error ?? "Invalid scry answer.");
        }
        if (ScryTwoRequest.IsScry(request))
        {
            var scry = ScryTwoRequest.Validate(state, request, answer.Answer);
            if (!scry.Success)
                return ActionResult.Rejected(scry.Error ?? "Invalid scry answer.");
        }
        if (OptionalTriggerChoice.IsChoice(request))
        {
            var optional = OptionalTriggerChoice.Validate(state, request, answer.Answer);
            if (!optional.Success)
                return ActionResult.Rejected(optional.Error ?? "Invalid optional trigger answer.");
        }
        if (ResolutionChoice.IsChoice(request))
        {
            var choice = ResolutionChoice.Validate(state, request, answer.Answer);
            if (!choice.Success)
                return ActionResult.Rejected(choice.Error ?? "Invalid answer.");
        }
        if (ProliferateChoice.IsChoice(request))
        {
            var proliferate = ProliferateChoice.Validate(state, request, answer.Answer);
            if (!proliferate.Success)
                return ActionResult.Rejected(proliferate.Error ?? "Invalid proliferate answer.");
        }
        if (SurveilChoice.IsChoice(request))
        {
            var surveil = SurveilChoice.Validate(state, request, answer.Answer);
            if (!surveil.Success)
                return ActionResult.Rejected(surveil.Error ?? "Invalid surveil answer.");
        }
        if (EntryLandReturnChoice.IsChoice(request))
        {
            var landReturn = EntryLandReturnChoice.Validate(state, request, answer.Answer);
            if (!landReturn.Success)
                return ActionResult.Rejected(landReturn.Error ?? "Invalid land-return answer.");
        }
        if (EntryScryRequest.IsScry(request))
        {
            var scry = EntryScryRequest.Validate(state, request, answer.Answer);
            if (!scry.Success)
                return ActionResult.Rejected(scry.Error ?? "Invalid entry-scry answer.");
        }
        if (EntryLibrarySearchRequest.IsQuestion(request))
        {
            var search = ValidateEntryLibrarySearch(state, request, answer.Answer);
            if (!search.Success)
                return ActionResult.Rejected(search.Error ?? "Invalid entry-library-search answer.");
        }
        if (request.AbilityId == "magic.opening:bottom")
        {
            var option = request.Options.Single(option => option.Id == answer.Answer.SelectedOptionIds[0]);
            if (!OpeningInProgress(state) || option.Card is not { } id || state.Cards.TryGet(id) is not { } card
                || card.Owner != answeringPlayer || card.Zone != ZoneId.Of(ZoneKind.Hand, answeringPlayer)
                || OpeningValue(state, answeringPlayer, "bottom") <= 0)
                return ActionResult.Rejected("That opening-hand card is no longer available.");
        }

        if (request.AbilityId == DivisionAbility)
            return ValidateDivisionAnswer(state, request, answer.Answer);

        using var spend = SpendScope(state, request.Id);
        if (TryGetPaymentCost(state, request.Id, out var payer, out var cost)
            && answer.Answer.SelectedOptionIds[0] != DecisionOptions.Decline
            // The automatic payment of a cast confirmed in the X question is judged by its sources (AskX.cs).
            && !(answer.Answer.SelectedOptionIds[0] == DecisionOptions.AutoPay && OffersAutoPay(request)
                && _unpaidSpells.TryGetValue(request.Id, out var autoPaid) && AutoPaySources(state, autoPaid) is not null)
            // A hybrid optional payment is paid by any split of its symbols (OptionalPaymentEffect.PayableCosts).
            && !(OptionalPaymentEffect.IsQuestion(request.AbilityId) && TryGetOptionalPayment(state, request, out var hybridEntry, out var hybridPayment)
                    ? hybridPayment.PaidWith(state, payer, hybridEntry.SourceCard, answer.Answer.SelectedOptionIds[0]) is not null
                    : MagicMana.OffersPayment(state, payer, cost, answer.Answer.SelectedOptionIds[0])))
            return ActionResult.Rejected("That mana payment is no longer available.");

        return ActionResult.AcceptedResult;
    }

    private ActionResult ValidateCombatDamage(MatchState state, AssignCombatDamageAction action)
    {
        if (state.PhaseContext is not MagicCombatContext dmgPhase)
            return ActionResult.Rejected("Combat damage only happens in combat.");
        if (dmgPhase.Current != CombatStep.AssignDamage)
            return ActionResult.Rejected("It is not the combat damage step.");
        if (state.Stack.Count > 0 || state.PendingDecisions.Count > 0)
            return ActionResult.Rejected("Resolve the stack and pending decisions before assigning combat damage.");
        if (action.BlockerRecipients is not null) return ValidateBlockerDamage(state, dmgPhase, action);
        if (action.BlockerAssignmentTime is not null) return ActionResult.Rejected("An attacking source cannot use a blocking damage offer.");

        if (!dmgPhase.AttackingPlayer.IsValid)
            return ActionResult.Rejected("No player is attacking in this combat.");

        if (state.Cards.TryGet(action.Attacker) is not { } attacker)
            return ActionResult.Rejected($"Unknown attacker {action.Attacker}.");
        if (!attacker.IsAttacking || !dmgPhase.OnAttackingSide(attacker.Controller))
            return ActionResult.Rejected($"{action.Attacker} is not an attacking creature for this combat.");

        if (dmgPhase.UsesStrikeDamage && dmgPhase.StrikeAssignments.Any(assignment => assignment.Attacker == attacker.Id))
            return ActionResult.Rejected("This attacker's damage assignment for the current step is already recorded.");
        var defendingChoice = DefenderChoosesAttackerDamage(state, dmgPhase, attacker);
        // CR 702.22j / 802.2a: the defending player that attacker attacks divides its damage.
        var chooser = defendingChoice ? dmgPhase.DefenderOf(attacker.Id) : dmgPhase.AttackingPlayer;
        var turn = NextDamageAssignmentTurn(state, dmgPhase);
        if (action.Player != chooser || action.Player != turn.Player || turn.Blocker is not null)
            return ActionResult.Rejected("This player or creature does not have the next combat damage assignment.");
        if (defendingChoice)
        {
            if (action.DefensiveBanding is not { Blockers: not null } binding || binding.AssignmentTime != state.LogicalTime
                || !attacker.BlockedBy.SequenceEqual(binding.Blockers))
                return ActionResult.Rejected("Defensive banding damage must match the current blockers and damage step.");
        }
        else if (action.DefensiveBanding is not null)
            return ActionResult.Rejected("This attacker is not blocked by a creature with current banding.");

        var amounts = ValidateAttackerDamageAmounts(state, dmgPhase, attacker, action.DamageToBlockers, action.DamageToPlayer, action.Defender);
        if (!amounts.Accepted) return amounts;
        if (action.DamageToPlayer > 0 && !IsAsThoughUnblocked(state, dmgPhase, attacker, action.DamageToBlockers, action.DamageToPlayer))
            for (var i = 0; i < attacker.BlockedBy.Count; i++)
                if (action.DamageToBlockers[i] < (defendingChoice
                        ? DefensiveTrampleLethalDamage(state, dmgPhase, attacker.Id, attacker.BlockedBy[i])
                        : TrampleLethalDamage(state, attacker.Id, attacker.BlockedBy[i])))
                    return ActionResult.Rejected("Assign lethal damage to every blocker before assigning excess to a player.");
        return ActionResult.AcceptedResult;
    }

    /// <summary>CR 510.1c: all of the attacker's damage to the player, as though it weren't blocked (UnblockedDamageAssignment).</summary>
    private static bool IsAsThoughUnblocked(MatchState state, MagicCombatContext dmgPhase, CardInstance attacker, IReadOnlyList<int> toBlockers, int toPlayer) =>
        toPlayer > 0 && toBlockers.All(amount => amount == 0) && toPlayer == CombatDamagePower(state, dmgPhase, attacker)
        && UnblockedDamageAssignment.Has(state, attacker);

    private static ActionResult ValidateAttackerDamageAmounts(MatchState state, MagicCombatContext dmgPhase, CardInstance attacker,
        IReadOnlyList<int> toBlockers, int toPlayer, PlayerId defender)
    {
        var expected = attacker.BlockedBy.Count;
        if (toBlockers is null || toBlockers.Count != expected)
            return ActionResult.Rejected($"Assign damage to {expected} blocker(s), got {toBlockers?.Count ?? 0}.");
        if (toPlayer < 0 || toBlockers.Any(d => d < 0))
            return ActionResult.Rejected("Damage values must not be negative.");

        // CR 510.1a: nonpositive power contributes no damage, not a negative assignment.
        var power = CombatDamagePower(state, dmgPhase, attacker);
        // CR 800.4e: an unblocked attacker assigns no damage to a departed player.
        // The declaration remains bound to its original defender; no other seat inherits it.
        // CR 510.1c / 702.19d: blocked status persists after departure, but Trample can
        // still assign its power to the originally declared living player.
        var expectedDamage = attacker.BlockedBy.Count == 0
            && (attacker.HasBeenBlocked && !SourceHasDamageKeyword(state, attacker.Id, MagicKeywords.Trample)
                    && !UnblockedDamageAssignment.Has(state, attacker)
                || state.Player(dmgPhase.DefenderOf(attacker.Id)).HasLost) ? 0 : power;
        // Untrusted int components can exceed int.MaxValue even when each is nonnegative.
        var assignedDamage = toBlockers.Sum(d => (long)d) + toPlayer;
        if (assignedDamage != expectedDamage)
            return ActionResult.Rejected(
                $"Must assign exactly {expectedDamage} damage, got {assignedDamage}.");

        // CR 510.1c / 702.19b: first validate source, power and destination. The caller
        // checks lethal against one allocation or the combined allocation as appropriate.
        if (toPlayer > 0)
        {
            if (state.Player(dmgPhase.DefenderOf(attacker.Id)).HasLost)
                return ActionResult.Rejected("A departed defender cannot receive combat damage.");
            if (expected > 0 && !SourceHasDamageKeyword(state, attacker.Id, MagicKeywords.Trample)
                && !IsAsThoughUnblocked(state, dmgPhase, attacker, toBlockers, toPlayer))
                return ActionResult.Rejected("Assign lethal damage to every blocker before assigning excess to a player.");

            if (defender.IsValid && defender != dmgPhase.DefenderOf(attacker.Id))
                return ActionResult.Rejected(
                    $"Seat {defender} is not the declared defender.");
        }
        else if (defender.IsValid)
        {
            return ActionResult.Rejected("A defender may only be named when damage is dealt to a player.");
        }

        return ActionResult.AcceptedResult;
    }

    /// <summary>
    /// What the last <see cref="ApplyDecisionAction"/> did, so the engine can refuse a bad answer
    /// before the decision is taken off the pending list.
    /// </summary>
    /// <remarks>
    /// The decision has to survive a refused answer: a search whose chosen card has since left the
    /// library is not an error the player can fix by trying again with a different card id, it is an
    /// error they have to be told about with the question still on the table.
    /// </remarks>
    public DecisionValidation LastDecisionResult { get; private set; } = DecisionValidation.Ok;

    /// <summary>
    /// The payments a player has been asked for and has not yet answered (CR 117.12).
    /// </summary>
    /// <remarks>
    /// <para>
    /// In rules state beside the waiting triggers, and not in the snapshot. Both are derived: a
    /// trigger that fired is re-derived from the board when a snapshot is restored, and an open
    /// payment is re-derived from the card that asked it. Carrying it in the snapshot would mean
    /// carrying a second copy of every card's rule, and the two copies could disagree - the same
    /// reason a trigger is not a snapshot field.
    /// </para>
    /// <para>
    /// The key is the decision id, and the value holds the effect that is waiting. A player who
    /// answers a question nobody is asking any more gets a refusal, not a payment: the question is
    /// gone, so the answer is for a different game.
    /// </para>
    /// </remarks>
    private readonly Dictionary<DecisionId, OpenPayment> _openPayments = new();

    /// <summary>
    /// One open question: what was asked, who was asked, and the effect waiting for the answer.
    /// </summary>
    /// <param name="Payer">Who was asked.</param>
    /// <param name="Amount">
    /// How much, with {X} already resolved. Zero for a question that is not about paying — a modal
    /// "choose one" asks its own question and has no amount.
    /// </param>
    /// <param name="Effect">The effect that happens if the answer is "no".</param>
    /// <param name="Context">The resolution the effect belongs to, needed to resolve it.</param>
    /// <param name="Modal">
    /// The modal effect asking, or null for a payment. Both kinds wait the same way; they differ in
    /// what a correct answer means, and in what runs once it has arrived.
    /// </param>
    /// <remarks>
    /// <b>One table for both kinds of question, because both block the match identically.</b> A
    /// payment question and a modal question both put the stack entry back, both stay visible, and
    /// both have to be answered by one player before the card resolves. Two tables would be two
    /// places to remember the stack-entry rule, and the rule is the part that is easy to get wrong:
    /// forget to take the waiting entry off and the card resolves twice.
    /// </remarks>
    private sealed record OpenPayment(
        PlayerId Payer,
        int Amount,
        UnlessPaymentEffect Effect,
        EffectContext Context,
        long ResolutionId,
        StackEntry Entry,
        IReadOnlyList<IEffect> Remaining,
        ChooseOneEffect? Modal = null);


    // ------------------------------------------------------------------ execution

    public void Execute(MatchState state, GameAction action, IEffectRuntime runtime)
    {
        switch (action)
        {
            case ConcedeAction concede:
                var upkeepOrCharmPaymentWasOpen = state.PendingDecisions.Any(request =>
                    IsColoredUpkeepPayment(request.AbilityId) || IsCharmPayment(request.AbilityId));
                runtime.PlayerLost(concede.Player, "Conceded");
                if (upkeepOrCharmPaymentWasOpen && IsMatchConcluded(state)) _terminalResolutionDeparture = state;
                break;
            case PassPriorityAction pass:
                PassPriority(state, pass, runtime);
                break;
            case PlayCardAction play:
                // Oathbreaker 906.10 asked before a cost moves an Oathbreaker (MagicRules.OathbreakerCostMoves.cs).
                if (HandlesOathbreakerCostMove(state, play, runtime)) break;
                if (AskX.IsAsked(play)) { AskForX(state, play, runtime); break; }
                CastCard(state, play, runtime);
                break;
            case ActivateAbilityAction activate:
                if (HandlesOathbreakerCostMove(state, activate, runtime)) break;
                ActivateAbility(state, activate, runtime);
                break;
            case TakeSpecialAction { PermissionId: MagicPlanechase.RollPermission } roll:
                TakePlanarRoll(state, roll.Player, runtime);
                break;
            case TakeSpecialAction { PermissionId: ChannelPayment } special:
                PayChannelLife(state, special.Player, runtime);
                break;
            case DeclareAttackersAction attack:
                DeclareAttackers(state, attack, runtime);
                break;
            case DeclareBlockersAction block:
                DeclareBlockers(state, block, runtime);
                break;
            case AssignCombatDamageAction damage:
                AssignCombatDamage(state, damage, runtime);
                break;
            case AssignCombatDamageBatchAction batch:
                RecordCombatDamageBatch(state, batch, runtime);
                break;
            case ApplyDecisionAction decision:
                // A failed application is put back on the request's owner by the caller, not thrown:
                // the decision is still pending, and a throw here would leave the match blocked
                // forever on an answer the player can never correct.
                var request = state.FindPendingDecision(decision.Answer.Id) ?? decision.Request;
                // Oathbreaker 906.10 asked between a choice and its move (MagicRules.OathbreakerZoneMoves.cs).
                if (HoldsOathbreakerMove(state, request, decision.Answer, runtime)) break;
                LastDecisionResult = PlanechaseRules.IsQuestion(request)
                    ? ApplyPlanarAnswer(state, request, decision.Answer, runtime)
                    : IsSchemeQuestion(request)
                    ? ApplySchemeAnswer(state, request, decision.Answer, runtime)
                    : UndercityRules.IsQuestion(request)
                    ? ApplyUndercityAnswer(state, request, decision.Answer, runtime)
                    : IsDefenderChoice(request)
                    ? ApplyCombatDefender(state, request, decision.Answer, runtime)
                    : IsBlockerPileDecision(request)
                    ? ApplyBlockerPileAnswer(state, request, decision.Answer, runtime)
                    : request.AbilityId == BlockerPileCapAbility
                    ? ApplyBlockerPileCapAnswer(state, request, decision.Answer, runtime)
                    : request.AbilityId == LegendRuleAbility
                    ? ApplyLegendAnswer(state, request, decision.Answer, runtime)
                    : IsOathbreakerReplacementQuestion(request)
                    ? ApplyOathbreakerReplacement(state, request, decision.Answer, runtime)
                    : IsCommanderMoveQuestion(request)
                    ? ApplyCommanderMoveQuestion(state, request, decision.Answer, runtime)
                    : IsGraveyardOrderQuestion(request.AbilityId)
                    ? ApplyGraveyardOrder(state, request, decision.Answer, runtime)
                    : request.AbilityId == EntryTriggerOrderAbility
                    ? ApplyEntryTriggerOrder(state, request, decision.Answer, runtime)
                    : EntryLibrarySearchRequest.IsQuestion(request)
                    ? ApplyEntryLibrarySearch(state, request, decision.Answer, runtime)
                    : IsIdealSearchChoice(request.AbilityId)
                    ? ApplyIdealSearchAnswer(state, request, decision.Answer, runtime)
                    : IsAnimateDeadWarpChoice(request.AbilityId)
                    ? ApplyAnimateDeadWarpAnswer(state, request, decision.Answer, runtime)
                    : ExploreChoice.IsChoice(request.AbilityId, request.Prompt)
                    ? ApplyExplore(state, request, decision.Answer, runtime)
                    : EntryRummageRequest.IsChoice(request.AbilityId, request.Prompt)
                    ? ApplyEntryRummage(state, request, decision.Answer, runtime)
                    : IsBalanceChoice(request.AbilityId)
                    ? ApplyBalanceChoice(state, request, decision.Answer, runtime)
                    : IsEachOpponentDiscardQuestion(request.AbilityId)
                    ? ApplyEachOpponentDiscard(state, request, decision.Answer, runtime)
                    : IsEntryReturnTargetQuestion(request)
                    ? ApplyEntryReturnTarget(state, request, decision.Answer, runtime)
                    : IsOptionalEntryReturnQuestion(request)
                    ? ApplyOptionalEntryReturn(state, request, decision.Answer, runtime)
                    : IsTwiddleQuestion(request.AbilityId)
                    ? ApplyTwiddleChoice(state, request, decision.Answer, runtime)
                    : AskCostCards.IsQuestion(request)
                    ? ApplyCostCardAnswer(state, request, decision.Answer, runtime)
                    : AskTargets.IsQuestion(request)
                    ? ApplyAskedTarget(state, request, decision.Answer, runtime)
                    : AskX.IsQuestion(request)
                    ? ApplyAskXAnswer(state, request, decision.Answer, runtime)
                    : ApplyOpeningAnswer(state,request,decision.Answer,runtime)
                    ? DecisionValidation.Ok
                    : ApplyCommanderReturn(state,request,decision.Answer,runtime,out var commanderReturnResult)
                    ? commanderReturnResult
                    : RelicGraveyardChoice.IsChoice(request.AbilityId)
                    ? ApplyRelicGraveyardChoice(state, request, decision.Answer, runtime)
                    : EntryLandReturnChoice.IsChoice(request)
                    ? ApplyEntryLandReturn(state, request, decision.Answer, runtime)
                    : OptionalTriggerChoice.IsChoice(request)
                    ? ApplyOptionalTrigger(state, request, decision.Answer, runtime)
                    : SurveilChoice.IsChoice(request)
                    ? ApplySurveil(state, request, decision.Answer, runtime)
                    : ProliferateChoice.IsChoice(request)
                    ? ApplyProliferate(state, request, decision.Answer, runtime)
                    : ResolutionChoice.IsChoice(request)
                    ? ApplyResolutionChoice(state, request, decision.Answer, runtime)
                    : IsArtifactEntryQuestion(request.AbilityId)
                    ? ApplyArtifactEntryChoice(state, request, decision.Answer, runtime)
                    : IsBlackViseEntry(request)
                    ? ApplyBlackViseEntry(state, request, decision.Answer, runtime)
                    : BlackViseWarpEntry.IsChoice(request)
                    ? ApplyBlackViseWarpEntry(state, request, decision.Answer, runtime)
                    : AuraWarpEntry.IsChoice(request.AbilityId)
                    ? ApplyAuraWarpEntry(state, request, decision.Answer, runtime)
                    : IsJourneyEntry(request.AbilityId)
                    ? ApplyJourneyEntry(state, request, decision.Answer, runtime)
                    : IsTawnosChoice(request.AbilityId)
                    ? ApplyTawnosChoice(state, request, decision.Answer, runtime)
                    : UnityLibraryChoice.IsQuestion(request)
                    ? ApplyUnityAnswer(state, request, decision.Answer, runtime)
                    : IsBeaconQuestion(request)
                    ? ApplyBeaconAnswer(state, request, decision.Answer, runtime)
                    : IsCounterDestinationChoice(request.AbilityId)
                    ? ApplyCounterDestinationAnswer(state, request, decision.Answer, runtime)
                    : IsCounterUntapQuestion(request.AbilityId)
                    ? ApplyCounterUntapAnswer(state, request, decision.Answer, runtime)
                    : IsCommanderBattlefieldReplacement(request)
                    ? ApplyCommanderBattlefieldReplacement(state, request, decision.Answer, runtime)
                    : IsCommanderTurnDrawReplacement(request)
                    ? ApplyCommanderTurnDraw(state, request, decision.Answer, runtime)
                    : IsDredgeTurnDraw(request)
                    ? ApplyDredgeTurnDraw(state, request, decision.Answer, runtime)
                    : IslandSanctuaryStatics.IsSkipChoice(request)
                    ? ApplyIslandSanctuarySkip(state, request, decision.Answer, runtime)
                    : LibraryOfLengStatics.IsChoice(request)
                    ? ApplyLibraryOfLengChoice(state, request, decision.Answer, runtime)
                    : EachPlayerDiscard.IsChoice(request)
                    ? ApplyEachPlayerDiscard(state, request, decision.Answer, runtime)
                    : DeemInferior.IsChoice(request)
                    ? ApplyDeemInferior(state, request, decision.Answer, runtime)
                    : TopOrBottomLibrary.IsChoice(request)
                    ? ApplyOwnerTopOrBottom(state, request, decision.Answer, runtime)
                    : TormentOfHailfire.IsChoice(request)
                    ? ApplyTormentOfHailfire(state, request, decision.Answer, runtime)
                    : SylvanLibrary.IsChoice(request)
                    ? ApplySylvanLibrary(state, request, decision.Answer, runtime)
                    : ExpressiveIteration.IsChoice(request)
                    ? ApplyExpressiveIteration(state, request, decision.Answer, runtime)
                    : TellingTime.IsChoice(request)
                    ? ApplyTellingTime(state, request, decision.Answer, runtime)
                    : Drakuseth.IsChoice(request)
                    ? ApplyDrakuseth(state, request, decision.Answer, runtime)
                    : Exhume.IsChoice(request)
                    ? ApplyExhume(state, request, decision.Answer, runtime)
                    : Wildfire.IsChoice(request)
                    ? ApplyWildfire(state, request, decision.Answer, runtime)
                    : Slaughter.IsChoice(request)
                    ? ApplySlaughterTheStrong(state, request, decision.Answer, runtime)
                    : PlaguecrafterProcess.IsChoice(request)
                    ? ApplyPlaguecrafter(state, request, decision.Answer, runtime)
                    : VeteranExplorerProcess.IsChoice(request)
                    ? ApplyVeteranExplorer(state, request, decision.Answer, runtime)
                    : FieldOfRuinProcess.IsChoice(request)
                    ? ApplyFieldOfRuin(state, request, decision.Answer, runtime)
                    : DiminishingReturnsProcess.IsChoice(request)
                    ? ApplyDiminishingReturns(state, request, decision.Answer, runtime)
                    : SunforgerProcess.IsChoice(request)
                    ? ApplySunforger(state, request, decision.Answer, runtime)
                    : GiftsProcess.IsChoice(request)
                    ? ApplyGiftsUngiven(state, request, decision.Answer, runtime)
                    : OathProcess.IsChoice(request)
                    ? ApplyOathOfDruids(state, request, decision.Answer, runtime)
                    : SunderingTitanProcess.IsChoice(request)
                    ? ApplySunderingTitan(state, request, decision.Answer, runtime)
                    : CataclysmicGearhulkProcess.IsChoice(request)
                    ? ApplyCataclysmicGearhulk(state, request, decision.Answer, runtime)
                    : Wumpus.IsChoice(request)
                    ? ApplyHuntedWumpus(state, request, decision.Answer, runtime)
                    : BandTogetherProcess.IsChoice(request)
                    ? ApplyBandTogether(state, request, decision.Answer, runtime)
                    : CullingRitual.IsChoice(request)
                    ? ApplyCullingRitual(state, request, decision.Answer, runtime)
                    : Browbeat.IsChoice(request)
                    ? ApplyBrowbeat(state, request, decision.Answer, runtime)
                    : ChainLightning.IsChoice(request)
                    ? ApplyChainLightning(state, request, decision.Answer, runtime)
                    : HordesProcess.IsChoice(request)
                    ? ApplyDemonicHordes(state, request, decision.Answer, runtime)
                    : TapSelfUnlessPayLifeProcess.IsChoice(request)
                    ? ApplyTapSelfUnlessPayLife(state, request, decision.Answer, runtime)
                    : CometProcess.IsChoice(request)
                    ? ApplyCometStorm(state, request, decision.Answer, runtime)
                    : DividedXProcess.IsChoice(request)
                    ? ApplyDividedX(state, request, decision.Answer, runtime)
                    : Juxtapose.IsChoice(request)
                    ? ApplyJuxtapose(state, request, decision.Answer, runtime)
                    : WheelOfMisfortune.IsChoice(request)
                    ? ApplyWheelOfMisfortune(state, request, decision.Answer, runtime)
                    : WildRicochet.IsChoice(request)
                    ? ApplyWildRicochet(state, request, decision.Answer, runtime)
                    : CopyTargets.IsChoice(request)
                    ? ApplyCopyTargets(state, request, decision.Answer, runtime)
                    : Doomsday.IsChoice(request)
                    ? ApplyDoomsday(state, request, decision.Answer, runtime)
                    : HeirloomRevealEffect.IsChoice(request)
                    ? ApplyHeirloomReveal(state, request, decision.Answer, runtime)
                    : IsDredgeDraw(request)
                    ? ApplyDredgeDraw(state, request, decision.Answer, runtime)
                    : Abundance.IsChoice(request)
                    ? ApplyAbundance(state, request, decision.Answer, runtime)
                    : IsArcaneDenialChoice(request)
                    ? ApplyArcaneDenialChoice(state, request, decision.Answer, runtime)
                    : AnyPlayerMayPay.IsChoice(request)
                    ? ApplyAnyPlayerPay(state, request, decision.Answer, runtime)
                    : IsOptionalTriggerDrawChoice(request.AbilityId)
                    ? ApplyOptionalTriggerDrawChoice(state, request, decision.Answer, runtime)
                    : IsCommanderDrawReplacement(request)
                    ? ApplyCommanderDrawReplacement(state, request, decision.Answer, runtime)
                    : HandLibraryTopRequest.IsChoice(request)
                    ? HandLibraryTopRequest.Apply(state, request, decision.Answer, runtime,
                        Commander is null ? null : Commander.IsDesignatedCommander, card => _commanderReturnMoves.GetValueOrDefault(card), IncarnationOf)
                    : PromiseOfLoyaltyEffect.IsChoice(request)
                    ? ApplyPromiseOfLoyaltyChoice(state, request, decision.Answer, runtime)
                    : TragicArroganceEffect.IsChoice(request)
                    ? ApplyTragicArroganceChoice(state, request, decision.Answer, runtime)
                    : EventControllerMayDrawEffect.IsChoice(request)
                    ? ApplyEventControllerMayDraw(state, request, decision.Answer, runtime)
                    : DefendingPlayerMayDrawEffect.IsChoice(request)
                    ? ApplyDefendingPlayerMayDraw(state, request, decision.Answer, runtime)
                    : EventControllerMayCreateTokenEffect.IsChoice(request)
                    ? ApplyEventControllerMayCreateToken(state, request, decision.Answer, runtime)
                    : ApplyDivision(state, request, decision.Answer, runtime)
                        ? DecisionValidation.Ok
                    : ApplyPayment(state, request, decision.Answer, runtime)
                        ? DecisionValidation.Ok
                        : _pool.ApplyDecision(state, request, decision.Answer, runtime);
                if (LastDecisionResult.Success && DiscardRequest.IsDiscard(request))
                {
                    CompleteDiscardResolution(state, request, decision.Answer, runtime);
                    // Library of Leng: the discarded cards may go on top of the library instead.
                    OfferLibraryOfLengPutBack(state, request, decision.Answer, runtime);
                }
                if (LastDecisionResult.Success && HandPickDiscardRequest.IsPick(request))
                    CompleteHandPickDiscardResolution(state, request, runtime);
                if (LastDecisionResult.Success && HandLibraryTopRequest.IsChoice(request))
                    CompleteHandLibraryTopResolution(state, request, runtime);
                if (LastDecisionResult.Success && OptionalLandRequest.IsLand(request))
                    CompleteOptionalLandResolution(state, request, decision.Answer, runtime);
                if (LastDecisionResult.Success && ScryOneRequest.IsScry(request))
                    ResumeScryOneDrawResolution(state, request, runtime);
                if (LastDecisionResult.Success && ScryTwoRequest.IsScry(request))
                    ResumeScryTwoDrawResolution(state, request, runtime);
                if (LastDecisionResult.Success && EntryScryRequest.IsScry(request))
                    CompleteEntryScryResolution(state, request, runtime);
                if (LastDecisionResult.Success && LibraryPickBottomRequest.IsPick(request))
                    CompleteLibraryPickBottomResolution(state, request, runtime);
                if (LastDecisionResult.Success && TimeVaultSkip.IsQuestion(request))
                {
                    // The answered question is still pending until the engine takes it off;
                    // the resumed beginning must not mistake it for a fresh choice.
                    state.RemovePendingDecision(request.Id);
                    BeginNextTurn(state, runtime);
                }
                if (LastDecisionResult.Success && CreatureTypeDrawRequest.IsChoice(request))
                    CompleteCreatureTypeDrawResolution(state, request, decision.Answer, runtime);
                if (LastDecisionResult.Success && ChosenTypeTopCardRequest.IsLook(request))
                    CompleteChosenTypeTopCardResolution(state, request, runtime);
                if (LastDecisionResult.Success && ChosenTypeEntry.IsChoice(request))
                    CompleteChosenTypeEntryResolution(state, request, runtime);
                if (LastDecisionResult.Success && AsEntersCopy.IsChoice(request))
                    CompleteAsEntersCopyResolution(state, request, runtime);
                if (LastDecisionResult.Success && ChosenTypeWarpEntry.IsChoice(request))
                    CompleteChosenTypeWarpEntryResolution(state, request, runtime);
                if (LastDecisionResult.Success && SelfMillTwoRequest.IsMill(request))
                    ResumeSelfMillTwoDrawResolution(state, request, runtime);
                if (LastDecisionResult.Success && TargetPlayerMillRequest.IsMill(request))
                    CompleteTargetPlayerMillResolution(state, request, runtime);
                if (LastDecisionResult.Success && SurveilOneRequest.IsSurveil(request))
                    ResumeSurveilOneResolution(state, request, runtime);
                break;
        }

        RefreshPaymentOptions(state);
        AdvanceOpeningHands(state, runtime);
        BeginPlanechaseWhenReady(state, runtime);
        CollectEventTriggers(state, runtime);
    }

    private void RefreshPaymentOptions(MatchState state)
    {
        // Preserve decision identity and ordering: the same question acquires new legal combinations.
        var requests = state.PendingDecisions.ToArray();
        var changed = false;
        for (var index = 0; index < requests.Length; index++)
        {
            var request = requests[index];
            using var spend = SpendScope(state, request.Id);
            if (!TryGetPaymentCost(state, request.Id, out var payer, out var cost))
                continue;

            var options = IsEntryLandPaymentQuestion(request.AbilityId) ? EntryLandPaymentEffect.Options(state, payer)
                : SpellbombDrawPaymentEffect.IsQuestion(request.AbilityId) ? SpellbombDrawPaymentEffect.Options(state, payer)
                : OptionalPaymentEffect.IsQuestion(request.AbilityId) && TryGetOptionalPayment(state, request, out var optionalEntry, out var optional)
                    ? optional.Options(state, payer, optionalEntry.SourceCard)
                : IsCharmPayment(request.AbilityId) ? CharmPaymentOptions(state, payer)
                : MagicPayment.Options(MagicMana.PaymentOptions(state, payer, cost));
            // The automatic payment of a cast confirmed in the X question stays offered (AskX.cs).
            if (request.Options.FirstOrDefault(option => option.Id == DecisionOptions.AutoPay) is { } autoPay)
                options = [autoPay, .. options];
            if (request.Options.SequenceEqual(options))
                continue;

            requests[index] = new DecisionRequest(request.Id, request.Player, request.Kind,
                request.Prompt, options, request.MinSelections, request.MaxSelections, request.AbilityId)
            {
                RequiresOrdering = request.RequiresOrdering,
                MoveToZone = request.MoveToZone,
                TapOnArrival = request.TapOnArrival,
            };
            changed = true;
        }
        if (changed)
            state.ReplacePendingDecisions(requests);
    }

    /// <summary>
    /// Executes legacy own-turn records; registered delayed abilities use trigger collection instead.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Preserve historical untyped records without certifying new card programs through them.
    /// CR603.7 delayed abilities must be collected, ordered and placed before priority, even if
    /// their spell source left the stack. The typed next-global-upkeep path is deliberately excluded.
    /// </para>
    /// </remarks>
    private void FireDelayedEffects(MatchState state, IEffectRuntime runtime, string phase)
    {
        if (phase == nameof(MagicPhase.Upkeep)) FireArcaneDenialDelayed(state, runtime);
        foreach (var player in state.Players.ToList())
        {
            var due = player.Delayed
                .Where(e => !DelayedUpkeepDraw.IsTagged(e) && !IsBerserkDelay(e) && !IsJourneyDelay(e) && string.Equals(e.Step, phase, StringComparison.Ordinal)
                    && (e.OnTurnNumber is null || e.OnTurnNumber == state.TurnNumber)
                    && state.IsActivePlayer(player.Id))
                .ToList();

            foreach (var effect in due)
            {
                player.Delayed.Remove(effect);

                if (string.Equals(effect.Kind, "draw", StringComparison.Ordinal) && effect.Amount > 0)
                {
                    runtime.DrawCard(player.Id, effect.Amount);
                    runtime.Log($"{player.DisplayName} draws {effect.Amount} ({effect.Detail}).");
                }
            }
        }
    }

    /// <summary>
    /// Removes legacy step entries outside their modeled placement window.
    /// </summary>
    /// <remarks>
    /// CR 502.4 / 603.3: untap has no priority window. Its collected triggers must survive into
    /// upkeep, where the supported automatic path combines them with new upkeep triggers before
    /// priority. Preserve only entries that path can place; unsupported families keep their legacy
    /// expiry rather than vetoing an otherwise supported upkeep batch.
    /// </remarks>
    private void ForgetStaleTriggers(MatchState state, IEffectRuntime runtime, string phase)
    {
        var stale = _waitingTriggers
            .Where(pending => pending.Ability.Step.Length > 0 && pending.Ability.Step != phase
                && !(pending.Ability.Step == nameof(MagicPhase.Untap) && phase == nameof(MagicPhase.Upkeep)
                    && IsSupportedAutomaticTrigger(state, pending)))
            .ToList();

        foreach (var pending in stale)
        {
            _waitingTriggers.Remove(pending);
            runtime.Log($"{pending.Controller}'s trigger for {pending.Ability.Step} has passed.");
        }
    }

    /// <summary>
    /// Collects the triggers the events of one action caused (CR 603.6).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Destruction is an event, not a step, and the core is what destroys permanents: it moves the
    /// card and knows nothing about what a card says. So the core emits
    /// <see cref="PermanentDestroyedEvent"/> and the rules module - which does know what a card says -
    /// collects the triggers here. Joining the two through an event rather than a call is what keeps
    /// the core free of card knowledge.
    /// </para>
    /// <para>
    /// Read from the event log rather than from a flag the core sets, so a destruction that happened
    /// while the rules module was not looking is still seen, and so a rollback restores the same
    /// triggers: the log is part of the snapshot, a flag is not.
    /// </para>
    /// </remarks>
    public void CollectEventTriggers(MatchState state, IEffectRuntime runtime)
    {
        var seen = _seenDestructions;
        var events = state.Events.Where(e => e is PermanentDestroyedEvent).ToList();

        if (events.Count == seen)
            return;

        foreach (var destroyed in events.Skip(seen))
        {
            var card = destroyed as PermanentDestroyedEvent;

            if (card is null)
                continue;

            var reason = $"{card.CardName} was destroyed";
            var ereignis = new[] { card.Card };

            // Watchers that are still on the battlefield ("whenever another creature dies").
            foreach (var pending in _triggers.Collect(
                         state, runtime, TriggerType.OnDestroyed, reason, ereignis))
            {
                _waitingTriggers.Add(pending);
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }

            // The dying card's own sentence. The scan above walks the battlefield and the card that
            // died is not there any more, so "when this creature dies" was the one death sentence it
            // could never see - the reason the audit refused the whole family.
            foreach (var pending in _triggers.CollectSelfDeath(state, runtime, card.Card, card.Controller, reason))
            {
                _waitingTriggers.Add(pending);
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
        }

        _seenDestructions = events.Count;
    }

    /// <summary>How many destruction events this rules module has already collected triggers for.</summary>
    private int _seenDestructions;

    /// <summary>
    /// How much cheaper a card's printed cost is, right now, because the card says so.
    /// </summary>
    /// <remarks>
    /// Read from the card's own effects rather than from a list of card names, so a card that gains
    /// the same sentence later - a clone of Blasphemous Act, a card that copies its text - is treated
    /// the same as the original. Count while determining the total casting cost, not at resolution:
    /// the paid cost is locked and the modifier belongs only to this spell (CR 601.2f).
    /// </remarks>
    private static long SelfCostReductionOf(MatchState state, CardDefinition def, PlayerId player, CardInstance? card = null,
        IReadOnlyList<CardInstanceId>? targets = null, MagicRules? rules = null,
        IReadOnlyList<StackItemId>? stackTargets = null, IReadOnlyList<string>? choices = null)
    {
        _ = player;
        var reductions = MagicCardPool.StaticEffectsOf(def).OfType<SelfCostReductionEffect>().ToArray();
        if (reductions.Length == 0) return SelfCostCounting.For(state, def, player, card, targets, rules, stackTargets, choices);
        var creatures = state.Battlefields.Count(c => HasCurrentType(state, c.Id, MagicCardTypes.Creature));
        return reductions.Sum(reduction => (long)creatures * reduction.PerCreature) + SelfCostCounting.For(state, def, player, card, targets, rules, stackTargets, choices);
    }

    /// <summary>
    /// How much cheaper a spell is because of what the controller's permanents print, and not
    /// because of what the spell itself prints (CR 607.2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The standing half of cost modification, and the one a card like Herald's Horn (10 decks) is
    /// entirely: "creature spells you cast of the chosen type cost 1 less". It is a property of the
    /// board, not of the spell, so it belongs beside the other cost modifiers rather than inside
    /// them.
    /// </para>
    /// <para>
    /// The type condition is checked against the card being cast, not against the card asking. A
    /// Herald's Horn set to Goblin does not make elves cheaper, and a version that ignored the type
    /// would make every creature spell in the deck cheaper - a strictly better card, in 10 decks.
    /// </para>
    /// </remarks>
    private int StandingCostReductionOf(MatchState state, CardDefinition def, PlayerId player)
    {
        var total = 0;

        foreach (var permanent in state.Battlefields)
        {
            // CR 708.2a / 604.2: a face-down source has no printed static ability.
            if (permanent.IsFaceDown || permanent.Controller != player)
                continue;

            var source = state.Cards.GetDefinition(permanent.Id);
            var reduction = OracleInterpreter.CreatureTypeCostReductionOf(source.OracleText);

            if (reduction <= 0)
                continue;

            // Only creature spells, and only of the chosen type. A card that says "creature spells of
            // the chosen type" and a version that says "all spells" differ by every artifact in the
            // deck, and the second one is a different card.
            if (!def.HasType(MagicCardTypes.Creature))
                continue;

            if (!CreatureTypeChoice.Matches(state, permanent.Id, def))
                continue;

            total += reduction;
        }

        // "<Kind> spells you cast cost {N} less to cast." on the caster's permanents.
        return total + KindCostReduction.For(state, def, player) + OriginSpellDiscounts.FirstArtifactFor(state, def, player)
            + OriginSpellDiscounts.SecondSpellFor(state, player)
            // Heliod: {1} less for each card the caster's opponents have drawn this turn.
            + HeliodStatics.ReductionFor(state, player, OpponentsOf(state, player));
    }





    /// <summary>
    /// Asks the caster how they are paying, and leaves the spell waiting for the answer
    /// (CR 601.2a, 608, 202.3b).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Called with the spell already on the stack, and that is the whole point.</b> The rules
    /// pay the cost as the spell goes on, which is why a player may produce mana for it and may
    /// decline it. Paying before the push made both impossible, and put the payment at a moment
    /// when the card was still in the caster's hand.
    /// </para>
    /// <para>
    /// The engine offers allocations of mana already in the pool, plus the option to decline.
    /// Channel can qualify an announcement without supplying an allocation yet; its special
    /// action produces the mana and refreshes this same decision.
    /// </para>
    /// <para>
    /// <b>The cost reduction is NOT taken back here.</b> It is applied around the QUESTION,
    /// because the question is about the reduced cost - asking a player to pay {8} and then
    /// charging {6} is a question about a card that does not exist. The answer path takes it
    /// back, on a payment and on a refusal alike, because a reduction left standing makes every
    /// later spell of that player cheaper.
    /// </para>
    /// </remarks>
    private void BeginSpellPayment(
        MatchState state,
        StackEntry entry,
        CardDefinition def,
        CardInstance card,
        PlayerId player,
        MagicMana.ManaCost cost,
        ZoneId origin,
        IEffectRuntime runtime,
        IReadOnlyList<CardInstanceId>? chosenCostCards = null)
    {
        using var restricted = MagicMana.ForSpellCost(def, cost);
        var optionen = MagicMana.PaymentOptions(state, player, cost);

        if (optionen.Count == 0 && SpellManaError(state, player, cost) is not null && !_xFundedFromSources)
        {
            // Neither the pool nor the announced funding path can cover the locked price.
            throw new InvalidOperationException(
                $"{player} cannot pay {cost.Describe()} for {def.Name}, but it was cast anyway.");
        }

        var questionId = runtime.NewDecisionId();

        state.OpenPayment(questionId, new PendingPayment(
            player,
            cost.TotalRequired,
            $"Pay {cost.Describe()} for {def.Name}",
            entry.Resolution.Id.Value));

        var selected = chosenCostCards ?? Array.Empty<CardInstanceId>();
        var unpaid = new UnpaidSpellCost(player, card.Id, entry.Id, cost, origin);
        _unpaidSpells[questionId] = MagicCastingSacrificeCosts.Knows(def)
            ? unpaid with { SacrificeCard = selected.Count == 0 ? null : selected[0], SecondSacrificeCard = selected.Count < 2 ? null : selected[1] }
            : unpaid with { DiscardCard = selected.Count == 0 ? null : selected[0], SecondDiscardCard = selected.Count < 2 ? null : selected[1],
                FurtherCostCards = selected.Count > 2 ? selected.Skip(2).ToArray() : [] };
        MarkSpellPaymentOrigin(state, unpaid);

        runtime.CreateDecision(new DecisionRequest(
            questionId,
            player,
            DecisionKind.PayMana,
            $"Pay {cost.Describe()} for {def.Name}",
            // A cast confirmed in the X question may tap the payer's sources for it (AskX.cs).
            _xFundedFromSources ? [new DecisionOption(DecisionOptions.AutoPay, "Pay with your untapped lands"), .. MagicPayment.Options(optionen)]
                : MagicPayment.Options(optionen)));

        runtime.Log($"{player} must pay {cost.Describe()} for {def.Name}.");
    }

    /// <summary>
    /// A spell on the stack whose cost has not been paid, and everything the answer needs.
    /// </summary>
    /// <param name="Payer">Who was asked.</param>
    /// <param name="Card">The card, so a refusal can put it back where it came from.</param>
    /// <param name="Entry">The stack entry, so a refusal can take it off again.</param>
    /// <param name="Cost">The cost as it stood when the question was asked, reduction included.</param>
    /// <param name="Origin">The zone to return the card to if payment is declined.</param>
    private sealed record UnpaidSpellCost(
        PlayerId Payer,
        CardInstanceId Card,
        StackItemId Entry,
        MagicMana.ManaCost Cost,
        ZoneId Origin)
    {
        public CardInstanceId? DiscardCard { get; init; }
        public CardInstanceId? SecondDiscardCard { get; init; }
        // The third and later chosen cards: escape names N other graveyard cards (MagicCastingDiscardCosts.CastingDiscards).
        public IReadOnlyList<CardInstanceId> FurtherCostCards { get; init; } = [];
        public bool DiscardUnavailable { get; init; }
        public CardInstanceId? SacrificeCard { get; init; }
        public CardInstanceId? SecondSacrificeCard { get; init; }
        public bool SacrificeUnavailable { get; init; }
    }

    private readonly Dictionary<DecisionId, UnpaidSpellCost> _unpaidSpells = new();

    private void CastCard(MatchState state, PlayCardAction play, IEffectRuntime runtime)
    {
        if (AskTargets.IsDeferred(play))
        {
            StartAskingTargets(state, play, runtime);
            return;
        }
        var card = state.Cards.Get(play.Card);
        var def = state.Cards.GetDefinition(play.Card);
        var binding = BindSplitCast(def, play.ChosenModes, out def, out _);
        if (!binding.Accepted) throw new InvalidOperationException(binding.Error);
        // CR 702.37c: a card cast face down is turned face down as it is put onto the stack.
        if (Morph.IsChosen(play.ChosenModes)) card.IsFaceDown = true;

        var origin=card.Zone;
        var disturbedFace = Disturb.IsChosen(play.ChosenModes) ? def.Id : null;
        var costError=SpellCostFor(state,card,def,play.Player,play.ChosenModes,out var cost,play.Targets,play.PlayerTargets.Count,play.StackTargets);
        if (costError is not null) throw new InvalidOperationException(costError);
        // These permanent casts already change CardPlayedEvent's price, even if countered later.
        if (EntryLibrarySearchRecipe.IsGuard(def) || LibrarySearchDestinationRecipe.IsCleric(def))
            runtime.RequireReplayRepairRevision();
        if (CanCastFromCommandZone(state,card,play.Player)) card.Controller=play.Player;

        // CR 123.1: playing a land puts it onto the battlefield, not onto the stack. It never
        // resolves, it cannot be responded to, and it does not go to the graveyard if something
        // happens to it. Sending it through the stack gave every land a window in which an opponent
        // could hold priority against it, which is not a thing in the game - and it meant "enters
        // the battlefield tapped" had no correct moment to happen in.
        if (IsLand(def))
        {
            MuldrothaPermission.Record(state, play.Player, origin, play.ChosenModes, runtime);
            PlayLandDirectly(state, def, card, play.Player, runtime);
            return;
        }

        // CR 601.2a: the card is put onto the stack, leaving the hand. Casting does not change
        // who holds priority, but it DOES reset the "everyone passed" chain: an action taken
        // means the previous passes no longer count as consecutive.
        state.PriorityPassedTwice = false;
        state.PriorityChainStart = state.PriorityPlayer;
        ImpulsePermission.Forget(card);
        // A fresh cast spends fresh mana: spend-rider marks belong to the previous cast's object.
        card.TurnBound.RemoveAll(effect => effect.Kind is SpentManaEntry.RestrictedKind or SpentManaEntry.TreasureSpentKind);
        SpentManaEntry.ClearBeforeCast(card);
        Plot.Forget(card);
        Warp.Forget(card);
        Foretell.Forget(card);
        // A foretold card is turned face up as it is cast (CR 702.143a).
        if (Foretell.IsChosen(play.ChosenModes)) card.IsFaceDown = false;
        runtime.MoveCard(card.Id, ZoneId.Stack);
        // A disturbed card is on the stack transformed (CR 702.146a).
        if (disturbedFace is not null) state.Cards.Get(card.Id).ShowFace(disturbedFace);
        var bestow = BestowRecipe.IsChoice(play.ChosenModes) ? BestowRecipe.Read(def) : null;
        var blastMode = ElementalBlastRecipe.Candidate(def)?.Select(play.ChosenModes);
        var overloaded = Overload.IsChosen(play.ChosenModes) ? Overload.Program(def, _pool.AsSpellAbility(def)) : null;
        var spellAbility = overloaded ?? blastMode?.Ability ?? (bestow is null ? _pool.AsSpellAbility(def) : BestowRecipe.AsAuraSpell(def, bestow));
        // Report the printed price, not the adjusted payment. Use the exact fixed price of
        // the chosen spell program; legacy definition costs can subtract colored symbols twice.
        var eventCost = bestow is not null ? bestow.AlternateCost.Describe()
            : RequiresX(def) && def.PrintedManaCost is { } xCost
            ? xCost : spellAbility.Costs is [MagicManaCost printedCost]
            && printedCost.Cost.Describe() is { Length: > 0 } price && price == def.PrintedManaCost
                ? printedCost.Describe()
                : def.Costs.Select(c => c.Describe()).FirstOrDefault() ?? string.Empty;
        runtime.Emit(new CardPlayedEvent(play.Player, card.Id, def.Name, eventCost));

        var resolution = new AbilityResolution(
            new AbilityInstanceId(_nextAbilityId++),
            spellAbility,
            card.Id,
            play.Player,
            play.Targets,
            play.ChosenModes,
            play.StackTargets,
            play.PlayerTargets);

        var entry = new StackEntry(
            new StackItemId(_nextStackId++),
            card.Id,
            resolution.Id,
            blastMode?.StackDescription ?? (RequiresX(def) && XValue.TryRead(play.ChosenModes, out var x)
                ? XValue.StackLabel(def.Name, x) : bestow is not null ? $"Bestow {def.Name}" : overloaded is not null ? $"Overload {def.Name}" : $"Cast {def.Name}"),
            play.Player,
            resolution);

        if (BalanceRecipe.IsProgram(spellAbility))
            _balances.Add(resolution.Id.Value, new(resolution.Id.Value, card.Id, card.Owner, play.Player));
        state.PushStack(entry);
        runtime.Emit(new StackItemPushedEvent(entry.Id, entry.Description));

        // CR 400.7 / 601.2c: the battlefield target is locked at cast, so the incarnation it
        // points at is fixed here. Tracking it lets resolution tell the chosen permanent from a
        // different object that later reuses its card id.
        RecordBattlefieldTargetLock(state, resolution, def, includeAuraTargets: true);

        if (resolution.Ability.Targets is [DividedDamageTargetSpec])
        {
            BeginDivision(state, entry, card, cost, origin, runtime);
            return;
        }

        // The spell is on the stack and only now is the cost due (CR 601.2a). A free spell has
        // no question to ask. Validation requires an immediately payable cost for an explicit
        // allocation; an open payment may instead be funded by Channel.
        if (play.ChosenPayment is { Count: > 0 })
        {
            using var restricted = MagicMana.ForSpellCost(def, cost);
            var castPayment = MagicCardPool.Auswahl(state, play.Player, cost, play.ChosenPayment);
            var restrictedBefore = SpentManaEntry.RestrictedSnapshot(state, play.Player);
            var treasureBefore = state.Player(play.Player).Resources[MagicMana.TreasureManaKey];
            MagicMana.Pay(state, play.Player, cost, castPayment, runtime);
            SpentManaEntry.Record(state, card.Id, cost, castPayment);
            SpentManaEntry.RecordRestrictedTakes(state, play.Player, card.Id, restrictedBefore, treasureBefore);
            PayCastingCardCosts(state, card.Id, def, play.ChosenCostCards, runtime);
            CompleteSpellCast(state, play.Player, card.Id, origin, runtime);
        }
        else if (cost.TotalRequired > 0)
        {
            BeginSpellPayment(state, entry, def, card, play.Player, cost, origin, runtime, play.ChosenCostCards);
        }
        else
        {
            PayCastingCardCosts(state, card.Id, def, play.ChosenCostCards, runtime);
            CompleteSpellCast(state,play.Player,card.Id,origin,runtime);
        }
    }

    private void CompleteSpellCast(MatchState state,PlayerId payer,CardInstanceId card,ZoneId origin,IEffectRuntime runtime)
    {
        // "The next creature/sorcery card you cast this turn..." is spent by this cast.
        NextFlashGrant.Consume(state, payer, state.Cards.GetDefinition(card));
        // Benalish Knight-Counselor's boon: this creature spell's entry carries the counter.
        EnlistBoon.ConsumeOnCast(state, payer, card, state.Cards.GetDefinition(card));
        // Invigorate: the chosen opponent gains the printed life as the alternative cost.
        if (InvigorateAlt.LifeOf(state.Cards.GetDefinition(card)) is { } invigorateLife and > 0
            && state.Stack.LastOrDefault(entry => entry.SourceCard == card) is { } invigorateEntry
            && InvigorateAlt.IsChosen(invigorateEntry.Resolution.ChosenModes)
            && invigorateEntry.Resolution.PlayerTargets is [var gainer])
            runtime.GainLife(gainer, invigorateLife);
        // Pitch casts: the printed life part of the pitch cost (Force of Will's 1 life).
        if (PitchCast.Of(state.Cards.GetDefinition(card)) is { Life: > 0 } pitchLife
            && state.Stack.LastOrDefault(entry => entry.SourceCard == card) is { } pitchEntry
            && PitchCast.IsChosen(pitchEntry.Resolution.ChosenModes))
            runtime.LoseLife(payer, pitchLife.Life);
        // Life instead of mana (Rouse): the announced life replaces the whole mana cost.
        if (LifeInsteadCost.Of(state.Cards.GetDefinition(card)) is { } lifeInstead
            && state.Stack.LastOrDefault(entry => entry.SourceCard == card) is { } lifeInsteadEntry
            && LifeInsteadCost.IsChosen(lifeInsteadEntry.Resolution.ChosenModes))
            runtime.LoseLife(payer, lifeInstead.Life);
        // Discard-or-pay: the pay-life shape's life is part of the additional cost (the discard
        // shape is paid in PayCastingCardCosts).
        if (DiscardOrPay.Of(state.Cards.GetDefinition(card)) is { IsLife: true } discardOrPayLife
            && state.Stack.LastOrDefault(entry => entry.SourceCard == card) is { } discardOrPayEntry
            && DiscardOrPay.IsPayChosen(discardOrPayEntry.Resolution.ChosenModes))
            runtime.LoseLife(payer, discardOrPayLife.Amount);
        // Phyrexian life payments: 2 life per symbol announced as paid with life.
        if (state.Cards.GetDefinition(card).PrintedManaCost is { } phyrexianCastCost
            && PhyrexianMana.ColorsOf(phyrexianCastCost) is { } phyrexianCastColors
            && state.Stack.LastOrDefault(entry => entry.SourceCard == card) is { } phyrexianEntry
            && PhyrexianMana.MaskOf(phyrexianEntry.Resolution.ChosenModes, phyrexianCastColors.Count) is { } phyrexianCastMask
            && PhyrexianMana.LifeCount(phyrexianCastMask) > 0)
            runtime.LoseLife(payer, 2 * PhyrexianMana.LifeCount(phyrexianCastMask));
        // Toxic Deluge: the announced X is paid in life as part of the additional cost.
        if (ToxicDeluge.IsAdditionalXLife(state.Cards.GetDefinition(card))
            && state.Stack.LastOrDefault(entry => entry.SourceCard == card) is { } toxicEntry
            && XValue.TryRead(toxicEntry.Resolution.ChosenModes, out var toxicX) && toxicX > 0)
            runtime.LoseLife(payer, toxicX);
        // "Flashback {cost}, Pay N life." (Deep Analysis): the mana part was paid by the cast paths above;
        // the life part is paid here, where every cast path converges (a granted flashback replaces the
        // printed cost whole and pays no life).
        if (origin == ZoneId.Of(ZoneKind.Graveyard, payer))
        {
            var flashbackDef = state.Cards.GetDefinition(card);
            if (Flashback.GrantedCost(state, state.Cards.Get(card), flashbackDef, _pool) is null
                && Flashback.LifeCostOf(flashbackDef) is { } flashbackLife and > 0)
                runtime.LoseLife(payer, flashbackLife);
        }
        // CR 601.2i: a spell becomes cast only after the required costs have been paid.
        RecordCompletedCommanderCast(state,payer,card,origin);
        if (state.Stack.LastOrDefault(entry => entry.SourceCard == card) is { } muldrothaEntry)
            MuldrothaPermission.Record(state, payer, origin, muldrothaEntry.Resolution.ChosenModes, runtime);
        RecordCastFrom(card, origin);
        // Sulfurous Blast's copy clause reads whether the cast happened in its controller's main phase.
        // Only a card whose text asks for it carries the fact, and a later cast starts clean (snapshots compare every tag).
        if (state.Cards.TryGet(card) is { } mainPhaseCast)
        {
            mainPhaseCast.Tags.Remove(SulfurousCopyEffect.CastInMainPhaseTag);
            if ((state.Phase is nameof(MagicPhase.PrecombatMain) or nameof(MagicPhase.PostcombatMain))
                && state.Cards.GetDefinition(card).OracleText.Contains("If you cast this spell during your main phase", StringComparison.Ordinal))
                mainPhaseCast.Tags.Add(SulfurousCopyEffect.CastInMainPhaseTag);
        }
        // The zone the spell was cast from, for "Whenever you cast a spell from your graveyard" (CastFromCondition).
        if (state.Cards.TryGet(card) is { } castCard)
        {
            foreach (var stale in castCard.Tags.Where(tag => tag.StartsWith(CastFromCondition.TagPrefix, StringComparison.Ordinal)).ToArray()) castCard.Tags.Remove(stale);
            castCard.Tags.Add(CastFromCondition.TagPrefix + origin.Kind);
        }
        // An escaped spell is not exiled as it leaves the stack (CR 702.138; only flashback says so).
        if (origin == ZoneId.Of(ZoneKind.Graveyard, payer) && state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Stack } flashed
            && !flashed.Tags.Contains(Escape.Tag)
            // A retraced spell returns to the graveyard (CR 702.81a).
            && !Retrace.IsChosen(state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card)?.Resolution.ChosenModes)
            && !Mayhem.IsChosen(state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card)?.Resolution.ChosenModes)
            && !GraveyardConditionCast.IsChosen(state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card)?.Resolution.ChosenModes)
            && !Sneak.IsChosen(state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card)?.Resolution.ChosenModes)
            && !Disturb.IsChosen(state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card)?.Resolution.ChosenModes)
            // A Muldrotha cast is an ordinary cast from the graveyard (MuldrothaPermission).
            && state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card)?.Resolution.ChosenModes.Any(MuldrothaPermission.IsChoice) != true)
            flashed.Tags.Add(Flashback.CastTag);
        // CR 722.2a: casting a prepare copy makes its permanent unprepared (the copy's own tag is
        // retired as it leaves the stack, in ReplaceDestinationCore).
        if (state.Cards.TryGet(card) is { } preparedCopy && PrepareSpells.SourceOf(preparedCopy) is { } preparedSource
            && state.Cards.TryGet(preparedSource) is { } preparedPermanent)
            preparedPermanent.Tags.Remove(PrepareSpells.PreparedTag);
        if (origin == ZoneId.Of(ZoneKind.Graveyard, payer) && state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Stack } aftermathed
            && state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card)?.Resolution.ChosenModes.Contains("magic.split.face:1") == true
            && _pool.SplitHasAftermath(state.Cards.GetDefinition(card)))
            aftermathed.Tags.Add(AftermathCast.Tag);
        RecordReboundCast(state, card, origin);
        RecordKicked(state, card);
        RecordMultikicked(state, card);
        BindCascade(state, card, runtime);
        BindStorm(state, card, runtime);
        BindReplicate(state, card, runtime);
        BindCasualty(state, card, runtime);
        BindSelfCastTriggers(state, card, runtime);
        state.Cards.TryGet(card)?.Tags.Remove(Madness.Tag);
        if (state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is { } convokeEntry)
            Convoke.Tap(state, card, convokeEntry.Resolution.ChosenModes, runtime);
        RecordEvoked(state, card);
        RecordDashed(state, card);
        RecordWarped(state, card);
        RecordImpending(state, card);
        RecordBlitzed(state, card);
        Transforming.RecordSpellCast(state, payer);
        if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Stack } adventuring
            && state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is { } castEntry
            && Adventure.IsChosen(castEntry.Resolution.ChosenModes))
            adventuring.Tags.Add(Adventure.CastTag);
        var definition=state.Cards.GetDefinition(card);
        var filter=HasCurrentType(state, card, MagicCardTypes.Creature) ? SpellCastFilter.Any : SpellCastFilter.Noncreature;
        SpellCastCounts.Record(state,payer,filter,state.TurnNumber);
        if (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
            SpellCastCounts.RecordInstantOrSorcery(state, payer, state.TurnNumber);
        if (definition.HasType(MagicCardTypes.Artifact))
            SpellCastCounts.RecordArtifactSpell(state, payer, state.TurnNumber);
        if (definition.HasType(MagicCardTypes.Enchantment))
            SpellCastCounts.RecordCategory(state, payer, "enchantment", state.TurnNumber);
        if (definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true)
            SpellCastCounts.RecordCategory(state, payer, "mana cost contains {X}", state.TurnNumber);
        CollectHydroidKrasisCast(state, definition, card, runtime);
        // The cast card is the event: a condition that asks whose spell this was can only be answered
        // by the caller that knows, and every other event already hands its subjects over.
        foreach(var pending in Collect(state,runtime,TriggerType.OnSpellCast,$"{payer} cast {definition.Name}", new[] { card }))
        {
            // "that player": the caster is the event's player.
            _waitingTriggers.Add(CaptureCounterSource(state, EventPlayer.Uses(pending.Ability)
                ? pending with { EventController = new EventController(payer, card) } : pending));
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        // Emblems (CR 114): "Whenever a player casts a spell, ..." emblems fire for every cast,
        // with the emblem's owner as the trigger's controller.
        foreach (var owner in state.Players.Where(player => !player.HasLost).Select(player => player.Id).ToArray())
            foreach (var emblemId in state.Zone(ZoneId.Of(ZoneKind.CommandZone, owner)).Order.ToArray())
            {
                var emblemDef = state.Cards.GetDefinition(emblemId);
                if (!Emblems.IsEmblem(emblemDef)) continue;
                foreach (var ability in _pool.GetTriggeredAbilities(emblemDef)
                             .Where(ability => ability.Trigger == TriggerType.OnSpellCast))
                {
                    // The emblem's own conditions decide (caster and spell kind/filter), judged
                    // against the cast event exactly as a permanent trigger's would be.
                    var probe = new AbilityResolution(new AbilityInstanceId(0), ability, emblemId, owner, [])
                    {
                        EventController = new EventController(payer, card),
                    };
                    var probeContext = new EffectContext(state, owner, probe, runtime);
                    if (!ability.Conditions.All(condition => condition is IEventAwareCondition aware
                        ? aware.IsMetFor(probeContext, [card]) : condition.IsMet(probeContext)))
                        continue;
                    _waitingTriggers.Add(new TriggerEngine.Pending
                    {
                        Id = FormattableString.Invariant($"{ability.Trigger}:{emblemId}:{_triggers.NextSequence++}"),
                        Ability = ability, Source = emblemId, Controller = owner, Reason = "a player cast a spell",
                        Targets = ability.Targets,
                        EventController = EventPlayer.Uses(ability) ? new EventController(payer, card) : null,
                    });
                    runtime.Log($"{owner} has a waiting trigger: {ability.Name}");
                }
            }
    }

    /// <summary>
    /// Puts a land onto the battlefield straight away, tapped if its own text says so.
    /// </summary>
    /// <remarks>
    /// <para>
    /// "Enters the battlefield tapped unless you have two or more opponents" is the sentence that
    /// makes Morphic Pool, Luxury Suite and Spire Garden conditional cards, and it is printed on more
    /// lands than any other condition in the game. The condition is a replacement effect in the
    /// rules (CR 614.1b), and it is read from the card's own text rather than from a list of land
    /// names - a land nobody has heard of that prints the same sentence gets the same behaviour.
    /// </para>
    /// <para>
    /// The tap is applied as part of the zone change rather than as a follow-up, because there is no
    /// moment in between in which the land is on the battlefield untapped and a trigger could see it.
    /// </para>
    /// </remarks>
    private void PlayLandDirectly(
        MatchState state,
        CardDefinition def,
        CardInstance card,
        PlayerId player,
        IEffectRuntime runtime)
    {
        var afterFirstPlay = MagicCardPool.RecordLandPlay(state, player);
        ImpulsePermission.Forget(card);
        // A modal double-faced card played as its back face enters showing that face (CR 712.12).
        if (def.Id != card.DefinitionId && _pool.FrontFaceOf(def)?.Id == card.DefinitionId) card.ShowFace(def.Id);
        // CR 305.1, 110.2: a played land enters under the control of the player who played it, also another player's card
        // played from exile (Cunning Rhetoric).
        card.Controller = player;
        runtime.MoveCard(card.Id, ZoneId.Battlefield);

        runtime.Emit(new CardPlayedEvent(
            player, card.Id, def.Name,
            def.Costs.Select(c => c.Describe()).FirstOrDefault() ?? string.Empty));
        CollectLandEventTriggers(state, TriggerType.OnAnyLandPlayed, card, player, runtime);
        if (afterFirstPlay && state.Battlefields.Any(source => source.Controller == player
            && !source.IsFaceDown && FastbondRecipe.IsKnownPrinting(source.DefinitionId)))
            _waitingTriggers.AddRange(_triggers.Collect(state, runtime, TriggerType.OnLandPlayed,
                "you played a land after your first land play this turn", include: FastbondRecipe.Supports, controller: player));
    }

    private void ActivateAbility(MatchState state, ActivateAbilityAction activate, IEffectRuntime runtime)
    {
        if (AskCostCards.IsDeferred(activate))
        {
            AskForCostCards(state, activate, runtime);
            return;
        }
        // CR 902.7: a vanguard card's ability is paid and stacked by the Vanguard partial.
        if (IsVanguardActivation(state, activate))
        {
            ActivateVanguardAbility(state, activate, runtime);
            return;
        }

        var card = state.Cards.Get(activate.Card);
        var def = state.Cards.GetDefinition(activate.Card);
        var ability = card.Zone.Kind == ZoneKind.Hand
            ? _pool.GetActivatedAbilities(def).First(a => a.Id == activate.AbilityId
                && (CyclingRecipe.Supports(def, a) || GraveyardActivations.IsHandAbility(a)))
            : card.Zone.Kind == ZoneKind.Graveyard
                ? _pool.GetActivatedAbilities(def).First(a => a.Id == activate.AbilityId && GraveyardActivations.IsGraveyardAbility(a))
                : card.Zone.Kind == ZoneKind.CommandZone
                ? CommandZoneNinjutsuOf(state, card, activate.AbilityId)!
                : card.IsFaceDown && Morph.IsUnmorphId(activate.AbilityId) && Morph.UnmorphOf(def) is { } unmorph
                    ? unmorph
                    : card.IsFaceDown && ManifestTurnUp.IsId(activate.AbilityId) && ManifestTurnUp.AbilityOf(def) is { } turnedUp
                        ? turnedUp
                        : GetCurrentActivatedAbilities(state, card).First(a => a.Id == activate.AbilityId);

        var resolution = new AbilityResolution(
            new AbilityInstanceId(_nextAbilityId++),
            ability,
            card.Id,
            activate.Player,
            activate.Targets,
            activate.ChosenModes,
            activate.StackTargets,
            activate.PlayerTargets);

        // Targets are chosen before costs; a sacrifice cost may itself retire the target object.
        if (!ability.IsManaAbility) RecordBattlefieldTargetLock(state, resolution, def);
        if (UsesActivationSourceBinding(ability)) CaptureSelfSourceActivation(resolution, card);
        if (BlessingRecipe.IsPump(ability)) CaptureBlessingPump(resolution, card);
        if (NevinyrralsDiskRecipe.Source(ability) is not null) CaptureDiskActivation(resolution, card);
        CaptureCommanderAbilityDrawSource(resolution, card);
        var selectedVictim = MagicActivationCardCosts.SelectsSacrifice(ability) ? state.Cards.Get(activate.ChosenCostCards[0]) : null;
        var sacrificed = selectedVictim ?? (ability.Costs.OfType<SacrificeCost>().Any() ? card : null);
        var deadVictim = sacrificed is not null && HasCurrentType(state, sacrificed.Id, MagicCardTypes.Creature) ? sacrificed : null;
        var victimController = selectedVictim?.Controller ?? card.Controller;
        var victimWasFaceDown = sacrificed?.IsFaceDown ?? false;
        if (selectedVictim is not null && SacrificedValue.Uses(ability)) SacrificedValue.Capture(state, resolution, selectedVictim);
        // Station: the tapped creature's power as the cost is paid (its last known value if it changes later).
        if (Station.IsAbility(ability) && activate.ChosenCostCards is [var stationTapped]) SacrificedValue.Capture(state, resolution, state.Cards.Get(stationTapped));
        // CR 702.49c: what the returned attacker attacks, before it leaves (Ninjutsu.cs).
        CaptureNinjutsuTarget(state, card, ability, resolution, activate.ChosenCostCards);
        _pool.PayAbilityCosts(state, card, activate.Player, ability, runtime, activate.ChosenCostCards, activate.ChosenModes);
        ActivationsPerTurnLimit.Record(state, card, ability);
        ActivationCountSacrificeEffect.Record(state, card, ability);
        ActivateOnlyOnce.Record(card, ability);
        if (deadVictim is { Zone.Kind: ZoneKind.Graveyard })
        {
            // CR 700.4/701.21a: a creature can die as a cost without being destroyed.
            // Preserve existing live death watchers without emitting a false destruction event.
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnDestroyed,
                         "A creature was sacrificed as an activation cost.", new[] { deadVictim.Id }))
            {
                _waitingTriggers.Add(pending);
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }

            // CR 700.4: a sacrificed creature died, so its own sentence fires as well - and it is in
            // the graveyard already, which is exactly why the battlefield scan above cannot see it.
            foreach (var pending in victimWasFaceDown ? [] : _triggers.CollectSelfDeath(state, runtime,
                         deadVictim.Id, victimController, "A creature was sacrificed as an activation cost."))
            {
                _waitingTriggers.Add(pending);
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
        }
        RecordEquipmentTargetLock(state, resolution);

        if (ability.IsManaAbility || Morph.IsUnmorph(ability) || ManifestTurnUp.IsTurnUp(ability))
        {
            // CR 605.3b: activated mana abilities resolve immediately without using the stack (and so does turning a
            // face-down permanent face up, a special action, CR 702.37e).
            runtime.Emit(new AbilityActivatedEvent(activate.Player, resolution.Id, card.Id));
            var context = new EffectContext(state, activate.Player, resolution, runtime);
            var producedBefore = ability.IsManaAbility ? ProducedMana.Snapshot(state, activate.Player) : null;
            EffectExecutor.Execute(_pool.SpellEffectsFor(state, card, resolution), context);
            if (producedBefore is not null && ability.Costs.Any(cost => cost is TapCost))
                ProducedMana.Record(state, card, producedBefore);
            // CR 605.1b: "whenever enchanted land is tapped for mana" resolves right after the land's mana ability.
            if (ability.IsManaAbility && ability.Costs.Any(cost => cost is TapCost)) AddLandAuraMana(state, card, context);
            // CR 605.1b: "Whenever a land's ability causes you to add ... of the chosen color" (Caged Sun) follows the land's mana ability.
            if (producedBefore is not null) ChosenColorLandManaBonus.Apply(state, card, activate.Player, producedBefore, runtime);
            // "Whenever a player taps a land for mana, ..." (LandEventTriggers): ordinary triggers on that event.
            if (ability.IsManaAbility && ability.Costs.Any(cost => cost is TapCost) && state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Land))
                CollectLandEventTriggers(state, TriggerType.OnTappedForMana, card, activate.Player, runtime);
            foreach (var line in resolution.Log)
                runtime.Log(line);
            if (Morph.IsUnmorph(ability) || ManifestTurnUp.IsTurnUp(ability)) OnTurnedFaceUp(state, card.Id, runtime);
            state.PriorityPassedTwice = false;
            state.PriorityChainStart = state.PriorityPlayer;
            return;
        }

        var entry = new StackEntry(
            new StackItemId(_nextStackId++),
            card.Id,
            resolution.Id,
            $"Activate {ability.Name}",
            activate.Player,
            resolution,
            StackItemKind.ActivatedAbility);

        state.PriorityPassedTwice = false;
        state.PriorityChainStart = state.PriorityPlayer;
        TrackActivatedLoot(resolution);
        if (InstillEnergyRecipe.IsActivation(ability)) RecordInstillActivation(state, card, resolution);
        state.PushStack(entry);
        runtime.Emit(new AbilityActivatedEvent(activate.Player, resolution.Id, card.Id));
        runtime.Emit(new StackItemPushedEvent(entry.Id, entry.Description));
        // Rings of Brighthearth: "Whenever you activate an ability, if it isn't a mana
        // ability, ..." (this branch is exactly the non-mana activations).
        CollectActivationCopyTriggers(state, runtime, entry);
    }

    /// <summary>
    /// CR 117.4-117.5: a player passes priority, which hands it to the next player in turn order.
    /// When every player in turn order has passed in succession, the game performs its
    /// "all passed" step (resolving the stack, or advancing a step/phase). Any action resets the
    /// chain, which is why the flag is cleared the moment priority moves without advancing.
    /// </summary>
    private void PassPriority(MatchState state, PassPriorityAction pass, IEffectRuntime runtime)
    {
        // CR 502.4 / 117.3a: untap has no priority round. Preserve the legacy explicit
        // step control, but do not request passes from opponents or emit a priority pass.
        if (state.Phase == nameof(MagicPhase.Untap) && state.PhaseContext is null)
        {
            state.PriorityPassedTwice = false;
            AdvancePhase(state, runtime);
            return;
        }

        runtime.Emit(new PriorityPassedEvent(pass.Player));

        // The declare-blockers step is not a priority step: the defender declares, then damage.
        if (state.PhaseContext is MagicCombatContext combatGuard && combatGuard.Current == CombatStep.DeclareBlockers)
        {
            DeclareBlockersDone(state, runtime);
            state.PriorityPassedTwice = false;
            return;
        }

        // The same for declare-attackers (CR 509.1b), and for the same reason - but the attacker has
        // to have spoken first. A seat that is not attacking passes to say "nothing from me", and
        // only once the attacker has declared is the step actually over.
        //
        // Without this the step waited for a chain that could never complete. Priority reached the
        // second seat, that seat had no declaration to make and (before GetLegalActions learned to
        // offer it) no pass either, so nothing advanced the step and the match stood in combat for
        // ever. It is the exact mirror of the blockers case above, which is why it reads as a pair.
        if (state.PhaseContext is MagicCombatContext attacking
            && attacking.Current == CombatStep.DeclareAttackers)
        {
            // The attacker declaring is what ends this step, immediately - the same way a blocker
            // declaration ends that one.
            if (attacking.AttackingPlayer == pass.Player)
            {
                DeclareBlockersDone(state, runtime);
                state.PriorityPassedTwice = false;
                return;
            }

            // A non-attacker has said its piece. Priority goes on; when it comes back around to the
            // attacker the step ends there.
            GivePriority(state, NextPlayerAfter(state, pass.Player), runtime);
            state.PriorityPassedTwice = true;
            return;
        }

        var next = NextPriorityHolder(state, pass.Player, out var allPassed);

        // CR 117.5: when every player in turn order has passed in succession, the game performs
        // its "all passed" step. "Succession" is what matters: the pass must continue around the
        // table from where the chain started, not simply wrap to the active player.
        // CR 805.5b: with shared team turns a team passes when all its players have, and the chain
        // completes when every team has.
        if (state.TurnOrder.Count > 0 && allPassed)
        {
            state.PriorityPassedTwice = false;
            var previousPhase = state.Phase;

            AdvanceAfterPriority(state, runtime);

            // These spells are still resolving; the chooser does not receive priority to answer.
            if (state.PendingDecisions.Any(request => IsTwiddleQuestion(request.AbilityId) || IsCounterUntapQuestion(request.AbilityId))) return;

            // Resolving the stack or advancing a step does not itself hand out priority:
            // CR 117.3b restores active-player priority after resolution. Advancing a PHASE already
            // assigns priority in SetPhase, so that case is left alone.
            if (state.Phase == previousPhase && !HasResolvingBalance(state)
                && (state.Phase != nameof(MagicPhase.Cleanup) || _cleanup is { Stage: CleanupStage.Priority })
                && (state.PhaseContext is null || state.PhaseContext is MagicCombatContext combat && combat.Current.IsPriorityWindow()))
            {
                GivePriority(state, state.ActivePlayer, runtime);
                if (state.PhaseContext is MagicCombatContext { Current: CombatStep.BeginningOfCombatPriority })
                    state.PriorityChainStart = state.PriorityPlayer;
            }

            state.PriorityPassedTwice = false;
            return;
        }

        GivePriority(state, next, runtime);
        state.PriorityPassedTwice = true;
    }

    private static PlayerId NextPlayerAfter(MatchState state, PlayerId player)
    {
        // CR 800.4a/800.4k: retain seating history, but rotate only through survivors.
        var next = player;
        for (var checkedSeats = 0; checkedSeats < state.Players.Count; checkedSeats++)
        {
            next = state.NextPlayerId(next);
            if (state.TryGetPlayer(next, out var candidate) && !candidate.HasLost)
                return next;
        }
        return PlayerId.None;
    }

    private void RepairDepartedPriority(MatchState state, IEffectRuntime runtime)
    {
        ReconcileCombatDefenderChoice(state, runtime);
        ReconcileBlockerPileDecision(state, runtime);
        if (state.Players.Count(player => !player.HasLost) < 2)
            return;
        // Departure is not a synthetic pass and must not resolve a spell or skip a phase.
        if (state.TryGetPlayer(state.PriorityChainStart, out var starter) && starter.HasLost)
            state.PriorityChainStart = PriorityAfterDeparture(state, state.PriorityChainStart);
        if (state.TryGetPlayer(state.PriorityPlayer, out var holder) && holder.HasLost && !HasResolvingBalance(state))
            GivePriority(state, PriorityAfterDeparture(state, state.PriorityPlayer), runtime);
    }

    private void AdvanceAfterPriority(MatchState state, IEffectRuntime runtime)
    {
        if (state.Stack.Count > 0)
        {
            ResolveTopOfStack(state, runtime);
            return;
        }

        if (state.Phase == nameof(MagicPhase.Cleanup))
        {
            BeginCleanup(state, runtime);
            return;
        }

        if (state.PhaseContext is not null)
        {
            AdvanceCombatStep(state, runtime);
            return;
        }

        AdvancePhase(state, runtime);
    }

    /// <summary>
    /// Puts a payment question, if one of these effects has an unanswered one, and reports the effect.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Walks the effect tree rather than checking the top level, because a conditional effect can be
    /// inside a sequence - "destroy it, then draw a card unless that player pays {2}" is two
    /// instructions, and the second one is the one that asks. Looking only at the top would find no
    /// question on that card and resolve it as an unconditional draw, which is a card that gives
    /// something away.
    /// </para>
    /// <para>
    /// Records the question against the state so an answer can find it, and hands back the effect so
    /// the caller knows it has to wait. The order matters: the question is asked before the caller
    /// decides to wait, because a decision with no recorded question could not be answered at all.
    /// </para>
    /// </remarks>
    private EffectComponent? TryOpenPayment(IEffect effect, EffectContext ctx, StackEntry entry, IReadOnlyList<IEffect> remaining)
    {
        switch (effect)
        {
            // Ein bedingter Effekt, der noch nicht gefragt hat, stellt die Frage jetzt. Der Fall
            // "Awaiting ist schon gesetzt" entfaellt: Ask setzt PendingPayment, und danach ist es
            // gesetzt - es gab vorher keinen Zustand, in dem der Aufrufer schon gewartet haette.
            case UnlessPaymentEffect payment:
                payment.Ask(ctx);

                // Completed conditions do not suspend. Optional zero costs still offer pay/decline.
                if (payment.Awaiting is not { } id)
                    return null;

                var pending = ctx.State.PendingPayments[id];
                if (entry.Kind == StackItemKind.Spell && (IsCounterLifePaymentProgram(entry.Resolution.Ability)
                    || UsesSuspendedCounterPayment(entry.Resolution.Ability)))
                    BindCounterPayment(ctx, id);
                else if (entry.Kind == StackItemKind.TriggeredAbility && ColoredUpkeepFor(entry.Resolution.Ability) is { } upkeep)
                    BindColoredUpkeepPayment(ctx, id, upkeep);
                else if (entry.Kind == StackItemKind.TriggeredAbility && OptionalOneManaLifeTriggerSource(entry.Resolution.Ability) is not null)
                    BindCharmPayment(ctx, id);
                else
                    _openPayments[id] = new OpenPayment(
                        pending.Player, pending.Amount, payment, ctx, ctx.Resolution.Id.Value, entry, remaining);

                return payment;

            // "Choose one" wartet genauso: CR 608.2c laeuft erst, wenn die Karte sich loesen
            // wuerde, und die Karte loest sich nicht, bevor der Spieler gewaehlt hat. Der Eintrag
            // wandert zurueck auf den Stack und bleibt fuer alle sichtbar - ein Zauber, der haengt,
            // ist etwas, das man sieht.
            //
            // Eine Karte mit nur einem Modus stellt keine Frage und loest sich sofort auf: "choose
            // one" mit einem Eintrag ist keine Wahl, und eine unbeantwortete Frage haengt das Spiel.
            case ChooseOneEffect modal when modal.NeedsQuestion:
                modal.Ask(ctx);

                var modalId = new DecisionId(modal.OpenQuestion);
                _openPayments[modalId] = new OpenPayment(
                    ctx.Controller, 0, null, ctx, ctx.Resolution.Id.Value, entry, remaining, modal);

                return modal;

            default:
                return null;
        }
    }

    /// <summary>
    /// Applies a payment answer: records it, and lets the effect finish if the answer was "no".
    /// </summary>
    /// <remarks>
    /// <para>
    /// The answer is validated against the open question, not trusted. A player who answers an id
    /// nobody asked about is refused and the question stays open, because the alternative - applying
    /// it anyway - pays a card that is not asking and takes an effect away from a player who did not
    /// agree to anything.
    /// </para>
    /// <para>
    /// <b>The effect runs here and not on the next resolution.</b> The stack entry is back on the
    /// stack and will be resolved again, so re-running the effect there would ask the question a
    /// second time. This is the same shape the search uses: a decision that is answered once and
    /// applied immediately, because there is nothing to wait for afterwards.
    /// </para>
    /// </remarks>
    /// <summary>
    /// Charges what the player chose, or puts the spell back if they refused (CR 601.2a).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The stack entry comes off first, before anything else happens.</b> The same rule the
    /// effect's payment path follows and for the same reason: the entry is still on the stack,
    /// waiting, and without taking it off the next priority pass would resolve it a second time.
    /// </para>
    /// <para>
    /// <b>A refusal returns the card to the hand and spends nothing.</b> The mana the player
    /// produced for it is still in their pool - they tapped their lands to have the option, and
    /// the rules do not take that back. The entry leaves the stack and the card goes to the hand
    /// it came from, which for a card cast from anywhere else is the hand it was in.
    /// </para>
    /// <para>
    /// <b>The cost reduction comes back either way.</b> It was applied around the question, and a
    /// reduction left standing makes every later spell of that player cheaper - a different card
    /// entirely, and one that only shows up several turns later.
    /// </para>
    /// </remarks>
    private bool PaySpell(
        MatchState state,
        DecisionRequest request,
        DecisionAnswer answer,
        UnpaidSpellCost spell,
        IEffectRuntime runtime)
    {
        var chosen = answer.SelectedOptionIds.FirstOrDefault();
        if (chosen != DecisionOptions.Decline && SpellCastingCardCostError(state, spell) is not null) return false;
        // The automatic payment taps the payer's own sources, then pays from the pool as a chosen payment would (AskX.cs).
        if (chosen == DecisionOptions.AutoPay && OffersAutoPay(request))
        {
            if (TapForAutoPay(state, spell, runtime) is not { } paid) return false;
            chosen = paid;
            answer = answer with { SelectedOptionIds = [paid] };
        }
        using var restricted = MagicMana.ForSpellCost(state.Cards.GetDefinition(spell.Card), spell.Cost);
        var available = MagicMana.PaymentOptions(state, spell.Payer, spell.Cost);

        if (chosen is null || !available.Any(o => MagicPayment.PaymentId(o) == chosen))
        {
            if (chosen != DecisionOptions.Decline)
                return false;
        }

        // The question is closed before the effect of the answer runs, so a second answer is a
        // second refusal rather than a second payment.
        _unpaidSpells.Remove(request.Id);
        UnmarkSpellPaymentOrigin(state, spell.Card);
        state.TakePayment(request.Id);
        state.RecordPaymentAnswer(request.Id, chosen != DecisionOptions.Decline);

        // NOT removed from the stack. This is the rule the payment loop got wrong, and the
        // Comprehensive Rules are explicit about it:
        //
        //   CR 601.2a: "The spell remains on the stack until it resolves, it's countered, or a
        //   rule or effect moves it elsewhere."
        //   CR 601.2h: "The player pays the total cost." - payment is a step of the cast, not the
        //   end of the spell's life.
        //
        // Taking the entry off here made every cast self-resolve: the answer closed the question
        // and emptied the stack in one action, and the spell resolved before anyone else had
        // priority. Six UnlessPaymentTests failed with "The stack did not empty after 12
        // passes" and then with "'Lightning Bolt' is not on the stack", both of which are this
        // line and neither of which is about a payment.
        //
        // A refusal is the one case that does remove it, and that is CR 601.2a too: a reversed
        // spell "returns to its owner's hand" - it is moved elsewhere, which the rule names as
        // the other way off the stack.
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));

        if (chosen == DecisionOptions.Decline)
        {
            // CR 601.2a: the spell is reversed. The card goes back to the hand it came from and
            // the mana stays in the pool, because the player produced it to have the option and
            // has not spent it on anything.
            state.RemoveFromStack(spell.Entry);

            // A madness card whose cast was not paid goes to its owner's graveyard (CR 702.35a).
            runtime.MoveCard(spell.Card, state.Cards.TryGet(spell.Card)?.Tags.Remove(Madness.Tag) == true
                ? ZoneId.Of(ZoneKind.Graveyard, state.Cards.Get(spell.Card).Owner) : spell.Origin);

            runtime.Log($"{spell.Payer} did not pay; the card returns to {spell.Origin}.");
            return true;
        }

        var payment = available.First(o => MagicPayment.PaymentId(o) == chosen);

        var definition = state.Cards.GetDefinition(spell.Card);
        var orderedCost = FlurryOfWingsRecipe.InPrintedPaymentOrder(definition, spell.Cost);
        var restrictedBefore = SpentManaEntry.RestrictedSnapshot(state, spell.Payer);
        var treasureBefore = state.Player(spell.Payer).Resources[MagicMana.TreasureManaKey];
        MagicMana.Pay(state, spell.Payer, orderedCost, payment, runtime);
        SpentManaEntry.Record(state, spell.Card, orderedCost, payment);
        SpentManaEntry.RecordRestrictedTakes(state, spell.Payer, spell.Card, restrictedBefore, treasureBefore);
        PayCastingCardCosts(state, spell.Card, definition, MagicCastingSacrificeCosts.Knows(definition) ? CastingSacrifices(spell) : CastingDiscards(spell), runtime);
        CompleteSpellCast(state,spell.Payer,spell.Card,spell.Origin,runtime);

        runtime.Log($"{spell.Payer} pays {orderedCost.Describe()}.");
        return true;
    }

    private bool ApplyPayment(
        MatchState state,
        DecisionRequest request,
        DecisionAnswer answer,
        IEffectRuntime runtime)
    {
        if (_unpaidSpells.TryGetValue(request.Id, out var spell))
            return PaySpell(state, request, answer, spell, runtime);
        if (SpellbombDrawPaymentEffect.IsQuestion(request.AbilityId))
            return ApplySpellbombPayment(state, request, answer, runtime);
        if (OptionalPaymentEffect.IsQuestion(request.AbilityId))
            return ApplyOptionalPayment(state, request, answer, runtime);
        if (!TryGetOpenPayment(state, request.Id, runtime, out var open))
            return false;

        if (open.Modal is { } modal)
        {
            if (!modal.TryMode(answer, out var mode))
                return false;
            _openPayments.Remove(request.Id);
            state.RemovePendingDecision(request.Id);
            state.RemoveFromStack(open.Entry.Id);
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            open.Context.Log($"Chose '{mode}'.");
            var effects = modal.Modes.Single(candidate => candidate.Id == mode).Effects.Cast<IEffect>();
            ExecuteResolutionEffects(effects.Concat(open.Remaining), open.Context, open.Entry);
            return true;
        }

        var selected = answer.SelectedOptionIds.SingleOrDefault();
        var cost = EffectPaymentCost(open);
        var payment = MagicMana.PaymentOptions(state, open.Payer, cost)
            .FirstOrDefault(candidate => MagicPayment.PaymentId(candidate) == selected);
        var paid = selected != DecisionOptions.Decline;
        if (paid)
        {
            if (payment is null)
                return false;
            MagicMana.Pay(state, open.Payer, cost, payment, runtime);
        }

        _openPayments.Remove(request.Id);
        state.TakePayment(request.Id);
        state.RemovePendingDecision(request.Id);
        state.RecordPaymentAnswer(request.Id, paid);
        open.Effect.Condition.RecordPayment(paid);
        state.RemoveFromStack(open.Entry.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        runtime.Log(paid ? $"Payment: {open.Payer} paid {cost.Describe()}."
            : $"Payment: {open.Payer} did not pay {cost.Describe()}.");
        var branch = paid ? open.Effect.WhenPaid : open.Effect.Inner;
        var remaining = branch is null ? open.Remaining
            : OrderedEffects(new IEffect[] { branch }).Concat(open.Remaining).ToArray();
        ExecuteResolutionEffects(remaining, open.Context, open.Entry);
        return true;
    }

    private void ResolveTopOfStack(MatchState state, IEffectRuntime runtime)
    {
        var entry = state.PopStack();
        if (entry is null)
            return;

        using var splitCharacteristics = EnterSplitResolution(state, entry);
        // CR 802.2a: its targets are checked against the defending player of the ability's attacking creature (DefendingPlayer.For).
        using var defendingPlayer = DefendingPlayer.For(state, entry.Resolution.Source, entry.Resolution.EventController?.Object);
        var sameEquipmentTarget = ConsumeEquipmentTargetLock(state, entry, out var sameEquipmentSource);
        var isEquip = entry.Resolution.Ability.Effects.OfType<EquipEffect>().Any();

        // Drop locks for resolutions that are no longer on the stack, so the table cannot grow past
        // the Aura spells that are actually still waiting to resolve.
        SweepRetiredAuraTargetLocks(state, entry.Resolution.Id);

        if (entry.Countered)
        {
            ForgetAuraTargetLock(entry.Resolution.Id);
            runtime.Log($"'{entry.Description}' is countered and does not resolve.");
            return;
        }
        // CR 901.12c: a planar ability whose "you" is each member of the planar controller's team (MagicRules.PlanechaseTeams.cs).
        if (TryResolvePlanarAbilityForTeam(state, entry, runtime)) return;
        var card = state.Cards.TryGet(entry.SourceCard);
        if (card is null && entry.Kind == StackItemKind.Spell && !IsCopiedChannel(entry) && !IsSpellCopy(entry))
        {
            ForgetAuraTargetLock(entry.Resolution.Id);
            return;
        }

        if (card is not null && TryResolveBestow(state, card, entry, runtime)) return;
        if (TryResolveBasilisk(state, entry, runtime)) return;

        if (entry.Resolution.Ability.Targets is [DividedDamageTargetSpec])
        {
            ResolveDividedDamage(state, entry, runtime);
            return;
        }
        if (UpToTwoGraveyardReturnRecipe.IsProgram(entry.Resolution.Ability))
        {
            ResolveUpToTwoGraveyardReturn(state, entry, runtime);
            return;
        }

        if (TryResolveFailedPairedCreatureDamageTargets(state, entry, runtime)) return;

        // CR 400.7 / 608.2b: a returned physical card is not the originally targeted object.
        // Ordinary locks are bounded to one battlefield-card target and no stack targets.
        var trackedSingleCardTarget = entry.Resolution.Targets.Count == 1
            && entry.Resolution.StackTargets.Count == 0 && _auraTargetLocks.ContainsKey(entry.Resolution.Id);
        var singleStackTarget = entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 1
            && entry.Resolution.Ability.Targets.Count == 1 && entry.Resolution.Ability.Targets[0] is StackTargetSpec;
        var singleChooserTarget = entry.Resolution.Targets.Count == 1 && entry.Resolution.StackTargets.Count == 0
            && entry.Resolution.Ability.Targets.Count == 1
            && entry.Resolution.Ability.Targets[0] is TargetSpec { RequiresChooser: true };
        var singlePlayerTarget = entry.Resolution.Ability.Targets.Count == 1
            && entry.Resolution.Ability.Targets[0] is (PlayerTargetSpec or DamageTargetSpec);
        var colorBoundTrigger = TargetedEntryPrograms.UsesSourceColors(entry.Resolution.Ability);
        if (!AuraTargetsHoldTheirIncarnation(entry.Resolution)
            || (SpellBlastRecipe.IsProgram(entry.Resolution.Ability) && !SpellBlastTargetMatches(state, entry.Resolution.StackTargets, entry.Resolution.ChosenModes))
            || ((entry.Kind == StackItemKind.Spell || entry.Resolution.Ability is TriggeredAbility targeted && TargetedEntryPrograms.IsTargeted(targeted))
                && trackedSingleCardTarget && !colorBoundTrigger
                && HasColorProtectedSpellTarget(state, SpellCardOf(entry), entry.Resolution.Targets,
                    spell: entry.Kind == StackItemKind.Spell))
            || ((colorBoundTrigger || entry.Kind == StackItemKind.ActivatedAbility && UsesSourceProtectionBinding(entry.Resolution.Ability))
                && !SourceProtectionPermitsResolution(state, entry.Resolution))
            || ((trackedSingleCardTarget || singleStackTarget || singleChooserTarget || singlePlayerTarget) && !ValidateTargets(state,
                // An awakened cast's appended land is a real target of the spell (Awaken).
                Awaken.IsChosen(entry.Resolution.ChosenModes) ? [.. entry.Resolution.Ability.Targets, Awaken.LandTarget] : entry.Resolution.Ability.Targets,
                entry.Resolution.Targets, entry.Resolution.StackTargets, entry.Controller,
                // Invigorate's alternative cost names its opponent in this channel; it is not a spell target.
                InvigorateAlt.IsChosen(entry.Resolution.ChosenModes) ? [] : entry.Resolution.PlayerTargets).Accepted))
        {
            ForgetAuraTargetLock(entry.Resolution.Id);
            runtime.Log("The targeted stack item has an illegal target and does not resolve (CR 608.2b).");
            if (entry.Kind == StackItemKind.Spell && card is { Zone.Kind: ZoneKind.Stack })
                runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
            return;
        }
        if (LosesEveryTarget(state, entry))
        {
            runtime.Log("The targeted stack item has no legal targets and does not resolve (CR 608.2b).");
            if (entry.Kind == StackItemKind.Spell && card is { Zone.Kind: ZoneKind.Stack })
                runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
            return;
        }

        // CR 608.3b, by way of 608.2b: a permanent spell whose target is no longer legal does not
        // resolve - it is removed from the stack and put into its owner's graveyard. Checked here,
        // before the effects run, so no part of an Aura can attach to a target that has left; a
        // check inside the attach effect would run after the Aura had already become a permanent.
        // A target that left the battlefield and came back is a different object even when its
        // physical card id is reused (CR 400.7), so the incarnation it was locked to is checked
        // alongside the current enchant-legality.
        if (card is { Zone.Kind: ZoneKind.Stack }
            && entry.Kind == StackItemKind.Spell
            && AuraAttachment.SupportedEnchantTarget(state.Cards.GetDefinition(card.Id)) is not null
            && entry.Resolution.Targets.Count > 0
            && (entry.Resolution.Targets.All(target =>
                    !AuraAttachment.CanTargetHost(state, entry.Controller, target, state.Cards.GetDefinition(card.Id), Teams))
                || !AuraTargetsHoldTheirIncarnation(entry.Resolution)))
        {
            ForgetAuraTargetLock(entry.Resolution.Id);
            runtime.Log($"'{entry.Description}' has an illegal target and doesn't resolve (CR 608.3b).");
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
            return;
        }

        var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
        if (entry.Kind == StackItemKind.TriggeredAbility
            && entry.Resolution.Ability is TriggeredAbility triggered
            && (triggered.Conditions.OfType<ControllerControlsPermanentCondition>().Any(condition => !condition.IsMet(context))
                || triggered.Effects.OfType<InterveningIfGate>().Any(gate => !gate.Holds(this, state, entry.SourceCard))
                || ArrivalNameTriggers.Uses(triggered) && !UniqueArrivalNameHolds(state, entry.Resolution)
                || (RaidEntryRecipe.Source(triggered) is not null || OpponentDiscardEntryRecipe.RequiresRaid(triggered))
                    && !_raidAttackers.Contains(entry.Controller)))
        {
            // CR 603.4: the ability is removed without resolving; it was not countered.
            ForgetAuraTargetLock(entry.Resolution.Id);
            runtime.Log("The intervening-if condition is no longer true; the ability does not resolve.");
            return;
        }
        if (isEquip && (!sameEquipmentTarget || !CanResolveEquipmentTarget(state, entry)))
        {
            runtime.Log("Equip has an illegal target and does not resolve.");
            return;
        }
        if (isEquip && !sameEquipmentSource)
        {
            // CR 113.7a: the ability still resolves, but cannot attach a different source object.
            ExecuteResolutionEffects(Array.Empty<IEffect>(), context, entry);
            return;
        }
        if (IsHowlingMineDraw(entry))
        {
            ResolveHowlingMineDraw(context, entry);
            return;
        }
        if (IsOptionalTriggerDraw(entry))
        {
            BeginOptionalTriggerDrawChoice(context, entry);
            return;
        }
        // CR 902.7: a vanguard ability's program needs this match's certified cards (MagicRules.Vanguard.cs).
        if (VanguardResolutionEffect(entry) is { } vanguard)
        {
            ExecuteResolutionEffects(new IEffect[] { vanguard }, context, entry);
            return;
        }
        // CR 113.7a: a living player's activated or triggered ability is independent of its source.
        // A spell copy resolves the copied card's program with the copy's choices (CR 707.10).
        var effects = card is null
            ? IsSpellCopy(entry) && state.Cards.TryGet(entry.Resolution.Source) is { } copied
                ? _pool.SpellEffectsFor(state, copied, entry.Resolution)
                : new CompositeEffect(entry.Resolution.Ability.Effects.ToArray())
            : _pool.SpellEffectsFor(state, card, entry.Resolution);
        ExecuteResolutionEffects(new IEffect[] { effects }, context, entry);
    }

    // ------------------------------------------------------------------ turn structure

    private void AdvancePhase(MatchState state, IEffectRuntime runtime)
    {
        var next = NextPhase(state.Phase);
        var skipsCombat = TargetPlayerSkipsNextCombatPhasesEffect.SkipsCombat(state);
        // CR 500.8: a pending additional combat phase (followed by an additional main phase) replaces the end of this main phase.
        if (state.Phase == nameof(MagicPhase.PostcombatMain) && AdditionalCombat.Pending(state) > 0)
        {
            state.Player(state.ActivePlayer).Resources.Add(AdditionalCombat.Key, -1);
            next = nameof(MagicPhase.Combat);
            if (skipsCombat)
            {
                // Every combat phase of this turn is skipped, including the additional ones.
                state.Player(state.ActivePlayer).Resources.Set(AdditionalCombat.Key, 0);
                next = nameof(MagicPhase.End);
            }
        }
        // False Peace / Empty City Ruse: every combat phase of this turn is skipped.
        if (next == nameof(MagicPhase.Combat) && skipsCombat)
            next = nameof(MagicPhase.PostcombatMain);
        // CR 106.4: empty the ending step's pools before beginning-step effects can add mana.
        EmptyManaPools(state, runtime);

        if (next == nameof(MagicPhase.Cleanup))
        {
            BeginCleanup(state, runtime);
            return;
        }

        if (next == nameof(MagicPhase.Untap))
        {
            BeginNextTurn(state, runtime);
            return;
        }

        SetPhase(state, next, runtime);
        if (next == nameof(MagicPhase.Draw) && (!state.SkipFirstDraw || state.TurnNumber > 1)
            && !DrawStepRules.SkippedFor(state, state.ActivePlayer)
            && !DrawStepRules.ConsumeSkipNextDraw(state, state.ActivePlayer))
        {
            // CR 504.1 / 103.8a: draw in the draw step, not during untap or upkeep. A face-up
            // "Skip your draw step." permanent means the step happens but no card is drawn (CR 504.2).
            if (!OfferCommanderTurnDrawReplacement(state, runtime) && !OfferDredgeTurnDraw(state, runtime)
                && !OfferIslandSanctuarySkip(state, runtime) && !OfferAbundanceTurnDraw(state, runtime))
                DrawForTurn(state, runtime);
        }
        else if (next == nameof(MagicPhase.Combat) && state.PhaseContext is null)
        {
            state.PhaseContext = new MagicCombatContext
            {
                Current = CombatStep.DeclareAttackers,
                AttackingPlayer = state.ActivePlayer,
            };
            OpenTeamCombat(state, (MagicCombatContext)state.PhaseContext);
        }
    }

    /// <summary>Begins the incoming player's untap step after outgoing cleanup has completed.</summary>
    private void BeginNextTurn(MatchState state, IEffectRuntime runtime)
    {
        _raidAttackers.Clear();
        _damagedPlayers.Clear();
        _dealtDamageToOpponent.Clear();
        ClearTurnFacts(state);
        _drawsThisTurn.Clear();
        _instillUses.Clear();
        _declaredAttacks.Clear();
        MagicTurnDamage.BeginNextTurn(state);
        var previous = state.ActivePlayer;
        // An additional combat phase not taken by the end of its turn is gone (CR 500.8).
        state.Player(previous).Resources.Set(AdditionalCombat.Key, 0);
        state.Player(previous).Resources.Set(ZarielEmblemTriggers.CombatsKey, 0);
        // Time Vault: the incoming player may skip this turn instead, asked before it begins.
        if (OfferTimeVaultSkip(state, runtime)) return;
        state.ActivePlayer = TakeNextTurn(state, runtime);
        state.TurnNumber++;
        TargetPlayerSkipsNextCombatPhasesEffect.BeginTurn(state, runtime, state.ActivePlayer);
        // Power Surge: count each incoming player's untapped lands before the untap step.
        PowerSurgeSnapshot.Capture(state);
        BeginSchemeExtraTurn(state);
        // CR 726.3a: day or night changes as the untap step begins, before anything untaps (not in a skipped one).
        if (!SchemeSkipsUntapStep(state)) DayNight.AtUntap(state, previous, runtime);
        ExpireUndercityGrants(state, state.ActivePlayer);
        BeginPlanarTurn(state, runtime);
        ExpireArchenemyUntilYourNextTurn(state, state.ActivePlayer);
        PlayerProtection.Expire(state, state.ActivePlayer);
        runtime.Log($"Turn {state.TurnNumber}: seat {state.ActivePlayer} to act.");

        // Phase/driver ownership and step collection must see the incoming active player.
        SetPhase(state, nameof(MagicPhase.Untap), runtime);
        UntapAll(state, runtime);
    }

    /// <summary>
    /// Removes every "until end of turn" effect whose turn has ended (CR 514.2).
    /// </summary>
    /// <remarks>
    /// Compared against the turn number rather than cleared wholesale, because a snapshot restored
    /// mid-turn has to bring back an effect that has not expired yet: a rollback to the middle of a
    /// turn where a player had cast a buff would otherwise silently lose it, and the restored match
    /// would look right and behave differently from the one that was rolled back.
    /// </remarks>
    private void ExpireTurnBoundEffects(MatchState state, IEffectRuntime runtime)
    {
        var expired = 0;
        PreventAllCombatDamageUntilEndOfTurnEffect.Expire(state, runtime);
        PreventAllCombatDamageToPlayersThisTurnEffect.Expire(state, runtime);
        PreventCombatDamageByCreaturesWithoutPlusOneCounterThisTurnEffect.Expire(state, runtime);
        PreventCombatDamageByGroupThisTurnEffect.Expire(state, runtime);
        PreventCombatDamageByCreaturesOtherThanTargetThisTurnEffect.Expire(state, runtime);
        GroundBlockRestrictionEffect.Expire(state, runtime);
        LowPowerBlockRestriction.Expire(state, runtime);
        AllCreaturesCantBeBlockedThisTurnEffect.Expire(state, runtime);
        AllCreaturesMustBlockThisTurnEffect.Expire(state, runtime);
        PreventCombatDamageToYouAndControlledCreaturesThisTurnEffect.Expire(state, runtime);
        _turnLandPlayGrants.Clear();
        CamouflageBlockersEffect.Expire(state, runtime);
        ExpireChannelGrants(state, runtime);

        foreach (var permanent in state.Battlefields)
        {
            // CR 514.2: marked damage and until-end-of-turn effects end at cleanup,
            // including on objects that have no turn-bound entries or counters.
            // Switchgrass Grazer: "Damage isn't removed from this creature during cleanup steps."
            // Patient Zero / Uthgardt Fury: static "Damage isn't removed from creatures your opponents control during cleanup steps."
            if (!PerpetualMarks.Has(permanent, PerpetualMarks.DamageStaysKind)
                && !OpponentDamageStaysStatics.Applies(state, permanent))
                permanent.Damage = 0;
            // Current numeric-shield producers last until end of turn, including all-damage shields.
            permanent.PreventedDamage = 0;
            // Temporary text changes (Whim of Volrath) end with the turn they were stamped on.
            permanent.TextReplacements.RemoveAll(entry =>
                entry.Split('@') is [_, var turnText]
                && int.TryParse(turnText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var stampedTurn)
                && stampedTurn <= state.TurnNumber);
            if (permanent.TurnBound.Count == 0 && permanent.StatModifiers.Count == 0
                && permanent.Counters.Count == 0)
                continue;

            // "Until end of turn" control changes end here too, newest first, before the generic sweep drops their records.
            ControlUntilEndOfTurn.End(state, runtime, permanent, (effect, _) => effect.ExpiresOnTurn <= state.TurnNumber);

            // Null heisst "endet nicht an einer Zuggrenze" - das ist eine andere Regel als jede
            // Zahl, kein Platzhalter. Ohne den Null-Zweig fielen dauerhafte Grants bei jedem
            // Zugwechsel weg, weil null > jede Zahl false ist.
            var keep = permanent.TurnBound
                .Where(e => e.ExpiresOnTurn is null || e.ExpiresOnTurn > state.TurnNumber).ToList();

            // The stamp "drawn this turn" is bookkeeping for one card (Sylvan Library): no effect the players know ends with it.
            expired += permanent.TurnBound.Count(e => e.ExpiresOnTurn <= state.TurnNumber
                && !e.Kind.StartsWith(SylvanLibrary.DrawnKindPrefix, StringComparison.Ordinal));
            permanent.TurnBound.Clear();
            permanent.TurnBound.AddRange(keep);

            // <b>Stat modifiers expire here too, and until this line they did not.</b>
            // StatModifier has carried a DurationTurns since it was written, and nothing ever read
            // it - so "gains +1/+1 until end of turn" was a permanent buff wearing a temporary
            // label, and a creature that pumped itself once was that much stronger for the rest of
            // the game. TurnBound and StatModifiers are the same idea in two lists; cleaning one
            // and not the other is how the two drift apart.
            var bleibend = permanent.StatModifiers
                .Where(m => m.Stat == PerpetualPowerAndToughness || m.DurationTurns > state.TurnNumber)
                .ToList();

            expired += permanent.StatModifiers.Count - bleibend.Count;
            permanent.StatModifiers.Clear();
            permanent.StatModifiers.AddRange(bleibend);

            // Stun is consumed by untap replacement (CR 122.1d), never by a legacy expiry stamp.
            var counterBleibend = permanent.Counters
                .Where(c => c.Type == StunCounter || c.ExpiresOnTurn > state.TurnNumber)
                .ToList();

            expired += permanent.Counters.Count - counterBleibend.Count;
            permanent.Counters.Clear();
            permanent.Counters.AddRange(counterBleibend);
        }

        if (expired > 0)
            runtime.Log($"{expired} until-end-of-turn effect(s) end.");
    }

    private string NextPhase(string current)
    {
        var idx = Phases.ToList().IndexOf(current);
        return Phases[(idx + 1) % Phases.Count];
    }

    private void SetPhase(MatchState state, string phase, IEffectRuntime runtime)
    {
        var previous = state.Phase;
        state.Phase = phase;
        runtime.Emit(new PhaseChangedEvent(previous, phase));

        // CR 603: "at the beginning of" triggers are checked the moment a step begins, before
        // anything in it happens. Checking them here rather than at the end of the previous phase is
        // what puts a upkeep trigger before the draw, which is the order a player reads the card in.
        //
        // Only when the step actually changed. Re-entering the same step is not its beginning, and a
        // card that collected twice for one beginning pays twice for one thing - which is how a
        // Black Market, in 14 of the 82 decks, could be made to add six mana for three counters.
        if (previous != phase)
            CollectStepTriggers(state, runtime, phase);

        // Keep the legacy unsupported-step cleanup separate from automatic placement. In particular,
        // untap triggers wait until upkeep's first priority boundary (CR 502.4), not until untap ends.
        ForgetStaleTriggers(state, runtime, phase);

        // Leaving combat must clear the combat context. Keeping it made the next phase look like a
        // combat step, so GetLegalActions offered neither a land drop nor a cast and the game
        // passed priority forever.
        if (state.Phase != nameof(MagicPhase.Combat))
            state.PhaseContext = null;

        if (phase == nameof(MagicPhase.Cleanup))
        {
            state.PriorityPlayer = PlayerId.None;
            state.PriorityChainStart = PlayerId.None;
            state.PriorityPassedTwice = false;
            return;
        }

        if (phase == nameof(MagicPhase.Combat) && _beginningOfCombat)
        {
            BeginCombat(state, runtime);
            return;
        }

        // Each new phase begins with priority for the active player, which also
        // starts a fresh pass chain.
        state.PriorityPlayer = state.ActivePlayer;
        state.PriorityChainStart = state.ActivePlayer;
        state.PriorityPassedTwice = false;
        runtime.Emit(new PhasePriorityStartsEvent(state.ActivePlayer));
    }

    /// <summary>
    /// Fires the "at the beginning of the ..." triggers for a step that has just started.
    /// </summary>
    /// <remarks>
    /// Collect only step triggers. "Your" step means the ability controller's own step;
    /// an ability that watches each player's step can trigger on a different player's turn.
    ///
    /// The triggers are collected and left waiting rather than resolved: CR 603 gives the controller
    /// the choice of when to put the trigger on the stack, and resolving here would take that
    /// choice away in the one place it is most often used - holding an upkeep trigger in reserve to
    /// cast something first.
    /// </remarks>
    private void CollectStepTriggers(MatchState state, IEffectRuntime runtime, string phase)
    {
        // Zariel's emblem counts this turn's combat phases as they begin (reset at BeginNextTurn).
        if (phase == nameof(MagicPhase.Combat))
            state.Player(state.ActivePlayer).Resources.Add(ZarielEmblemTriggers.CombatsKey, 1);
        if (phase == nameof(MagicPhase.Upkeep)) BindEpicCopies(state, runtime);
        if (phase == nameof(MagicPhase.End))
        {
            ExileUnearthed(state, runtime);
            ReturnDashed(state, runtime);
            ExileWarped(state, runtime);
            RemoveImpending(state, runtime);
            SacrificeBlitzed(state, runtime);
            SneakSacrifice.SacrificeDue(state, runtime);
            SlaveSacrifice.SacrificeDue(state, runtime);
            NorrittMustAttackEffect.DestroyDue(state, runtime);
            PutReturnStamp.Sweep(state, runtime);
            ActivationCountSacrificeEffect.SacrificeDue(state, runtime);
            DelayedDestroyTargetEffect.DestroyDue(state, runtime);
            // Puppeteer Clique: the reanimated creature is exiled at its controller's next end step.
            MarkExileAtNextEndStepEffect.ExileDue(state, runtime);
            ExileTopFaceDownUntilEndStepEffect.ReturnDue(state, runtime);
            ReturnFlickered(state, runtime);
            SacrificeDueTokens(state, runtime);
        }
        // CR603.7: collect the registered delayed abilities into the same APNAP batch before
        // priority. Source departure does not turn an ability into an immediate turn action.
        CollectRoyalStep(state, phase);
        CollectPlanarStep(state, phase);
        CollectDelayedDrawTriggers(state, runtime, phase);
        CollectPactTriggers(state, runtime, phase);
        CollectFinalFortuneTriggers(state, runtime, phase);
        CollectBerserkTriggers(state, runtime, phase);
        CollectJourneyTriggers(state, runtime, phase);
        CollectTawnosUpkeep(state, runtime, phase);
        CollectSuspendUpkeep(state, runtime, phase);
        CollectReboundUpkeep(state, runtime, phase);
        AddPrecombatLore(state, runtime, phase);
        // CR 904.9: the archenemy sets a scheme in motion as the precombat main phase begins.
        SetSchemeInMotionAtPrecombatMain(state, runtime, phase);
        CollectSchemeStepTriggers(state, runtime, phase);
        // Uncertified legacy records retain their separate historical executor.
        FireDelayedEffects(state, runtime, phase);

        foreach (var trigger in TriggersOf(phase))
        {
            // The historical draw-phase placeholder on the first duel turn is not a real draw step.
            if (trigger == TriggerType.OnDrawStep && state.SkipFirstDraw && state.TurnNumber == 1) continue;
            foreach (var pending in _triggers.Collect(state, runtime, trigger, $"the beginning of {phase}"))
            {
                if (!BelongsHere(pending.Ability, phase))
                    continue;
                if (trigger == TriggerType.OnTurnEnd && phase == nameof(MagicPhase.Draw) && pending.Ability.Step != phase)
                    continue;
                if (phase == nameof(MagicPhase.Combat) && pending.Ability.Step != nameof(MagicPhase.Combat))
                    continue;

                // "Each opponent's" names every other seat's step, never the controller's own.
                if (state.IsActivePlayer(pending.Controller)
                    && pending.Ability.Text.StartsWith("At the beginning of each opponent's ", StringComparison.Ordinal))
                    continue;
                // "Your" names the captured controller's turn, not every seat's step.
                if (!state.IsActivePlayer(pending.Controller) && (ExactStepTrigger.NamesYourStep(pending.Ability.Text)
                    || pending.Ability.Text.StartsWith("At the beginning of combat on your turn, ", StringComparison.Ordinal)))
                    continue;

                if (BlackViseRecipe.IsTrigger(pending.Ability))
                {
                    var source = state.Cards.Get(pending.Source);
                    if (!BlackViseRecipe.Supports(state.Cards.GetDefinition(source.Id), pending.Ability)) continue;
                    // CR 805.4a: with shared team turns the chosen player's upkeep is the active team's.
                    foreach (var stepPlayer in StepPlayers(state))
                    {
                        if (!BlackViseRecipe.HasChosen(source, stepPlayer)) continue;
                        _waitingTriggers.Add(pending with { EventController = new EventController(stepPlayer, CardInstanceId.None) });
                        runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
                    }
                    continue;
                }

                var mineDraw = HowlingMineRecipe.IsTrigger(pending.Ability);
                if (mineDraw && state.Cards.Get(pending.Source).IsTapped) continue;

                // The step player is a nontarget event participant, not the ability controller.
                // CR 805.4d: an "each player's" step trigger about "that player" triggers once for each active player.
                var stepBound = mineDraw || EachPlayerUpkeep.Source(pending.Ability) is not null || EventPlayer.IsStepPlayer(pending.Ability);
                var auraBound = AuraUpkeepTrigger.Is(pending.Ability);
                foreach (var bound in stepBound || auraBound
                             ? (auraBound ? [AuraStepPlayer(state, pending.Source)] : StepPlayers(state))
                                 .Select(stepPlayer => pending with { EventController = new(stepPlayer, CardInstanceId.None) })
                             : [pending])
                {
                    _waitingTriggers.Add(CaptureCounterSource(state, bound));
                    runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
                }
            }
        }
        // Emblems (CR 114): "At the beginning of your <step>, ..." emblems fire on their owner's
        // steps from the command zone, collected like a permanent's own step triggers.
        foreach (var trigger in TriggersOf(phase))
            foreach (var owner in state.Players.Where(player => !player.HasLost && state.IsActivePlayer(player.Id)).Select(player => player.Id).ToArray())
                foreach (var emblemId in state.Zone(ZoneId.Of(ZoneKind.CommandZone, owner)).Order.ToArray())
                {
                    var emblemDef = state.Cards.GetDefinition(emblemId);
                    if (!Emblems.IsEmblem(emblemDef)) continue;
                    foreach (var ability in _pool.GetTriggeredAbilities(emblemDef)
                                 .Where(ability => ability.Trigger == trigger && ability.Step == phase
                                     && ExactStepTrigger.NamesYourStep(ability.Text)
                                     && ExactStepTrigger.Supports(emblemDef, ability)))
                    {
                        _waitingTriggers.Add(new TriggerEngine.Pending
                        {
                            Id = FormattableString.Invariant($"{ability.Trigger}:{emblemId}:{_triggers.NextSequence++}"),
                            Ability = ability, Source = emblemId, Controller = owner, Reason = $"the beginning of {phase}",
                        });
                        runtime.Log($"{owner} has a waiting trigger: {ability.Name}");
                    }
                }
        // Emblems (CR 114): "At the end of the first combat phase on your turn, ..." (Zariel)
        // fire as the first combat phase ends (the postcombat main phase begins only from
        // combat, and the combats-this-turn count says this was the first).
        if (phase == nameof(MagicPhase.PostcombatMain)
            && state.Player(state.ActivePlayer).Resources[ZarielEmblemTriggers.CombatsKey] == 1)
            foreach (var owner in state.Players.Where(player => !player.HasLost && state.IsActivePlayer(player.Id)).Select(player => player.Id).ToArray())
                foreach (var emblemId in state.Zone(ZoneId.Of(ZoneKind.CommandZone, owner)).Order.ToArray())
                {
                    var emblemDef = state.Cards.GetDefinition(emblemId);
                    if (!Emblems.IsEmblem(emblemDef)) continue;
                    foreach (var ability in _pool.GetTriggeredAbilities(emblemDef)
                                 .Where(ability => ZarielEmblemTriggers.Supports(emblemDef, ability)))
                    {
                        _waitingTriggers.Add(new TriggerEngine.Pending
                        {
                            Id = FormattableString.Invariant($"{ability.Trigger}:{emblemId}:{_triggers.NextSequence++}"),
                            Ability = ability, Source = emblemId, Controller = owner, Reason = "the end of the first combat phase",
                            Targets = ability.Targets,
                        });
                        runtime.Log($"{owner} has a waiting trigger: {ability.Name}");
                    }
                }
    }

    /// <summary>
    /// Collects the triggers a permanent's arrival causes, and nothing else (CR 603.6).
    /// </summary>
    /// <remarks>
    /// <para>
    /// "When this creature enters the battlefield" is an event, not a step, and collecting it with
    /// the step triggers would fire it at the beginning of a phase - which is a card that does
    /// something at a time the rules do not say, and does it repeatedly.
    /// </para>
    /// <para>
    /// Until this existed the engine had no place at which an enter trigger could fire at all:
    /// <see cref="TriggerType.OnEnterBattlefield"/> was produced by the interpreter and read by
    /// nothing, so Solemn Simulacrum, Eternal Witness and every other card with an entry trigger
    /// entered the battlefield and did nothing about it. A card that enters and does nothing is the
    /// most ordinary and least visible way a card can be broken.
    /// </para>
    /// <para>
    /// Collected on arrival and not resolved here: the trigger goes onto the waiting list, and the
    /// controller puts it on the stack when they choose to (CR 603.4). A permanent that resolves
    /// its own entry trigger is a permanent that resolves before its controller can react to it.
    /// </para>
    /// </remarks>
    private void CollectEntryTriggers(MatchState state, CardInstanceId permanent, IEffectRuntime runtime)
    {
        CollectEntryWatchers(state, permanent, runtime);
        var card = state.Cards.Get(permanent);
        // CR 708.2a: the concealed current creature does not have its printed entry abilities.
        if (card.IsFaceDown) return;
        // Blood Moon: a nonbasic land has lost its abilities, entry triggers included.
        if (BloodMoonStatics.Affects(state, card)) return;
        // Titania's Song: an animated artifact has lost all its abilities, entry triggers included.
        if (TitaniaSongStatics.Applies(state, card)) return;
        // Torpor Orb: a creature's entry causes no abilities to trigger.
        if (TorporOrbStatics.Suppresses(state, card)) return;

        var definition = state.Cards.GetDefinition(permanent);
        ResolveStaticEntryKeywordGrants(state, card, definition, runtime);
        if (AnimateDeadRecipe.Matches(definition))
        {
            CollectAnimateDeadEntry(state, permanent, runtime);
            return;
        }
        foreach (var ability in _pool.GetTriggeredAbilities(definition))
        {
            // Qualify the event, not resolution: tapping the land later does not undo its trigger.
            if (ability.Trigger != TriggerType.OnEnterBattlefield || EntryWatcher.IsWatcher(ability) || EntryTokenLandRecipe.Knows(definition.Name)
                && !EntryTokenLandRecipe.FiresOnEntry(definition, ability, card.IsTapped)
                || definition.Name == IdyllicGrangeRecipe.Name && (card.IsTapped || !IdyllicGrangeRecipe.Supports(definition, ability))
                || UntappedGraveyardTopLandRecipe.Knows(definition.Name)
                    && (card.IsTapped || !UntappedGraveyardTopLandRecipe.Supports(definition, ability))
                || OptionalCreatureTapRecipe.Knows(definition.Name) && !OptionalCreatureTapRecipe.Supports(definition, ability)
                || EntryCreatureAdjustmentRecipe.Knows(definition.Name) && !EntryCreatureAdjustmentRecipe.Supports(definition, ability)
                || EntryTeamBoostRecipe.Knows(definition.Name) && !EntryTeamBoostRecipe.Supports(definition, ability)
                || EntryOtherCreatureCountersRecipe.Knows(definition.Name) && !EntryOtherCreatureCountersRecipe.Supports(definition, ability)
                || EntryGroupUntapRecipe.Knows(definition.Name) && !EntryGroupUntapRecipe.Supports(definition, ability)
                || EntrySurveilOneCreatureRecipe.Knows(definition.Name) && !EntrySurveilOneCreatureRecipe.Supports(definition, ability)
                || EntrySeekRecipe.Knows(definition.Name) && !EntrySeekRecipe.Supports(definition, ability)
                || EntrySelfMillRecipe.Knows(definition.Name) && !EntrySelfMillRecipe.Supports(definition, ability)
                || EntryPlayerMillRecipe.Knows(definition.Name) && !EntryPlayerMillRecipe.Supports(definition, ability)
                || EntryLifeChangeRecipe.Knows(definition.Name) && !EntryLifeChangeRecipe.Supports(definition, ability)
                || EntryLifeDrawRecipe.IsCandidate(definition.Name, definition.SetCode) && !EntryLifeDrawRecipe.Supports(definition, ability)
                || EntryLootRecipe.Knows(definition.Name) && !EntryLootRecipe.Supports(definition, ability)
                || EntryRummageRecipe.Knows(definition.Name) && !EntryRummageRecipe.Supports(definition, ability)
                || EntryExploreRecipe.Knows(definition.Name) && !EntryExploreRecipe.Supports(definition, ability)
                || EntryOneDamageRecipe.Knows(definition.Name) && !EntryOneDamageRecipe.Supports(definition, ability)
                || RaidEntryRecipe.Knows(definition.Name) && (!_raidAttackers.Contains(card.Controller) || !RaidEntryRecipe.Supports(definition, ability))
                || OpponentDiscardEntryRecipe.Knows(definition.Name) && (!OpponentDiscardEntryRecipe.Supports(definition, ability)
                    || OpponentDiscardEntryRecipe.RequiresRaid(ability) && !_raidAttackers.Contains(card.Controller))
                || CreatureEntryCountDrawRecipe.Knows(definition.Name) && !CreatureEntryCountDrawRecipe.Supports(definition, ability))
                continue;

            var pending = _triggers.Collect(state, runtime, TriggerType.OnEnterBattlefield, "entering the battlefield")
                .FirstOrDefault(p => p.Ability == ability && p.Source == permanent);

            if (pending is null)
                continue;

            // A non-cast Guard arrival changes the public trigger label before it can resolve.
            if (EntryLibrarySearchRecipe.GuardSource(ability) is not null)
                runtime.RequireReplayRepairRevision();
            // Entry-trigger doubling (Yarok): one additional copy per doubler controlled.
            for (var copy = 0; copy <= EntryTriggerDoubling.CountFor(state, card.Controller, permanent); copy++)
            {
                var toAdd = copy == 0 ? pending
                    : pending with { Id = FormattableString.Invariant($"{pending.Ability.Trigger}:{permanent}:{_triggers.NextSequence++}") };
                _waitingTriggers.Add(CaptureCounterSource(state, toAdd));
                runtime.Log($"{card.Controller} has a waiting trigger: {ability.Name}");
            }
        }
    }

    /// <summary>
    /// "Creatures you control have ..." is modeled as a one-shot keyword stamp on entry (CR 300.7,
    /// this engine's interpretation): resolve the static ability's GrantKeywordOnEnteredEffect.
    /// </summary>
    private void ResolveStaticEntryKeywordGrants(MatchState state, CardInstance card, CardDefinition definition, IEffectRuntime runtime)
    {
        foreach (var ability in _pool.GetAbilities(definition))
        {
            if (ability is not StaticAbility staticAbility) continue;
            if (staticAbility.Effects.Count == 0 || !staticAbility.Effects.All(e => e is GrantKeywordOnEnteredEffect)) continue;
            var resolution = new AbilityResolution(default, staticAbility, card.Id, card.Controller,
                Array.Empty<CardInstanceId>(), Array.Empty<string>(), Array.Empty<StackItemId>(), Array.Empty<PlayerId>());
            var ctx = new EffectContext(state, card.Controller, resolution, runtime);
            foreach (var effect in staticAbility.Effects.OfType<GrantKeywordOnEnteredEffect>())
                effect.Resolve(ctx);
        }
    }

    // CR 603.6a: every permanent already on the battlefield (and the arriving one, for "a creature enters") sees the arrival;
    // a face-down creature is still a creature that entered.
    private void CollectEntryWatchers(MatchState state, CardInstanceId permanent, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(permanent) is not { Zone.Kind: ZoneKind.Battlefield } entering) return;
        // Turn fact for "you had another creature enter ... this turn" (Saddled Rimestag): the
        // entering creature is marked and its controller's entry count for the turn grows.
        if (entering.IsFaceDown || HasCurrentType(state, permanent, MagicCardTypes.Creature))
        {
            var enteredMark = new TurnBoundEffect(InterveningIfGate.EnteredThisTurnKind, null, state.TurnNumber);
            if (!entering.TurnBound.Contains(enteredMark)) entering.TurnBound.Add(enteredMark);
            // The turn this object last entered as a creature, kept past the turn (Ephara: "another creature ... last turn").
            entering.Tags.RemoveWhere(tag => tag.StartsWith(InterveningIfGate.EnteredAsCreatureTurnPrefix, StringComparison.Ordinal));
            entering.Tags.Add(InterveningIfGate.EnteredAsCreatureTurnPrefix + state.TurnNumber.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var controller = state.Player(entering.Controller);
            controller.Resources.Set(InterveningIfGate.CreatureEntriesTurnKey,
                controller.Resources[InterveningIfGate.CreatureEntriesTurnKey] + 1);
        }
        // Cloudspire Coordinator counts Mounts and Vehicles entering this turn the same way.
        if (HasCurrentSubtype(state, permanent, "Mount") || HasCurrentType(state, permanent, "Vehicle"))
        {
            var controller = state.Player(entering.Controller);
            controller.Resources.Set(InterveningIfGate.MountVehicleEntriesTurnKey,
                controller.Resources[InterveningIfGate.MountVehicleEntriesTurnKey] + 1);
        }
        // CR 722.2a: a permanent that enters prepared creates a copy of its prepare spell in exile.
        if (PrepareSpells.EntersPrepared(state.Cards.GetDefinition(entering.DefinitionId)))
            PrepareSpells.BecomePrepared(state, runtime, entering, _pool);
        // Torpor Orb: a creature's entry causes no abilities to trigger, watchers included.
        if (TorporOrbStatics.Suppresses(state, entering)) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnEnterBattlefield, "a creature entered the battlefield",
                     [permanent], include: (_, ability) => EntryWatcher.IsWatcher(ability) || GroupEntryTriggers.IsWatcher(ability)))
        {
            // Graft names "that creature": the arriving object is the trigger object (CR 702.58a).
            // Guardian Project's intervening "if" checks the arriving object again on resolution (ArrivalNameTriggers).
            var watched = pending.Ability is TriggeredAbility ability && (Graft.IsGraft(ability) || ArrivalNameTriggers.Uses(ability))
                ? pending with { TriggerObject = new(permanent, IncarnationOf(permanent)) }
                : EntryWatcher.ActsOnArrival(pending.Ability)
                ? pending with { EventController = new EventController(state.Cards.Get(permanent).Controller, permanent) } : pending;
            // Entry-trigger doubling (Yarok) applies to watched entry triggers too.
            for (var copy = 0; copy <= EntryTriggerDoubling.CountFor(state, pending.Controller, permanent); copy++)
            {
                var toAdd = copy == 0 ? watched
                    : watched with { Id = FormattableString.Invariant($"{watched.Ability.Trigger}:{watched.Source}:{_triggers.NextSequence++}") };
                _waitingTriggers.Add(CaptureCounterSource(state, toAdd));
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
        }
    }

    /// <summary>The trigger a step corresponds to, or null when nothing happens at its start.</summary>
    private static TriggerType? StepTriggerOf(string phase) => phase switch
    {
        nameof(MagicPhase.Untap) => TriggerType.OnUntapStep,
        nameof(MagicPhase.Upkeep) => TriggerType.OnTurnStart,
        _ => null,
    };

    /// <summary>Every trigger the engine fires at the start of a step, paired with that step.</summary>
    /// <remarks>
    /// A step can carry more than one trigger, and the pairing matters: a trigger that says "at the
    /// beginning of your upkeep" belongs to the upkeep step, and firing it when the untap step begins
    /// would give the card a turn early. Collected per step rather than once per turn, so a card
    /// that says "at the beginning of each player's end step" is not fired in someone's upkeep.
    /// </remarks>
    private IReadOnlyList<TriggerType> TriggersOf(string phase) => phase switch
    {
        nameof(MagicPhase.Untap) => new[] { TriggerType.OnUntapStep },
        nameof(MagicPhase.Upkeep) => new[] { TriggerType.OnTurnStart },
        // "At the beginning of your/each player's draw step" is recorded as OnTurnEnd with the Draw step (StepTriggerOf).
        nameof(MagicPhase.Draw) => new[] { TriggerType.OnDrawStep, TriggerType.OnTurnEnd },
        nameof(MagicPhase.End) => new[] { TriggerType.OnTurnEnd },

        // "At the beginning of your precombat main phase" is a step trigger, and the two main phases
        // collect none at all - so a card that says it did nothing, forever. Black Market (14 of the
        // 82 decks) is exactly that card: a mana engine that produces nothing.
        //
        // OnTurnEnd, because that is what the interpreter records for these steps. A type invented
        // per step would mean a fifth of the trigger types are "the beginning of a step" wearing
        // different names; the step the ability names is what separates them, and BelongsHere does
        // that.
        nameof(MagicPhase.PrecombatMain) => new[] { TriggerType.OnTurnEnd },
        nameof(MagicPhase.PostcombatMain) => new[] { TriggerType.OnTurnEnd },
        // Beginning of combat: only abilities that name the combat step (combat damage triggers share the type, not the step).
        nameof(MagicPhase.Combat) => new[] { TriggerType.OnCombatDamageDealt },
        _ => Array.Empty<TriggerType>(),
    };

    /// <summary>True when a trigger belongs in this step.</summary>
    /// <remarks>
    /// The step the ability names wins over the step that has begun. Without this a card that says
    /// "at the beginning of your upkeep" would fire in whichever step happened to share its trigger
    /// type, and the engine would move a draw a whole step earlier than the card says.
    /// </remarks>
    private static bool BelongsHere(TriggeredAbility ability, string phase) =>
        ability.Step.Length == 0 || ability.Step == phase;

    /// <summary>
    /// Empties both players' mana pools (CR 106.4).
    /// </summary>
    /// <remarks>
    /// The rule number moved: the "empties at the end of each step and phase" sentence used to be
    /// cited as 202.2, which is now the mana-cost section. 106.4 is where the sentence lives in the
    /// 2022, 2024, 2025 and 2026 Comprehensive Rules, word for word identical in all of them.
    /// </remarks>
    private void EmptyManaPools(MatchState state, IEffectRuntime runtime, bool endOfTurn = false)
    {
        foreach (var player in state.Players)
            MagicMana.EmptyAllPools(state, player.Id, runtime, endOfTurn);
    }

    /// <summary>Applies the incoming controller's untap step through the common runtime.</summary>
    // Phasing (CR 702.26b): before untapping, each permanent with phasing its active
    // controller controls phases in or out; attachments phase with their host (702.26g).
    private static void TogglePhasing(MatchState state, IEffectRuntime runtime, IReadOnlyList<PlayerId> actives)
    {
        var toggling = new HashSet<CardInstanceId>();
        foreach (var card in state.Battlefields.Where(card => actives.Contains(card.Controller)).ToArray())
        {
            if (HasBlockingKeyword(state, card, MagicKeywords.Phasing))
                card.PhasedOut = !card.PhasedOut;
            else if (card.PhasedOut)
                card.PhasedOut = false; // phased out by an effect: phases back in now (CR 702.26b)
            else continue;
            toggling.Add(card.Id);
            runtime.Log(card.PhasedOut
                ? $"{state.Cards.GetDefinition(card.Id).Name} phases out."
                : $"{state.Cards.GetDefinition(card.Id).Name} phases in.");
        }
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var card in state.Battlefields)
            {
                if (card.AttachedTo is { } host && toggling.Contains(host) && !toggling.Contains(card.Id))
                {
                    card.PhasedOut = state.Cards.Get(host).PhasedOut;
                    toggling.Add(card.Id);
                    changed = true;
                }
            }
        }
    }

    private void UntapAll(MatchState state, IEffectRuntime runtime)
    {
        var active = state.ActivePlayer;
        // CR 502.3 / 805.4a: every active player untaps; with shared team turns that is the whole team.
        var actives = state.ActivePlayers;
        var playerKeys = actives.Select(NextUntapRestriction.PlayerKey).ToArray();
        var battlefield = state.Battlefields.ToList();
        // "Players skip their untap steps." (Stasis) / "Untap all permanents you control during each other player's untap step."
        if (SkipSchemeUntapStep(state, actives)) return;
        var skipped = UntapStepRules.Skipped(state);
        // Phasing (CR 702.26b): phasing happens before untapping, and only in a taken untap step.
        if (!skipped) TogglePhasing(state, runtime, actives);
        var alsoUntapping = skipped ? new HashSet<PlayerId>() : UntapStepRules.AlsoUntapping(state, active);
        // CR 502.2: select which permanents can untap before performing any of the untaps.
        // Winter Orb: no player untaps more than one land this untap step.
        var winterOrb = battlefield.Any(source => WinterOrbStatics.IsActiveSource(state, source));
        var landsUntappedThisStep = new Dictionary<PlayerId, int>();
        // Smoke: no player untaps more than one creature this untap step.
        var smoke = battlefield.Any(source => SmokeStatics.IsActiveSource(state, source));
        var creaturesUntappedThisStep = new Dictionary<PlayerId, int>();
        var restrictedByMeekstone = battlefield.Any(source => MeekstoneRecipe.IsActiveSource(state, source))
            ? battlefield.Where(card => actives.Contains(card.Controller) && card.IsTapped
                && HasCurrentType(state, card.Id, MagicCardTypes.Creature) && PowerOf(state, card) >= 3)
                .Select(card => card.Id).ToHashSet()
            : null;
        foreach (var card in battlefield)
        {
            // The designated player's next step satisfies the duration even if the permanent is
            // already untapped or no longer controlled by them.
            var restricted = false;
            if (card.TurnBound.Count != 0)
                foreach (var playerKey in playerKeys)
                    restricted |= NextUntapRestriction.Consume(card, playerKey);
            if (!actives.Contains(card.Controller))
            {
                if (card.IsTapped && (alsoUntapping.Contains(card.Controller) || !skipped && OthersUntapStep.Untaps(state, card, active))) runtime.Untap(card.Id);
                continue;
            }
            var skipsControllersUntap = card.TurnBound.Count != 0 && SkipTargetsNextUntapEffect.Consume(card);
            // CR 502.3: "It doesn't untap ... for as long as Ice Floe remains tapped." The mark carries
            // the freezing source's id and lapses the untap step after that source untaps or leaves.
            if (card.IsTapped && FreezeWhileSourceTappedEffect.IsFrozen(state, card)) continue;
            // "Those creatures don't untap ... for as long as you control Shipbreaker Kraken." (ControlLockedTap).
            if (card.IsTapped && ControlLockedTap.IsLocked(state, card)) continue;
            // CR 302.6 is about continuous control at turn start, not successful untapping.
            card.HasSummoningSickness = false;
            if (skipped || restricted || skipsControllersUntap || restrictedByMeekstone?.Contains(card.Id) == true) continue;
            if (card.IsTapped && GenericAura.KeepsTapped(state, card)) continue;
            // CR 502.3: this static restriction keeps the permanent out of the turn-based
            // untap event. An untap spell still works, and a skipped untap cannot spend stun.
            if (card.IsTapped && HasPrintedAbilities(card) && DepletionLandRecipe.PayableCounter(card) is not null
                && IceAgeDepletionLandRecipe.Accept(_pool, state.Cards.GetDefinition(card.Id))) continue;
            if (card.IsTapped && !card.IsFaceDown && state.Cards.GetDefinition(card.Id) is { } definition
                && MonolithArtifactRecipe.Knows(definition.Name) && MonolithArtifactRecipe.Accept(_pool, definition)) continue;
            // CR 502.3: "~ doesn't untap during your untap step."
            if (card.IsTapped && !card.IsFaceDown && HasPrintedAbilities(card) && DoesNotUntapSentence.Has(state.Cards.GetDefinition(card.Id))) continue;
            // CR 502.3: "You may choose not to untap ~ during your untap step." (storage lands).
            if (card.IsTapped && !card.IsFaceDown && HasPrintedAbilities(card)
                && OptionalUntapChoice.HasLine(state.Cards.GetDefinition(card.Id)))
            {
                OptionalUntapChoice.Offer(state, runtime, card);
                continue;
            }
            if (winterOrb && card.IsTapped && HasCurrentType(state, card.Id, MagicCardTypes.Land))
            {
                var untapped = landsUntappedThisStep.GetValueOrDefault(card.Controller);
                if (untapped >= 1) continue;
                landsUntappedThisStep[card.Controller] = untapped + 1;
            }
            if (smoke && card.IsTapped && HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            {
                var untapped = creaturesUntappedThisStep.GetValueOrDefault(card.Controller);
                if (untapped >= 1) continue;
                creaturesUntappedThisStep[card.Controller] = untapped + 1;
            }
            runtime.Untap(card.Id);
        }
    }

    /// <summary>CR 122.1d replaces any actual untap of a stunned permanent, not only its untap step.</summary>
    public bool TryReplaceUntap(MatchState state, IEffectRuntime runtime, CardInstanceId id)
    {
        var card = state.Cards.Get(id);
        if (!card.IsTapped || card.Zone.Kind != ZoneKind.Battlefield)
            return false;
        var counter = card.Counters.FirstOrDefault(c => c.Type == StunCounter && c.Amount > 0);
        if (counter is null)
            return false;

        // Multiple counters create one replacement: remove one, without retrying this event.
        counter.Add(-1);
        if (counter.Amount == 0)
            card.Counters.Remove(counter);
        // This public replacement log must not disclose a face-down permanent's definition.
        runtime.Log("A permanent removes one stun counter instead of untapping.");
        return true;
    }

    /// <summary>Counter type name for the untap replacement in CR 122.1d.</summary>
    public const string StunCounter = "stun";

    // ------------------------------------------------------------------ combat

    /// <summary>
    /// The tax a player charges for being attacked, if any card of theirs charges one.
    /// </summary>
    /// <remarks>
    /// Read from the permanents on the battlefield rather than from a rule table, because the tax is
    /// a printed sentence on a card the player chose to play: Propaganda says it, and so does any
    /// card nobody has heard of that says it. Under CR 508.1h every applicable requirement
    /// contributes to the total: Propaganda and Ghostly Prison together charge {4} per creature.
    /// </remarks>
    private static AttackTaxRule? AttackTaxOf(MatchState state, PlayerId defender)
    {
        var perCreature = 0;

        foreach (var permanent in state.Battlefields)
        {
            if (permanent.Controller != defender)
                continue;

            var def = state.Cards.GetDefinition(permanent.Id);
            var rule = OracleInterpreter.ReadAttackTax(def.OracleText);

            if (rule is null)
                continue;

            // A card that has left the battlefield's effect stops charging: the tax is a property of
            // the card being there, and a rule that kept charging after Propaganda was destroyed
            // would be a rule nobody could see and nobody could escape.
            // Independent requirements add; satisfying the largest alone does not pay the others.
            perCreature = checked(perCreature + rule.PerCreature);
        }

        return perCreature == 0 ? null : new AttackTaxRule(perCreature);
    }

    private void DeclareAttackers(MatchState state, DeclareAttackersAction action, IEffectRuntime runtime)
    {
        var combat = (MagicCombatContext)state.PhaseContext!;
        var defender = DeclaredDefender(state, combat, action);
        // CR 802.3: the defending player of record and, for an attack on several players, the player of each creature.
        var multiplayer = MultiplayerAttackOf(state, combat, action);
        if (multiplayer is { } aimed) defender = aimed.Defender;
        var split = multiplayer?.Split;
        // CR 508.1d: a tax on attacking is paid as the attackers are declared, before anything is
        // tapped and before the defending player learns who is coming. Propaganda and Ghostly Prison
        // charge {2} per attacking creature, and a player who cannot pay simply does not attack -
        // the attack is refused, not the creatures removed afterwards.
        // CR 805.10b: a team's attack on a player who charges a tax is refused when it is validated.
        var tax = action.Attackers.Count == 0 || combat.AttackingTeam is not null || split is not null ? null
            : AttackTaxOf(state, defender);
        // CR 508.1h / 802.3a: an attack on several players pays the tax of every player it attacks.
        var splitDue = split is null ? 0 : MultiplayerAttackTax(state, split);

        if ((tax is not null || splitDue > 0) && action.Attackers.Count > 0)
        {
            var due = split is not null ? splitDue : tax!.CostFor(action.Attackers.Select(id => state.Cards.Get(id)).ToList());
            var cost = new MagicMana.ManaCost(due, Array.Empty<MagicColors>());

            if (MagicMana.CanPay(state, action.Player, cost) is { } problem)
            {
                runtime.Log($"{action.Player} cannot attack: {problem} The attack tax is {due} mana.");
                return;
            }

            // Paid immediately and in full. A tax the player could pay in instalments across two
            // turns would be a different card, and one that could be paid from mana produced by the
            // attack itself would not be a tax at all.
            // The payment is the player's, exactly as for a spell (CR 202.3b): an action that
            // carries one spends what the player chose, and an action without one - an old
            // replay, a client that has not asked yet - falls back to the first option, which is
            // the same mana the old fixed order took from a single-colour pool.
            var taxPayment = action.ChosenPayment.Count > 0
                ? MagicCardPool.Auswahl(state, action.Player, cost, action.ChosenPayment)
                : MagicMana.FirstPayment(state, action.Player, cost);

            MagicMana.Pay(state, action.Player, cost, taxPayment, runtime);
            if (split is not null)
                runtime.Log($"{action.Player} pays {due} mana to attack several players.");
            else
                runtime.Log($"{action.Player} pays {due} mana to attack {(_beginningOfCombat || multiplayer is not null && !action.Defender.IsValid ? defender : action.Defender)}.");
        }

        // CR 702.171: saddle taps are made as attackers are declared, before attackers tap.
        if (action.SaddleTaps is { Count: > 0 } saddleTaps)
            foreach (var tap in saddleTaps)
            {
                foreach (var rider in tap.Tapped) runtime.Tap(rider);
                Saddle.MarkSaddled(state, runtime, tap.Mount, tap.Tapped);
                CollectSaddledTriggers(state, runtime, tap.Mount);
            }

        // CR 702.148: enlist taps are made as attackers are declared, before attackers tap.
        if (action.EnlistTaps is { Count: > 0 } enlistTaps)
            foreach (var tap in enlistTaps)
                Enlist.Apply(state, runtime, tap);

        // CR 701.43: exerting is chosen as attackers are declared; "Whenever you exert a creature" once per creature.
        foreach (var _ in Exert.Apply(state, runtime, action))
            OnPlayerAction(state, action.Player, Exert.Action, runtime);

        state.PhaseContext = new MagicCombatContext
        {
            Current = CombatStep.BeforeBlockersPriority,
            NoAttackersDeclared = action.Attackers.Count == 0,
            AttackingPlayer = action.Player,
            Attackers = action.Attackers.ToList(),
            AttackBands = action.AttackBands is { Count: > 0 } bands ? bands.Select(band => band.ToList()).ToList() : null,
            AttackedPermanents = action.AttackedPermanents is { Count: > 0 } aimedPermanents
                ? aimedPermanents.ToDictionary(entry => entry.Attacker.Value, entry => entry.Permanent.Value) : null,

            DefendingPlayer = defender,
        };
        // CR 805.10b: a team's attack keeps its teams and the defending player of each attacker.
        RecordTeamAttack(state, (MagicCombatContext)state.PhaseContext, combat, action);
        // CR 802.3: an attack on several players keeps the player each creature attacks.
        RecordMultiplayerAttack((MagicCombatContext)state.PhaseContext, split);

        // Only a completed, nonempty declaration counts. Leaving combat or taking no damage does not undo it.
        // With shared team turns each player whose creature attacks has attacked (CR 805.10a).
        foreach (var attackerId in action.Attackers)
            _raidAttackers.Add(state.Cards.Get(attackerId).Controller);
        foreach (var id in action.Attackers)
        {
            var card = state.Cards.Get(id);
            var def = state.Cards.GetDefinition(id);
            _declaredAttacks[id] = IncarnationOf(id);
            card.TurnBound.Add(new TurnBoundEffect(AttackedThisTurnCondition.Kind, null, state.TurnNumber));
            if (!card.IsFaceDown && PrintedRestrictions.CannotAttackIfAttackedDuringYourLastTurn(def.OracleText, def.Name))
                card.TurnBound.Add(new TurnBoundEffect("magic.attacked-during-your-last-turn", null, state.TurnNumber + 3));
            card.IsAttacking = true;
            card.HasBeenBlocked = false;
            card.BlockedBy.Clear();
            card.AttackingPlayer = action.Player;
            // CR 702.20b: only the attack's tap is skipped, not tap costs or other tap effects.
            var hasVigilance = SelfAnimation.HasNoAbilities(card)
                ? SelfAnimation.GrantedAfterNoAbilities(card, MagicKeywords.Vigilance)
                : !card.IsFaceDown && state.Cards.GetDefinition(id).HasKeyword(MagicKeywords.Vigilance)
                    || card.HasGranted(MagicKeywords.Vigilance) || AuraAttachment.GrantsVigilance(state, id)
                    || StaticCreatureGrants.GrantsKeyword(state, card, MagicKeywords.Vigilance)
                    || AuraAttachment.GrantsKeyword(state, id, MagicKeywords.Vigilance)
                    || EquipmentAttachment.GrantsKeyword(state, id, MagicKeywords.Vigilance);
            if (!hasVigilance)
                runtime.Tap(id);
            runtime.Emit(new CreatureAttacksEvent(card.Controller, id));
        }

        // CR 603.6b: "Whenever a creature attacks". Gefeuert hier und nicht spaeter, weil dies der
        // Moment ist, an dem die Tatsache entsteht - die Angreifer stehen im Feld, die
        // Verteidiger-Zone ist noch nicht erreicht, und ein spaeterer Sammler muesste sich die
        // Erklaerung merken. Genau das macht die Exalted-Pruefung unterhalb auch, und die zweite
        // Kopie waere ein zweiter Ort, an dem die Erklaerung verloren gehen kann.
        if (action.Attackers.Count > 0)
        {
            foreach (var pending in _triggers.Collect(
                state, runtime, TriggerType.OnAttacks, $"{action.Player} attacks", action.Attackers))
            {
                // Per-attacker watchers (Jandor) are collected once per attacker below, with that
                // attacker as the event object; collecting them here too would fire them twice.
                if (pending.Ability.Conditions is [SaddledCreatureAttackCondition]) continue;
                // Kazuul's attack trigger is collected per attacker below (its payer is the attacker).
                if (pending.Ability.Conditions is [KazuulAttackCondition]) continue;
                // Windreader Sphinx's flying-attacker trigger is likewise collected per attacker below.
                if (pending.Ability.Conditions is [FlyingAttackerCondition]) continue;
                // Aradesh's enlisted-attacker watcher is collected per attacker below (its payoff names that attacker).
                if (pending.Ability.Conditions is [EnlistedAttackerCondition]) continue;
                // Benalish Knight-Counselor's enlist boon is likewise collected per attacker below.
                if (pending.Ability.Conditions is [EnlistedSelfCondition]) continue;
                if (AngelicGuardianRecipe.TriggerSource(pending.Ability) is not null
                    && state.PhaseContext is MagicCombatContext declaration)
                    declaration.DeclaredAttackIncarnations ??= action.Attackers.ToDictionary(id => id.Value, IncarnationOf);
                // "Whenever an opponent attacks you ..., that player ...": the attacking player is the event player.
                if (pending.Ability.Conditions is [OpponentAttacksYouCondition])
                {
                    _waitingTriggers.Add(pending with { EventController = new EventController(action.Player, CardInstanceId.None) });
                    runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
                    continue;
                }
                _waitingTriggers.Add(CaptureCounterSource(state, pending));
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
            // "Whenever a creature you control attacks, it ...": one trigger per attacking creature, which is its event object.
            foreach (var attacker in action.Attackers)
                foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnAttacks, $"{action.Player} attacks", [attacker],
                             (definition, ability) => CreatureAttackTriggers.Supports(definition, ability)
                                 || CounterAttackTriggers.Supports(definition, ability)
                                 || ForcedBlockTriggers.Supports(definition, ability)
                                 || KazuulTriggers.Supports(definition, ability)
                                 || FlyingAttackerTriggers.Supports(definition, ability)
                                 || EnlistedAttackTriggers.Supports(definition, ability)
                                  || EnlistedBoonTriggers.Supports(definition, ability)
                                  || JandorWatcher.Supports(definition, ability)))
                {
                    _waitingTriggers.Add(pending with { EventController = new EventController(state.Cards.Get(attacker).Controller, attacker) });
                    runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
                }
        }

        // The aura grammar ("whenever enchanted creature attacks" - Shiny Impetus) is read onto
        // OnDeclaredAsAttacker, and CR 508.4 gives the two grammars one moment: the creature became
        // an attacker. Collecting it here rather than re-typing the loop into the interpreter's
        // vocabulary is what keeps "the printed subject is a condition" true across both families.
        if (action.Attackers.Count > 0)
        {
            foreach (var pending in _triggers.Collect(
                state, runtime, TriggerType.OnDeclaredAsAttacker, $"{action.Player} attacks", action.Attackers))
            {
                _waitingTriggers.Add(pending);
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
        }

        // CR 702.83a: Exalted. "Whenever a creature you control attacks alone" - alone means this
        // declaration carried exactly one attacker, and it is checked here because this is the only
        // moment the fact exists: the next attack may have two attackers, and nothing on the creature
        // itself records that this one was solitary.
        //
        // <b>And the bonus lasts until the turn ends, not forever.</b> StatModifier carries a
        // DurationTurns and ExpireTurnBoundEffects now reads it - without that, a creature that
        // attacked alone once was that much larger for the rest of the game.
        if (action.Attackers.Count == 1)
        {
            // "Whenever a creature you control attacks alone": the lone attacker is the event's object.
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnAttacksAlone, $"{action.Player} attacks alone",
                         action.Attackers, AttacksAloneTriggers.Supports))
            {
                _waitingTriggers.Add(pending with { EventController = new EventController(state.Cards.Get(action.Attackers[0]).Controller, action.Attackers[0]) });
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
            // Each instance of exalted among the permanents its controller controls gives the lone attacker +1/+1 (CR 702.83b),
            // whether or not the exalted permanent is the attacker.
            var lone = action.Attackers[0];
            // CR 805.10a: the lone attacker's controller is the player whose exalted permanents count.
            var instances = state.Battlefields.Count(permanent => permanent.Controller == state.Cards.Get(lone).Controller && !permanent.IsFaceDown
                && HasBlockingKeyword(state, permanent, MagicKeywords.Exalted));
            for (var instance = 0; instance < instances; instance++)
            {
                runtime.AddCounterModifier(lone, new StatModifier(
                    "power", MagicKeywords.ExaltedBonus, MagicKeywords.Exalted, state.TurnNumber));
                runtime.AddCounterModifier(lone, new StatModifier(
                    "toughness", MagicKeywords.ExaltedBonus, MagicKeywords.Exalted, state.TurnNumber));
            }
            if (instances > 0)
                runtime.Log($"{state.Cards.GetDefinition(lone).Name} attacks alone and gets +{instances}/+{instances} until end of turn (exalted).");
        }

        // CR 509.1b: blocker declarations belong to the attacked seat, not the next seat.
        // CR 508.2: even an empty declaration is followed by active-player priority.
        // Blockers are not chosen until everyone passes on an empty stack.
        state.PriorityPlayer = state.ActivePlayer;
        state.PriorityChainStart = state.ActivePlayer;
        state.PriorityPassedTwice = false;
        runtime.Emit(new PriorityReceivedEvent(state.ActivePlayer));
    }

    /// <summary>
    /// Finishes the declare attackers step of a combat that was declared with no attackers: on to the end of combat step.
    /// </summary>
    /// <remarks>
    /// <para>
    /// CR 508.8: if no creatures are declared as attackers, the declare blockers and combat damage steps are skipped - and only
    /// those: the end of combat step follows, with its "at end of combat" triggers and the active player's priority (CR 511.1).
    /// </para>
    /// <para>
    /// Priority returns to the active player - the one whose turn it is - because there is no
    /// defending player to hand it to. Handing it to "the next player along" is what put the
    /// step on a teammate who could not act in it.
    /// </para>
    /// </remarks>
    private void combatOhneAngreifer(MatchState state, IEffectRuntime runtime) =>
        // The pass that ended the declare attackers step hands priority to the active player once the step changed
        // (PassPriority), as for every combat step that begins with priority.
        BeginEndOfCombatStep(state, (MagicCombatContext)state.PhaseContext!, runtime);

    /// <summary>
    /// CR 509.1b/510.1: the blockers are declared, then the attacking player assigns combat damage.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The damage step is ENTERED here, and it is not left again. <c>AdvanceCombatStep</c> used to
    /// end the combat phase the moment it saw <c>AssignDamage</c> - and it saw it immediately,
    /// because this method sets the step and hands over priority, and the very next priority pass
    /// arrived there. A declared attack therefore never dealt a point of damage: 120 attacks in a
    /// 136-turn bot match, zero damage assignments, both players on 20 life until their libraries
    /// ran out, and a game that nobody played.
    /// </para>
    /// <para>
    /// The flag this sets is the whole fix. <c>AdvanceCombatStep</c> ends the step only once the
    /// attacker has passed <i>inside</i> it, which is CR 117.5 for a priority chain of one member:
    /// "everyone has passed" means the attacker passed. The flag cannot be <c>PriorityPassedTwice</c>,
    /// because that one walks to the next player, finds the active player again immediately, and
    /// never completes - the chain hangs until the action limit and the game never ends.
    /// </para>
    /// </remarks>
    private void DeclareBlockersDone(MatchState state, IEffectRuntime runtime)
    {
        var combat = (MagicCombatContext)state.PhaseContext!;

        // Later removal of every attacker does not erase the CR 509.2 response window.
        // The empty damage step is retired by the existing combat-assignment reconciliation.
        // CR 509.2 / 117.4: blockers are fixed, but every living seat may respond before
        // a complete empty-stack pass sequence enters combat damage.
        combat.Current = CombatStep.BeforeDamagePriority;
        state.PriorityPlayer = state.ActivePlayer;
        state.PriorityChainStart = state.ActivePlayer;
        state.PriorityPassedTwice = false;

        // Betreten, nicht beendet: das Flag gehoert dem Kampfzustand, damit ein Snapshot es
        // mitschreibt und ein Rollback mitten im Kampf nicht den Schaden noch einmal vergebt.
        // Das Flag wird hier ausdruecklich NICHT gesetzt: es bedeutet "der Schadensschritt ist
        // betreten worden und laeuft jetzt". Setzte DeclareBlockersDone es, wuerde der erste Pass
        // in AdvanceCombatStep ihn als bereits beendet lesen und den Kampf sofort beenden - genau
        // der Fehler, den dieser Code behebt, nur eine Ebene tiefer.
        combat.DamageStepEntered = false;

        // CR 506.4: the "whenever ... blocks" triggers wait for the end of the declare-blockers
        // step, after every defender is done, rather than firing per declaration - a player still
        // choosing blockers must not have their choices narrowed by a trigger that already went on
        // the stack. The subjects are the creatures that became blockers; what narrowed WHICH of
        // them counts is the printed subject, which is a condition on the ability.
        var blockSubjects = state.Cards.All()
            .Where(c => c.Zone.Kind == ZoneKind.Battlefield && !c.IsAttacking && c.BlockedBy.Count > 0)
            .Select(c => c.Id)
            .ToArray();

        if (blockSubjects.Length > 0)
        {
            foreach (var pending in _triggers.Collect(
                state, runtime, TriggerType.OnBlocks, "a creature blocks", blockSubjects))
            {
                _waitingTriggers.Add(CaptureCounterSource(state, pending));
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }

            // CR 509.3c: "becomes blocked" triggers once per blocked attacker; "blocks or becomes blocked" also for blockers.
            var blockedSubjects = state.Cards.All()
                .Where(c => c.Zone.Kind == ZoneKind.Battlefield && c.IsAttacking && c.BlockedBy.Count > 0)
                .Select(c => c.Id).Concat(blockSubjects).ToArray();
            foreach (var pending in _triggers.Collect(
                state, runtime, TriggerType.OnBecomesBlocked, "a creature becomes blocked", blockedSubjects,
                (definition, ability) => BlockedTriggers.Supports(definition, ability) || CombatPartnerTriggers.Supports(definition, ability)))
            {
                _waitingTriggers.Add(pending);
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
        }


        // CR 509.3d: "attacks and isn't blocked" triggers once for each attacking creature no creature blocks.
        var unblockedSubjects = state.Battlefields.Where(c => c.IsAttacking && !c.HasBeenBlocked && c.BlockedBy.Count == 0).Select(c => c.Id).ToArray();
        if (unblockedSubjects.Length > 0)
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnBecomesBlocked, "an attacking creature isn't blocked",
                         unblockedSubjects, UnblockedTriggers.Supports))
            {
                // The team-unblocked head names the attacking player as its event player.
                _waitingTriggers.Add(pending.Ability.Conditions is [AttackedYouUnblockedCondition]
                    && unblockedSubjects.FirstOrDefault(id => state.Cards.TryGet(id) is { } attacker
                        && attacker.Controller != pending.Controller && combat.DefenderOf(id) == pending.Controller) is { } offender
                    ? pending with { EventController = new EventController(state.Cards.Get(offender).Controller, offender) }
                    : pending);
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }

        CollectBasiliskBlocks(state, combat, runtime);
        runtime.Emit(new PriorityReceivedEvent(state.ActivePlayer));
    }

    /// <summary>
    /// CR 511.3: after the end of combat step the combat phase is over and the postcombat main phase begins
    /// (MagicRules.CombatStepPriority.cs ends the step and removes the creatures from combat first).
    /// </summary>
    private void EndCombat(MatchState state, IEffectRuntime runtime)
    {
        state.PhaseContext = null;
        SetPhase(state, nameof(MagicPhase.PostcombatMain), runtime);
    }

    private void DeclareBlockers(MatchState state, DeclareBlockersAction action, IEffectRuntime runtime)
        => ApplyCombatBlocks(state, action.Player, action.Assignments, runtime);

    private void ApplyCombatBlocks(MatchState state, PlayerId defender, IReadOnlyList<BlockAssignment> assignments,
        IEffectRuntime runtime)
    {
        if (state.PhaseContext is MagicCombatContext declaredCombat)
        {
            // CR 802.4: in an attack on several players each defending player adds their own blockers.
            var earlier = declaredCombat.IsSplitAttack ? declaredCombat.BlockingCreatures ?? [] : [];
            declaredCombat.BlockingCreatures = earlier.Concat(assignments.Select(pair => pair.Blocker)).Distinct().ToList();
            foreach (var (blockerId, attackerId) in assignments)
            {
                var blocker = state.Cards.Get(blockerId);
                foreach (var blocked in declaredCombat.BlockedBandMembers(attackerId))
                {
                    var attacker = state.Cards.Get(blocked);
                    // Several direct blocks into one band can expand to the same combat link.
                    if (blocker.BlockedBy.Contains(blocked)) continue;
                    blocker.BlockedBy.Add(blocked);
                    attacker.BlockedBy.Add(blockerId);
                    attacker.HasBeenBlocked = true;
                }
            }
        }

        runtime.Emit(new BlocksDeclaredEvent(defender, assignments
            .Select(a => (a.Blocker, a.Attacker)).ToList()));

        // CR 802.4: the next attacked player in APNAP order declares, or the step goes on after the last.
        if (state.PhaseContext is MagicCombatContext { IsSplitAttack: true, Current: CombatStep.DeclareBlockers } split
            && BlockDeclarationPlayer(state, split) == defender)
        {
            ContinueSplitBlocks(state, split, defender, runtime);
            return;
        }

        // The step is over when the defender is done, not when anyone is. Letting any seat end it
        // would let a third player skip a step the defending player has not answered yet, and combat
        // would proceed with blockers that were never offered a chance to be declared.
        if (state.PhaseContext is not MagicCombatContext context
            || !context.DefendingPlayer.IsValid
            || BlockDeclarationPlayer(state, context) != defender)
        {
            return;
        }

        // Declaring blockers is a step, not a priority pass: once the defender is done, combat
        // moves straight to the damage step (CR 508.4). Priority does not come back here.
        DeclareBlockersDone(state, runtime);
    }

    private void AssignCombatDamage(MatchState state, AssignCombatDamageAction action, IEffectRuntime runtime)
    {
        if (action.BlockerRecipients is not null)
        {
            RecordBlockerDamage(state, (MagicCombatContext)state.PhaseContext!, action, runtime);
            return;
        }
        if (state.PhaseContext is MagicCombatContext { UsesStrikeDamage: true })
        {
            RecordStrikeDamageAssignment(state, action, runtime);
            return;
        }
        using var lifelink = BeginDamageLifelinkBatch(state, runtime);
        var attacker = state.Cards.Get(action.Attacker);
        // Capture the blockers' contribution before any lethal damage from this assignment.
        var returningDamage = attacker.BlockedBy.Select(id => state.Cards.TryGet(id))
            .Where(card => card is not null && card.Zone.Kind == ZoneKind.Battlefield)
            .Select(card => (Card: card!, Power: Math.Max(0, PowerOf(state, card!)),
                Colors: ProtectionSourceColors(state, card!.Id))).ToArray();

        for (var i = 0; i < action.DamageToBlockers.Count && i < attacker.BlockedBy.Count; i++)
        {
            var blockerId = attacker.BlockedBy[i];
            var amount = action.DamageToBlockers[i];
            if (amount <= 0)
                continue;

            // CR 702.16e: protection prevents damage from any matching source color.
            var sourceColors = ProtectionSourceColors(state, attacker.Id);

            if (!DamageCantBePreventedThisTurnEffect.Applies(state)
                && (PreventAllCombatDamageUntilEndOfTurnEffect.Applies(state)
                || PreventCombatDamageByTargetEffect.Applies(state, attacker.Id)
                || PreventCombatDamageByCreaturesWithoutPlusOneCounterThisTurnEffect.Prevents(state, attacker.Id)
                || PreventCombatDamageByGroupThisTurnEffect.Prevents(state, attacker.Id)
                || PreventCombatDamageByCreaturesOtherThanTargetThisTurnEffect.Prevents(state, attacker.Id)
                || PreventCombatDamageToAndByTargetEffect.Applies(state, attacker.Id)
                || PreventCombatDamageToAndByTargetEffect.Applies(state, blockerId)))
                runtime.Emit(new DamagePreventedEvent(blockerId, amount, "combat"));
            else if (DamageCantBePreventedThisTurnEffect.Applies(state)
                || (!ProtectedFrom(state, blockerId, sourceColors) && !ProtectedFromSource(state, blockerId, attacker.Id)))
            {
                var dealt = DealCombatDamageToPermanent(state, runtime, attacker.Id, blockerId, amount, "combat");
                if (dealt > 0)
                    runtime.Emit(new CombatDamageAssignedEvent(action.Player, attacker.Id, dealt));
            }
            else
            {
                // A concealed permanent may have an external protection grant; never name its printing.
                runtime.Log("Combat damage prevented by protection.");
            }
        }

        if (action.DamageToPlayer > 0
            && AttackedPlaneswalker(state, (MagicCombatContext)state.PhaseContext!, attacker.Id) is { } attackedWalker)
            DealCombatDamageToAttackedPlaneswalker(state, runtime, attacker.Id, action.Player, attackedWalker, action.DamageToPlayer);
        else if (action.DamageToPlayer > 0)
        {
            // CR 508.1b / 510.1b: damage follows the player chosen when attackers were declared.
            // An omitted command field must not retarget to the first surviving opponent.
            var defender = ((MagicCombatContext)state.PhaseContext!).DefenderOf(attacker.Id);

            // A player who is out of the game takes no further damage (CR 800.4a). Letting the
            // number keep dropping on an eliminated seat is how a 40-life Commander table ended up
            // reporting life totals of -64.
            if (state.Player(defender).HasLost)
            {
                lifelink.Flush();
                return;
            }

            var dealt = runtime.DealDamageToPlayer(new PlayerDamage(attacker.Id, action.Player, defender, action.DamageToPlayer, IsCombat: true));
            if (dealt > 0)
            {
                CollectRoyalHit(state, attacker.Id, attacker.Controller, defender, null);
                CollectOwnCombatHit(state, runtime, attacker.Id, defender, dealt);
                runtime.Emit(new CombatDamageAssignedEvent(action.Player, attacker.Id, dealt));
            }
        }

        foreach (var blocker in returningDamage)
        {
            if (blocker.Power > 0 && !DamageCantBePreventedThisTurnEffect.Applies(state)
                && (PreventAllCombatDamageUntilEndOfTurnEffect.Applies(state)
                || PreventCombatDamageByTargetEffect.Applies(state, blocker.Card.Id)
                || PreventCombatDamageByCreaturesWithoutPlusOneCounterThisTurnEffect.Prevents(state, blocker.Card.Id)
                || PreventCombatDamageByGroupThisTurnEffect.Prevents(state, blocker.Card.Id)
                || PreventCombatDamageByCreaturesOtherThanTargetThisTurnEffect.Prevents(state, blocker.Card.Id)
                || PreventCombatDamageToAndByTargetEffect.Applies(state, blocker.Card.Id)
                || PreventCombatDamageToAndByTargetEffect.Applies(state, attacker.Id)))
                runtime.Emit(new DamagePreventedEvent(attacker.Id, blocker.Power, "combat"));
            else if (blocker.Power > 0 && (DamageCantBePreventedThisTurnEffect.Applies(state)
                || (!ProtectedFrom(state, attacker.Id, blocker.Colors) && !ProtectedFromSource(state, attacker.Id, blocker.Card.Id))))
            {
                var dealt = DealCombatDamageToPermanent(state, runtime, blocker.Card.Id, attacker.Id, blocker.Power, "combat");
                if (dealt > 0)
                    runtime.Emit(new CombatDamageAssignedEvent(blocker.Card.Controller, blocker.Card.Id, dealt));
            }
        }

        lifelink.Flush();
        attacker.IsAttacking = false;
        attacker.BlockedBy.Clear();

        // CR 510.1: a creature deals combat damage once. Once it has, it is no longer an attacker
        // awaiting damage, and the step is over when the last one has been assigned.
        //
        // <b>This is where a duel stopped, and the symptom was a bot with one button.</b> The
        // attacker was taken out of the combat context here, and nothing checked whether the list
        // had run dry: <c>AdvanceCombatStep</c> only ended the step on an empty list, so after the
        // first assignment the step stayed open with an attacker in it that could not be assigned
        // again. Measured: turn 42, one attacker already dealt its damage, the bot offered
        // "concede" and nothing else, and the room reported "produced no action where passing is
        // not legal".
        if (state.PhaseContext is MagicCombatContext damage)
            damage.Attackers.RemoveAll(id => id == attacker.Id);

        // CR 510.1: the damage step is over once every attacker has dealt its damage. It cannot
        // wait for a priority pass, because the seat that holds the step is the one that just
        // acted and CR 509.1b-style rules give it nothing else to do: after the last assignment
        // it is offered "concede" and nothing else, and the room reports a bot that cannot act.
        //
        // Measured before this: turn 42, one attacker, damage assigned, and the step stayed open
        // with an empty attacker list. Every other step in the sequence ends on the action that
        // completes it - see the blockers step, which calls DeclareBlockersDone and returns - and
        // the damage step was the one that waited.
        if (state.PhaseContext is MagicCombatContext afterAssignment && afterAssignment.Attackers.Count == 0)
        {
            FinishDamageWithRoyalTriggers(state, afterAssignment, runtime);
            return;
        }
    }

    /// <summary>
    /// The seat an attack is aimed at when the attacker did not name one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>CR 508.1d: an attack is declared against "a player", not "the other player".</b> In a duel
    /// that is the only other seat. In a team game it is not, and
    /// <c>OpponentOf</c> throws for anything but two seats - so a 2v2 that reached this path with
    /// no named defender crashed in the middle of combat, after the attack had been accepted.
    /// </para>
    /// <para>
    /// The fallback is the next seat in turn order that is not the attacker, skipping the attacker's
    /// own team. Picking "the next seat" alone would aim a 2v2 attack at the attacker's partner,
    /// which is the same error as a free-for-all that treats a teammate as an enemy - and CR 102.3
    /// is about exactly that.
    /// </para>
    /// <para>
    /// A named defender always wins: the caller has a seat and this is only a last resort for a
    /// driver that sent an action without one.
    /// </para>
    /// </remarks>
    private PlayerId VerteidigerOhneNennung(MatchState state, PlayerId angreifer)
    {
        if (state.Players.Count <= 2)
            return state.OpponentOf(angreifer).Id;

        var reihenfolge = state.TurnOrder.Count > 0
            ? state.TurnOrder
            : state.Players.Select(p => p.Id).ToList();

        var eigenesTeam = Teams
            .Where(team => team.Contains(angreifer))
            .SelectMany(team => team)
            .ToHashSet();

        var eligibleDefenders = DefendingPlayers(state, angreifer).ToHashSet();
        foreach (var id in reihenfolge)
        {
            if (!eligibleDefenders.Contains(id))
                continue;

            if (eigenesTeam.Count > 0 && eigenesTeam.Contains(id))
                continue;

            return id;
        }

        return PlayerId.None;
    }

    private void AdvanceCombatStep(MatchState state, IEffectRuntime runtime)
    {
        var combat = (MagicCombatContext)state.PhaseContext!;
        if (combat.Current == CombatStep.BeginningOfCombatPriority)
        {
            EmptyManaPools(state, runtime);
            combat.Current = CombatStep.DeclareAttackers;
            var chooser = AttackDeclarationPlayer(state, combat);
            state.PriorityPlayer = state.PriorityChainStart = chooser;
            runtime.Emit(new PriorityReceivedEvent(chooser));
            return;
        }
        // CR 510.3 / 510.4: the combat damage step's priority ends in the second combat damage step or the end of combat step;
        // CR 511.3: the end of combat step's ends combat (MagicRules.CombatStepPriority.cs).
        if (combat.Current == CombatStep.AfterDamagePriority)
        { EndCombatDamageStep(state, combat, runtime); return; }
        if (combat.Current == CombatStep.EndOfCombatPriority)
        { EndEndOfCombatStep(state, combat, runtime); return; }

        if (combat.Current == CombatStep.BeforeBlockersPriority)
        {
            // CR 508.8 applies to an originally empty declaration, not merely to later removal - and not when a creature was put
            // onto the battlefield attacking since (MagicRules.EntersAttacking.cs).
            if (combat.NoAttackersDeclared && combat.Attackers.Count == 0 && !combat.EnteredAttackingAfterEmptyDeclaration)
            {
                combatOhneAngreifer(state, runtime);
                return;
            }
            combat.Current = CombatStep.DeclareBlockers;
            EmptyManaPools(state, runtime);
            var defender = BlockDeclarationPlayer(state, combat);
            // CR 802.4: an attack on several players whose attacked players have all left (or whose attackers all left
            // combat) has nobody to declare blockers.
            if (combat.IsSplitAttack && !defender.IsValid)
            {
                DeclareBlockersDone(state, runtime);
                return;
            }
            state.PriorityPlayer = defender;
            state.PriorityChainStart = defender;
            state.PriorityPassedTwice = false;
            if (CamouflageBlockersEffect.Applies(state))
            {
                // The replacement belongs to the original defender, not a survivor taking over
                // the ordinary declaration. If no piles are possible, retain CR 509.2 priority.
                if (!OpenBlockerPileDecision(state, runtime))
                    DeclareBlockersDone(state, runtime);
                return;
            }
            runtime.Emit(new PriorityReceivedEvent(defender));
            return;
        }

        // CR 510.1-510.3: the combat damage step deals its damage, then the active player gets priority in it.
        //
        // Der Schritt endet hier nur, wenn er BETRETEN wurde, nicht bloss wenn er gesetzt ist.
        // DeclareBlockersDone setzt Current = AssignDamage und gibt die Prioritaet, also kam der
        // erste Pass mit bereits gesetztem Schritt hierher und beendete den Kampf, bevor ein Punkt
        // Schaden zugewiesen war. 120 Angriffe, null Schaden, 20 zu 20 Leben bis die Bibliothek
        // leer war - und niemand hat gespielt.
        if (combat.Current == CombatStep.AssignDamage)
        {
            // Nothing to assign means no damage: CR 510.1 has nothing to decide without attackers, but the step is still a
            // combat damage step in which the active player gets priority (CR 510.3).
            //
            // Vorher stand hier nur der Pass-Weg: der Schritt endete, wenn alle in der Kette
            // gepasst hatten, und bei leerer Angriffsliste gab es fuer niemanden eine
            // AssignCombatDamageAction. Der Spieler mit Prioritaet, der nicht der Angreifer war,
            // bekam kein Pass - und die Partie blieb fuer immer im Schritt stehen. Genau das war
            // der Hänger, an dem jede Partie gegen einen Bot im ersten Kampf hängen blieb.
            if (combat.Attackers.Count == 0)
            {
                OpenCombatDamagePriority(state, combat, runtime, emit: false);
                return;
            }

            if (!combat.DamageStepEntered)
            {
                // Betreten, nicht beendet: hier weist der angreifende Spieler den Schaden zu.
                combat.DamageStepEntered = true;
                state.PriorityPlayer = combat.AttackingPlayer;
                state.PriorityChainStart = combat.AttackingPlayer;
                state.PriorityPassedTwice = false;
                runtime.Emit(new PriorityReceivedEvent(combat.AttackingPlayer));
                return;
            }

            // CR 117.5: alle in der Kette haben gepasst, und in diesem Schritt ist die Kette der
            // angreifende Spieler allein.
            OpenCombatDamagePriority(state, combat, runtime, emit: false);
            return;
        }

        var next = combat.Current.Next();
        combat.Current = next;

        // A combat step ending is a step ending (CR 106.4).
        EmptyManaPools(state, runtime);
        if (next == CombatStep.AssignDamage)
            BeginStrikeDamageStep(state, combat);
        var recipient = next == CombatStep.AssignDamage ? combat.AttackingPlayer : state.ActivePlayer;
        state.PriorityPlayer = recipient;
        state.PriorityChainStart = recipient;
        state.PriorityPassedTwice = false;
        runtime.Emit(new PriorityReceivedEvent(recipient));
    }

    // ------------------------------------------------------------------ state-based actions

    private MatchState? _terminalResolutionDeparture;

    public IReadOnlyList<string> ApplyStateBasedActions(MatchState state, IEffectRuntime runtime)
    {
        // A choice held for an Oathbreaker question is open again behind it (MagicRules.OathbreakerZoneMoves.cs).
        ReopenHeldOathbreakerChoice(state);
        // A ninjutsu ability that left the stack without resolving leaves no marks on its card (MagicRules.NinjutsuMarks.cs).
        RetireUnresolvedNinjutsuMarks(state);
        // CR 104.1 / 704.4: the game ended while resolution was waiting on a choice. Departure
        // cleanup ran in OnPlayerLost; retiring the question must not now start a fresh SBA round.
        // Consume this before the round, never while processing simultaneous losses in a round.
        if (ReferenceEquals(_terminalResolutionDeparture, state))
        {
            _terminalResolutionDeparture = null;
            return [];
        }
        if (RetireTerminalBalance(state)) return Array.Empty<string>();
        CheckUndercityState(state, runtime);
        CityBlessing.Check(state, runtime);
        ResumeCleanupBeforeStateChecks(state, runtime);
        CollectStateTriggers(state, runtime);
        CollectBecameTargetTriggers(state, runtime);
        CollectDamageEventTriggers(state, runtime);
        if (AuraControl.Matters(state)) AuraControl.Apply(state);
        GainControlOfBlockersEffect.Release(state);
        ControlLockedTap.Sweep(state);
        RemoveDepartedEntryTriggers(state);
        RemoveDepartedUnpaidCasts(state);
        RemoveDepartedOffFieldCards(state);
        RetireTerminalCommanderActivatedDrawDiscard(state);
        ReconcileAnimateDeadWarpDeparture(state, runtime);
        ReconcileIdealSearchDeparture(state, runtime);
        var retiredOptionalDraw = RetireDepartedOptionalTriggerDraw(state);
        var retiredTimedDiscard = RetireTerminalTimedDiscard(state);
        RemoveDepartedQueuedStackObjects(state, runtime);
        if (ReconcileCounterDestinationDeparture(state, runtime)) return [];
        CompleteDepartedTargetPlayerDiscards(state, runtime);
        ReconcileDepartedOpponentDiscards(state, runtime);
        CompleteDepartedTargetPlayerMills(state, runtime);
        CompleteDepartedRelicChoice(state, runtime);
        RemoveDepartedBattlefieldCards(state, runtime);
        if (state.Players.Any(player => player.HasLost))
        {
            ReconcileAuraWarpEntry(state, runtime);
            RefreshDepartedEntryTargets(state, TargetedEntryPrograms.UsesSourceColors);
        }
        if (CompleteDepartedCommanderBattlefieldReplacements(state, runtime)) return [];
        if (ReconcileDepartedCommanderDrawReplacements(state, runtime) || retiredOptionalDraw) return [];
        CompleteDepartedCommanderDrawDiscards(state, runtime);
        CompleteDepartedHandLibraryTopChoices(state, runtime);
        RetireDepartedCommanderTurnDraws(state);
        ReconcileCombatAssignments(state, runtime);
        RepairDepartedPriority(state, runtime);
        ReconcileLegendQuestions(state);
        ReconcileOathbreakerReplacements(state);
        ReconcileCommanderMoveQuestions(state, runtime);
        // Resolution/countering and departed-object cleanup retire source bindings without a save.
        SweepCounterSources(state);
        SweepBlessingPumps(state);
        SweepRetiredDiskActivations(state);
        SweepDepartedEntryManaSources(state);
        SweepCommanderAbilityDrawSources(state);
        SweepActivatedLootPhases(state);
        SweepEntryLootPhases(state);
        SweepEntryRummagePhases(state);
        if (retiredTimedDiscard) return [];
        // An unanswered choice belongs to an unfinished cast/resolution; resume after the last answer (CR 704.4).
        if (ContinueGraveyardOrders(state, runtime)) return Array.Empty<string>();
        if(state.PendingDecisions.Count>0) return Array.Empty<string>();
        var applied = new List<string>();
        var guard = 0;

        // SBA repeat until none apply (CR 704.3), with a hard cap so a rules bug cannot hang a match.
        while (guard++ < 32)
        {
            // CR 101.4 / 704.3: all public legend choices precede this round's zone changes.
            if (PrepareLegendChoices(state, runtime, out var legendDepartures))
            {
                applied.Add("A legend-rule choice was offered.");
                break;
            }
            // Every creature condition and the bounded shield outcome uses this one pre-round input.
            var creatureRound = CaptureCreatureRound(state);
            foreach (var fact in creatureRound.Facts) ValidateRoundObject(state, fact);
            var zeroLoyalty = CaptureZeroLoyaltyDepartures(state);
            // Oathbreaker (rules page 906.10, MagicRules.OathbreakerReturns.cs): its owner chooses before this round moves it.
            if (AskOathbreakerReplacements(state, runtime, RoundGraveyardDepartures(creatureRound, zeroLoyalty, legendDepartures), legendDepartures))
            {
                applied.Add("An Oathbreaker replacement choice was offered.");
                break;
            }
            // CR 704.3/704.5m: an Aura made illegal by this round belongs to the next check.
            // Only Auras with a modeled enchant restriction use this rule; unattached Equipment stays put.
            var illegalAuras = creatureRound.Facts.Select(fact => fact.Card)
                .Where(card => AuraAttachment.SupportedEnchantTarget(state.Cards.GetDefinition(card.Id)) is not null
                    && !AuraAttachment.HasLegalHost(state, card)).ToArray();
            var illegalBestowAuras = creatureRound.Facts.Select(fact => fact.Card)
                .Where(card => IsBestowedAura(state, card) && !AuraAttachment.HasLegalHost(state, card)).ToArray();
            var appliedThisRound = new List<string>();
            ApplyOffBattlefieldTokenStateBasedActions(state, appliedThisRound);
            var finishedSagas = CaptureFinishedSagas(state, runtime);
            ApplySchemeStateBasedActions(state, runtime, appliedThisRound);
            var simultaneousDepartures = creatureRound.Destructions.Length + creatureRound.Zero.Length + zeroLoyalty.Length
                + illegalAuras.Length + legendDepartures.Length + finishedSagas.Length > 1;
            using (simultaneousDepartures ? BeginSoulNetBatch(state) : null)
            using (simultaneousDepartures ? BeginEggLandBatch(state) : null)
            {
                // Death observations read the same pre-round power, even if another permanent moves first.
                var previousRound = _deathPowerSbaRound;
                _deathPowerSbaRound = creatureRound;
                try { WithSweepDepartureSources(state, () => ApplyCreatureRound(state, runtime, creatureRound, appliedThisRound)); }
                finally { _deathPowerSbaRound = previousRound; }
                ApplyZeroLoyaltyStateBasedActions(runtime, zeroLoyalty, appliedThisRound);
                SacrificeFinishedSagas(state, runtime, finishedSagas, appliedThisRound);

                foreach (var card in illegalAuras)
                {
                    if (card.Zone.Kind != ZoneKind.Battlefield) continue;
                    var auraDef = state.Cards.GetDefinition(card.Id);
                    runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
                    appliedThisRound.Add($"{auraDef.Name} put into its owner's graveyard (unattached Aura).");
                }

                foreach (var aura in illegalBestowAuras)
                {
                    if (aura.Zone.Kind != ZoneKind.Battlefield || aura.AttachedTo is null) continue;
                    aura.AttachedTo = null; // Bestow is an exception to the illegal-Aura graveyard SBA.
                    appliedThisRound.Add($"{state.Cards.GetDefinition(aura.Id).Name} became unattached.");
                }

                RetireIllegalEquipmentAttachments(state, appliedThisRound);
                ApplyLegendDepartures(state, runtime, legendDepartures, appliedThisRound);
            }
            // CR 704.8: a permanent leaving in the same SBA round is last seen with both sets of
            // counters. Collect its death triggers before canceling pairs on survivors.
            ApplyOpposingStatCounterStateBasedActions(state, appliedThisRound);

            foreach (var player in state.Players)
            {
                // Commander uses normal Magic player-loss rules (CR 903.1 / 704.5a).
                if (!ScoreSystem.IsDefeated(state, player.Id) || player.HasLost)
                    continue;

                runtime.PlayerLost(player.Id, SharedTeamDefeatReason(state, player.Id) ?? "Life total reached 0 or less");
                appliedThisRound.Add($"{player.DisplayName} lost (life {player.Life}).");
            }

            // CR 903.12h: Brawl does not use the 21-commander-damage loss; every other Commander format does.
            if (Commander is not null && Format?.CommanderDamageLoses != false)
            {
                foreach (var player in state.Players)
                {
                    if (player.HasLost || !Commander.ExceedsCommanderLimit(player.Id)
                        || PreventsTeamLoss(state, player.Id))
                        continue;
                    runtime.PlayerLost(player.Id, "Took 21 or more combat damage from one commander (CR 903.10a).");
                    appliedThisRound.Add($"{player.DisplayName} lost (commander damage).");
                }

                // Two-Headed Giant Commander: a team loses to 21 damage from one commander over both its players.
                ApplyTeamCommanderDamageLoss(state, runtime, appliedThisRound);
            }

            // CR 704.5b requires a failed draw, not merely an empty library.
            foreach (var player in state.Players)
            {
                if (player.HasLost || !player.LostByDeckOut)
                    continue;
                if (PreventsTeamLoss(state, player.Id))
                {
                    // CR 704.5b only considers failed draws since the previous SBA check.
                    player.LostByDeckOut = false;
                    continue;
                }

                runtime.PlayerLost(player.Id, "Tried to draw from an empty library");
                appliedThisRound.Add($"{player.DisplayName} lost (empty library).");
            }

            ApplyPhenomenonStateBasedAction(state, runtime, appliedThisRound);

            // Abnormal Endurance: marked creatures that died this round return tapped now
            // that the round's destructions have landed (their stamps ride the card state).
            MarkReturnToBattlefieldTappedOnDeathEffect.ReturnStampedDead(state, runtime, appliedThisRound);
            MarkReturnToBattlefieldOnDeathEffect.ReturnStampedDead(state, runtime, appliedThisRound);
            MarkReturnTappedTreasureOnDeathEffect.ReturnStampedDead(state, runtime, appliedThisRound);
            MarkReturnSuspectedOnDeathEffect.ReturnStampedDead(state, runtime, appliedThisRound);

            if (appliedThisRound.Count == 0)
                break;

            applied.AddRange(appliedThisRound);
            RecordGraveyardOrders(state, creatureRound);
            if (ContinueGraveyardOrders(state, runtime)) break;
        }

        RemoveDepartedBattlefieldCards(state, runtime);
        ReconcileCombatAssignments(state, runtime);
        RepairDepartedPriority(state, runtime);
        if (_graveyardOrders.Count == 0) OfferCommanderReturns(state,runtime,applied);
        if (_cleanup is { Stage: CleanupStage.Checking } cleanup && applied.Count != 0)
            cleanup.Exceptional = true;
        if (applied.Count > 0)
            runtime.Emit(new StateBasedActionsAppliedEvent(applied));

        return applied;
    }

    /// <summary>Records a failed draw for the next SBA check (CR 704.5b), without fatigue.</summary>
    public bool HandleEmptyLibrary(MatchState state, IEffectRuntime runtime, PlayerId player)
    {
        state.Player(player).LostByDeckOut = true;
        return true;
    }

    // ------------------------------------------------------------------ legal actions

    public IReadOnlyList<LegalAction> GetLegalActions(MatchState state, PlayerId player)
    {
        if (!state.TryGetPlayer(player, out var participant) || participant.HasLost || IsMatchConcluded(state))
            return Array.Empty<LegalAction>();

        var actions = new List<LegalAction>();

        // A pending question blocks normal moves; CR 104.3a still permits any seat to concede.
        //
        // Offering an EMPTY list here - which is what this returned - is not a smaller rule, it is
        // a dead game. A seat that is offered nothing has no way to answer, so the question stays
        // open, so the seat is still offered nothing: forever. Measured in a 2v2 lobby with one
        // human and three bots, after the human cast a spell and owed a payment: "seat P0 has
        // nothing it may do in PrecombatMain, turn 1" and the match never started.
        //
        // Only the owner receives answer actions; other seats may concede but cannot answer.
        // ValidateDecisionAnswer checks the authoritative request rather than a client copy.
        if (state.PhaseContext is MagicCombatContext { HasBlockerPileChoice: true })
        {
            // The defender's private question carries the draft fields, not executable single picks.
            actions.Add(new LegalAction(new ConcedeAction { Player = player }, "Concede"));
            return actions;
        }
        var frage = state.PendingDecisions.FirstOrDefault(d => d.Player == player);

        if (frage is not null)
        {
            foreach (var option in frage.Options.Where(option => option.Enabled))
            {
                var answer = new ApplyDecisionAction(frage, new DecisionAnswer(frage.Id, new[] { option.Id }))
                    { Player = player };
                // Option rows are not complete answers for multi-pick/order questions.
                // The private DecisionView remains the selection UI; never advertise an
                // executable shortcut that the authoritative validator must reject.
                if (ValidateDecisionAnswer(state, player, answer).Accepted)
                    actions.Add(new LegalAction(answer, option.Label));
            }

            actions.AddRange(GetAbilityActions(state, player)
                .Where(action => AllowsActionDuringDecision(state, action.Action)));
            OfferChannelPayment(state, player, actions);
            actions.Add(new LegalAction(new ConcedeAction { Player = player }, "Concede"));
            return actions;
        }

        if (state.PendingDecisions.Count > 0)
        {
            actions.Add(new LegalAction(new ConcedeAction { Player = player }, "Concede"));
            return actions;
        }

        // CR 509.1b: the declare-blockers step belongs to the player being attacked, who does not
        // hold priority at that point. This is checked before the priority gate below, because a
        // blocker declaration is decided by declaring, not by holding priority - and in a duel the
        // two happen to be the same seat, which is why this only surfaced with three players.
        if (state.PhaseContext is MagicCombatContext blocking &&
            blocking.Current == CombatStep.DeclareBlockers &&
            blocking.DefendingPlayer.IsValid)
        {
            if (BlockDeclarationPlayer(state, blocking) == player)
                actions.AddRange(GetBlockerActions(state, player, blocking));

            // A non-defending seat waits; a synthetic declaration would race the
            // defender's real command and can arrive after the step has advanced.

            actions.Add(new LegalAction(new ConcedeAction { Player = player }, "Concede"));
            return actions;
        }

        // CR 508.1d: the declare-attackers step belongs to the active player. This is handled before
        // the priority gate for the same reason as the blockers step above: after attackers are
        // declared the priority holder is not necessarily the seat that acts next, and a client that
        // only asks the priority holder would be offered nothing at all.
        if (state.PhaseContext is MagicCombatContext declaring &&
            declaring.Current == CombatStep.DeclareAttackers)
        {
            if (AttackDeclarationPlayer(state, declaring) == player)
            {
                actions.AddRange(GetAttackerActions(state, player, declaring));
            }
            // Seats that are not declaring wait for the active player's action.

            actions.Add(new LegalAction(new ConcedeAction { Player = player }, "Concede"));
            return actions;
        }

        // CR 510.1 and 702.22k: the damage chooser need not be the priority holder or even
        // the attacking player. Check the step owner before the priority gate to avoid a stall.
        if (state.PhaseContext is MagicCombatContext { Current: CombatStep.AssignDamage })
        {
            if (StepOwner(state) == player && state.Stack.Count == 0 && state.PendingDecisions.Count == 0)
                actions.AddRange(GetDamageActions(state, player));
            actions.Add(new LegalAction(new ConcedeAction { Player = player }, "Concede"));

            return actions;
        }

        // CR 805.5a: with shared team turns every player of the team holding priority may act; only
        // the player whose answer the team's round is waiting for is offered the pass.
        if (HoldsPriority(state, player))
        {
            if (state.PhaseContext is null
                || state.PhaseContext is MagicCombatContext combat && combat.Current.IsPriorityWindow())
            {
                var castOffers = WithHybridOffers(state, WithBuybackOffers(state, WithBargainOffers(state, WithConspireOffers(state, WithTeamworkOffers(state, WithCasualtyOffers(state, WithMultikickerOffers(state, WithAwakenOffers(state, WithKickedOffers(state, GetPlayCardActions(state, player).Concat(GetPreparedActions(state, player)).Concat(GetFlashbackActions(state, player)).Concat(GetAftermathActions(state, player))
                    .Concat(GetAdventureActions(state, player)).Concat(GetLandBackActions(state, player))
                    .Concat(GetEvokeActions(state, player)).Concat(GetDashActions(state, player)).Concat(GetImpendingActions(state, player)).Concat(GetEscapeActions(state, player)).Concat(GetPlotActions(state, player)).Concat(GetImpulseFreeActions(state, player)).Concat(GetWarpActions(state, player)).Concat(GetBlitzActions(state, player)).Concat(GetForetellActions(state, player)).Concat(GetJumpStartActions(state, player)).Concat(GetRetraceActions(state, player)).Concat(GetConditionalCostActions(state, player)).Concat(GetFlashPayActions(state, player)).Concat(GetMayhemActions(state, player)).Concat(GetGraveyardConditionCastActions(state, player)).Concat(GetSneakActions(state, player)).Concat(GetEmergeActions(state, player)).Concat(GetWebSlingingActions(state, player)).Concat(GetBorderpostActions(state, player)).Concat(GetDisturbActions(state, player)).Concat(GetOverloadActions(state, player))
                    .Concat(GetMorphActions(state, player)).Concat(GetConvokeActions(state, player)).Concat(GetConvokeXActions(state, player))))))))))).SelectMany(offer => MuldrothaPermission.Expand(state, offer)).ToList();
                actions.AddRange(ChannelCastManaCapacity(state, player) > 0
                    ? castOffers.Select(offer => DescribeDeferredCastCost(state, offer)) : castOffers);
                actions.AddRange(GetAbilityActions(state, player));
                OfferChannelPayment(state, player, actions);
                OfferPlanarRoll(state, player, actions);
            }

            // CR 508.1d / 509.1b: the declare-attackers and declare-blockers steps are decided by an
            // explicit declaration, so no pass is offered there. Priority cannot leave those steps.
            var awaitingDeclaration = state.PhaseContext is MagicCombatContext step
                                      && (step.Current == CombatStep.DeclareAttackers ||
                                          step.Current == CombatStep.DeclareBlockers);

            if (!awaitingDeclaration && state.PriorityPlayer == player)
                actions.Add(new LegalAction(new PassPriorityAction { Player = player }, "Pass priority"));
        }

        actions.Add(new LegalAction(new ConcedeAction { Player = player }, "Concede"));
        return actions;
    }

    /// <summary>The graveyard card whose offers are being built under Muldrotha's permission (MuldrothaPermission.Expand types them).</summary>
    private CardInstanceId? _muldrothaOffer;

    private IEnumerable<LegalAction> GetPlayCardActions(MatchState state, PlayerId player)
    {
        try
        {
            foreach (var offer in GetPlayCardActionsUntyped(state, player))
                yield return offer;
        }
        finally { _muldrothaOffer = null; }
    }

    private IEnumerable<LegalAction> GetPlayCardActionsUntyped(MatchState state, PlayerId player)
    {
        var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, player));
        var commandZone=state.Zone(ZoneId.Of(ZoneKind.CommandZone,player));
        foreach (var id in hand.Order.Concat(commandZone.Order.Where(id=>CanCastFromCommandZone(state,state.Cards.Get(id),player)))
                     .Concat(ImpulsePermission.Playable(state, player)).Concat(MonkClassExile.Playable(state, player))
                     .Concat(RogueClassExile.Playable(state, player)).Concat(OtherZoneLandPlays.Playable(state, player))
                     .Concat(LibraryTopPermissions.Playable(state, player))
                     .Concat(MuldrothaPermission.Playable(state, player))
                     .Concat(Warp.Playable(state, player)))
        {
            _muldrothaOffer = state.Cards.Get(id).Zone.Kind == ZoneKind.Graveyard && MuldrothaPermission.Playable(state, player).Contains(id) ? id : null;
            var def = state.Cards.GetDefinition(id);
            if (_pool.GetSplitSpellPrograms(def.Id) is { } faces)
            {
                foreach (var offer in GetSplitCastActions(state, player, id, faces)) yield return offer;
                continue;
            }
            if (ElementalBlastRecipe.Candidate(def) is { } blast)
            {
                foreach (var offer in GetElementalBlastActions(state, player, id, def, blast)) yield return offer;
                continue;
            }
            if (_pool.ModalSpellModes(def) is { } modalModes)
            {
                foreach (var offer in GetModalCastActions(state, player, id, def, modalModes)) yield return offer;
                continue;
            }
            if (ModalExileSweepRecipe.Knows(def.Name))
            {
                if (ModalExileSweepRecipe.AcceptedEffect(_pool, def) is { } modal)
                    foreach (var choices in modal.Selections())
                    {
                        var play = new PlayCardAction { Player = player, Card = id, ChosenModes = choices };
                        if (Validate(state, play).Accepted)
                            yield return new LegalAction(play, def.Name + ": " + modal.SelectionLabel(choices), def.Name);
                    }
                continue;
            }
            if (SpellBlastRecipe.Matches(def))
            {
                foreach (var offer in SpellBlastOffers(state, player, id)) yield return offer;
                continue;
            }
            // Conflagrate: X is announced for the mana cost and the discard-X additional cost.
            if (ConflagrateRecipe.Matches(def) && _pool.HasSpell(def.Id))
            {
                var handCards = state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Where(candidate => candidate != id).ToArray();
                var offered = 0;
                foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                foreach (var amount in Enumerable.Range(0, handCards.Length + 1))
                foreach (var combo in ConflagrateRecipe.Combinations(handCards, amount))
                {
                    if (++offered > 512) break;
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                        PlayerTargets = target.Players, ChosenModes = [XValue.Choice(amount), ConflagrateRecipe.Choice], ChosenCostCards = combo };
                    if (Validate(state, cast).Accepted)
                        yield return new LegalAction(cast, FormattableString.Invariant($"{def.Name} (X = {amount}, discard {amount})"), def.Name);
                }
                continue;
            }
            // Toxic Deluge: X is announced for the additional life cost, budgeted by life total.
            if (ToxicDeluge.IsAdditionalXLife(def) && _pool.HasSpell(def.Id))
            {
                var life = state.Player(player).Life;
                foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                {
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards,
                        PlayerTargets = target.Players, ChosenModes = [XValue.Choice(0)] };
                    if (!Validate(state, cast).Accepted) continue;
                    foreach (var amount in Enumerable.Range(0, (int)Math.Clamp(life + 1, 0, 63)).Select(value => (long)value)
                        .Concat(life >= 63 ? new[] { (long)life } : Array.Empty<long>()))
                        yield return new LegalAction(cast with { ChosenModes = [XValue.Choice((int)amount)] },
                            FormattableString.Invariant($"{def.Name} (X = {amount})"), def.Name);
                }
                continue;
            }
            // Volcanic Eruption: X is announced for the cost and is also the target count.
            if (VolcanicEruptionRecipe.Matches(def) && _pool.HasSpell(def.Id))
            {
                if (!MagicPrintedManaCost.IsSupported(def)) continue;
                var printed = _pool.GetManaCost(def);
                var remaining = Math.Min(MagicMana.Total(state, player) + ChannelCastManaCapacity(state, player), int.MaxValue)
                    - printed.Colors.Count;
                var budget = remaining - printed.Value - SpellGenericAdjustment(state, state.Cards.Get(id), def, player);
                if (budget < 0) continue;
                var max = Math.Min(int.MaxValue, budget / VariableEntryCreatureRecipe.XSymbols(def));
                var spec = (AnnouncedXTargetsSpec)_pool.GetTargetSpecs(def).Single();
                var mountains = spec.GetLegalTargets(state, player)
                    .Where(mountain => CanTargetByShroudAndHexproof(state, player, mountain, Teams)).ToArray();
                var offered = 0;
                var upper = (int)Math.Min(Math.Min(max, mountains.Length), 63);
                foreach (var amount in Enumerable.Range(0, upper + 1))
                    foreach (var combo in ConflagrateRecipe.Combinations(mountains, amount))
                    {
                        if (++offered > 512) break;
                        var cast = new PlayCardAction { Player = player, Card = id, Targets = combo, ChosenModes = [XValue.Choice(amount)] };
                        if (Validate(state, cast).Accepted)
                            yield return new LegalAction(cast, FormattableString.Invariant($"{def.Name} (X = {amount})"), def.Name);
                    }
                continue;
            }
            if (RequiresX(def))
            {
                if (!MagicPrintedManaCost.IsSupported(def)) continue;
                // Shoal pitch: exile a matching hand card (X = its mana value) instead of mana.
                if (ShoalCast.IsShoal(def) && PitchCast.Of(def) is { } shoalPitch)
                    foreach (var pitchCard in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
                                 .Where(pitchId => PitchCast.IsEligible(state, player, pitchId, shoalPitch)))
                        foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                        {
                            var pitchCast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards,
                                StackTargets = target.Stack, PlayerTargets = target.Players,
                                ChosenModes = [PitchCast.Choice,
                                    XValue.Choice(_pool.GetManaCost(state.Cards.GetDefinition(pitchCard)).TotalRequired)],
                                ChosenCostCards = [pitchCard] };
                            if (Validate(state, pitchCast).Accepted)
                                yield return new LegalAction(pitchCast, $"Pitch {def.Name}", def.Name);
                        }
                var printed = _pool.GetManaCost(def);
                var remaining = Math.Min(MagicMana.Total(state, player) + ChannelCastManaCapacity(state, player), int.MaxValue)
                    - printed.Colors.Count;
                var budget = remaining - printed.Value - SpellGenericAdjustment(state, state.Cards.Get(id), def, player);
                if (budget < 0)
                {
                    // Nothing floats yet: the card is still offered once per target, X asked afterwards (AskX.cs).
                    foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                        if (AskedXOffer(state, new PlayCardAction { Player = player, Card = id, Targets = target.Cards,
                                StackTargets = target.Stack, PlayerTargets = target.Players, ChosenModes = [XValue.Choice(0)] }, def) is { } askedX)
                            yield return askedX;
                    continue;
                }
                var max = Math.Min(int.MaxValue, budget / VariableEntryCreatureRecipe.XSymbols(def));
                foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                {
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards,
                        StackTargets = target.Stack, PlayerTargets = target.Players, ChosenModes = [XValue.Choice(0)] };
                    // X asked afterwards, funded from the pool and the untapped sources (AskX.cs).
                    if (AskedXOffer(state, cast, def) is { } askedX) yield return askedX;
                    if (!Validate(state, cast).Accepted) continue;
                    // Keep ordinary menus exact and bound extreme mana pools. The server still
                    // validates any explicitly submitted affordable X, not just menu examples.
                    foreach (var amount in Enumerable.Range(0, (int)Math.Clamp(max + 1, 0, 63)).Select(value => (long)value)
                        .Concat(max >= 63 ? new[] { max } : Array.Empty<long>())
                        .Where(value => !AnnouncedXSpell.Matches(def) || AnnouncedXSpell.Supports(def, (int)value))
                        // "Spend only black mana on X.": the pool's total says too much about how large X may be.
                        .Where(value => value == 0 || SpendOnlyX.ColorsOf(def) is null
                            || Validate(state, cast with { ChosenModes = [XValue.Choice((int)value)] }).Accepted))
                        yield return new LegalAction(cast with { ChosenModes = [XValue.Choice((int)amount)] },
                            FormattableString.Invariant($"{def.Name} (X = {amount})"), def.Name);
                }
                continue;
            }
            if (BestowRecipe.Read(def) is { })
                foreach (var offer in GetBestowCastActions(state, player, id, def)) yield return offer;
            var specs = _pool.GetTargetSpecs(def);

            // A card that needs targets produces one legal action per legal target combination.
            // Emitting a single targetless action would be a lie: the client would let the player
            // commit an action the server must then reject.
            if (specs.Count == 0)
            {
                var play = new PlayCardAction { Player = player, Card = id };
                var sacrifices = MagicCastingSacrificeCosts.Knows(def);
                foreach (var choice in sacrifices ? MagicCastingSacrificeCosts.Choices(state, _pool.SpellEntryOf(def.Id), play)
                             : MagicCastingDiscardCosts.Choices(state, _pool.SpellEntryOf(def.Id), play))
                {
                    if (Validate(state, choice).Accepted)
                        yield return new LegalAction(choice, IsLand(def) ? "Play land" : "Play", def.Name)
                            { PresentationHint = sacrifices ? ActionPresentationHint.SacrificeCastingCost : null };
                    // Without paying the mana cost while a commander is under the caster's control (Flawless Maneuver).
                    if (CommanderFreeCast.IsOpen(state, player, def)
                        && choice with { ChosenModes = [.. choice.ChosenModes, CommanderFreeCast.Choice] } is var freeCast
                        && Validate(state, freeCast).Accepted)
                        yield return new LegalAction(freeCast, $"Cast {def.Name} without paying its mana cost", def.Name);
                    // Splice: reveal a hand card and pay its splice cost on top (CR 702.47).
                    foreach (var spliceCard in Splice.Candidates(state, _pool, state.Cards.Get(id), def, player))
                    {
                        var spliced = choice with { ChosenModes = [.. choice.ChosenModes, Splice.ChoiceFor(spliceCard)] };
                        if (Validate(state, spliced).Accepted)
                            yield return new LegalAction(spliced, $"Play {def.Name} (spliced)", def.Name);
                    }
                    if (PhyrexianMana.ColorsOf(def.PrintedManaCost) is { } phyrexianSymbols)
                        foreach (var phyrexianOffer in PhyrexianLifeOffers(state, choice, phyrexianSymbols.Count))
                            yield return phyrexianOffer;
                    foreach (var sacrificeOffer in CastSacrificeOffers(state, choice))
                        yield return sacrificeOffer;
                    foreach (var returnOffer in CastReturnOffers(state, choice))
                        yield return returnOffer;
                    foreach (var tapOrPayOffer in CastTapOrPayOffers(state, choice))
                        yield return tapOrPayOffer;
                    foreach (var exileOffer in ExileCastOffers(state, choice))
                        yield return exileOffer;
                    foreach (var giftOffer in GiftCastOffers(state, choice))
                        yield return giftOffer;
                }
                continue;
            }

            // Several one-object targets and more than a short list of sets: one offer, the targets asked afterwards (AskTargets).
            if (AskTargets.Applies(specs) && AskTargets.PlainCast(def) && !MagicCastingSacrificeCosts.Knows(def) && InvigorateAlt.LifeOf(def) == 0)
            {
                foreach (var asked in AskedPlainTargetOffers(state, player, id, def, specs)) yield return asked;
                continue;
            }
            foreach (var combination in EnumerateTargetCombinations(state, specs, Teams, id))
            {
                var play = new PlayCardAction
                {
                    Player = player,
                    Card = id,
                    Targets = combination.Cards,
                    StackTargets = combination.Stack,
                    PlayerTargets = combination.Players,
                };

                // A legal target can also be the chosen sacrifice. It becomes illegal only after payment.
                if (MagicCastingSacrificeCosts.Knows(def))
                {
                    foreach (var choice in MagicCastingSacrificeCosts.Choices(state, _pool.SpellEntryOf(def.Id), play))
                        if (Validate(state, choice).Accepted)
                            yield return new LegalAction(choice, $"Play {def.Name}", def.Name)
                                { PresentationHint = ActionPresentationHint.SacrificeCastingCost };
                    continue;
                }
                if (Validate(state, play).Accepted)
                    yield return new LegalAction(play, specs is [GraveyardHandReturnTargets]
                        ? GraveyardReturnOfferLabel(state, def, play.Targets) : $"Play {def.Name}", def.Name);
                // Invigorate: the alternative cost (an opponent gains life) needs no mana.
                if (InvigorateAlt.LifeOf(def) > 0 && InvigorateAlt.ControlsForest(state, player))
                    foreach (var opponent in OpponentsOf(state, player))
                    {
                        var altCast = play with { ChosenModes = [InvigorateAlt.Choice], PlayerTargets = [opponent] };
                        if (Validate(state, altCast).Accepted)
                            yield return new LegalAction(altCast, $"Cast {def.Name} (opponent gains life)", def.Name);
                    }
                // Pitch casts (Force of Will, Pyrokinesis): exile a matching hand card instead of paying mana.
                // A Shoal pitch also announces X = the exiled card's mana value.
                if (PitchCast.Of(def) is { } pitch)
                    foreach (var pitchCard in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
                                 .Where(pitchId => PitchCast.IsEligible(state, player, pitchId, pitch)))
                    {
                        var pitchCast = ShoalCast.IsShoal(def)
                            ? play with
                            {
                                ChosenModes = [PitchCast.Choice,
                                    XValue.Choice(_pool.GetManaCost(state.Cards.GetDefinition(pitchCard)).TotalRequired)],
                                ChosenCostCards = [pitchCard],
                            }
                            : play with { ChosenModes = [PitchCast.Choice], ChosenCostCards = [pitchCard] };
                        if (Validate(state, pitchCast).Accepted)
                            yield return new LegalAction(pitchCast, $"Pitch {def.Name}", def.Name);
                    }
                // Flare casts: sacrifice a nontoken creature of the printed color instead of paying mana.
                if (Flare.Of(def) is { } flare)
                    foreach (var victim in state.Battlefields
                                 .Where(candidate => Flare.IsEligible(state, player, candidate.Id, flare))
                                 .Select(candidate => candidate.Id))
                    {
                        var flareCast = play with { ChosenModes = [Flare.Choice], ChosenCostCards = [victim] };
                        if (Validate(state, flareCast).Accepted)
                            yield return new LegalAction(flareCast, $"Flare {def.Name}", def.Name);
                    }
                // Foil casts: discard an Island card and another card instead of paying mana.
                if (FoilCast.Of(def))
                    foreach (var island in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
                                 .Where(candidate => FoilCast.IsIslandCard(state, player, candidate)))
                        foreach (var other in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
                                     .Where(candidate => FoilCast.IsOtherCard(state, player, id, island, candidate)))
                        {
                            var foilCast = play with { ChosenModes = [FoilCast.Choice], ChosenCostCards = [island, other] };
                            if (Validate(state, foilCast).Accepted)
                                yield return new LegalAction(foilCast, $"Foil {def.Name}", def.Name);
                        }
                // Exile additional cost (mandatory, Weigh Down): exile a creature card from your graveyard.
                foreach (var exileOffer in ExileCastOffers(state, play))
                    yield return exileOffer;
                // Discard-or-pay additional cost (mandatory): pay the printed amount, or discard a hand card.
                if (DiscardOrPay.Of(def) is not null)
                {
                    var payCast = play with { ChosenModes = [.. play.ChosenModes, DiscardOrPay.PayMode] };
                    if (Validate(state, payCast).Accepted)
                        yield return new LegalAction(payCast, $"Cast {def.Name} (pay)", def.Name);
                    foreach (var discardCard in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Where(candidate => candidate != id))
                    {
                        var discardCast = play with { ChosenModes = [.. play.ChosenModes, DiscardOrPay.DiscardMode], ChosenCostCards = [discardCard] };
                        if (Validate(state, discardCast).Accepted)
                            yield return new LegalAction(discardCast, $"Cast {def.Name} (discard)", def.Name);
                    }
                }
                // Phyrexian life variants (CR 107.4f): pay some symbols with life instead of mana.
                if (PhyrexianMana.ColorsOf(def.PrintedManaCost) is { } phyrexianSymbols)
                    foreach (var phyrexianOffer in PhyrexianLifeOffers(state, play, phyrexianSymbols.Count))
                        yield return phyrexianOffer;
                // Sacrifice additional cost variants (mandatory): sacrifice, pay, or discard as printed.
                foreach (var sacrificeOffer in CastSacrificeOffers(state, play))
                    yield return sacrificeOffer;
                // Return additional cost variants (mandatory): return the printed permanents.
                foreach (var returnOffer in CastReturnOffers(state, play))
                    yield return returnOffer;
                // Tap/blight-or-pay additional cost variants (mandatory).
                foreach (var tapOrPayOffer in CastTapOrPayOffers(state, play))
                    yield return tapOrPayOffer;
                // Gift variants of this combination (the promised count may differ from the plain one).
                foreach (var giftOffer in GiftCastOffers(state, play))
                    yield return giftOffer;
                // Reveal additional cost variants (mandatory): reveal a creature card from hand.
                if (def.OracleText.Split('$').Select(field => field.Trim()).Any(field => RevealCastCost.IsLine(field, def.Name)))
                    foreach (var revealed in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
                                 .Where(candidate => RevealCastCost.IsEligible(state, player, id, candidate)))
                    {
                        var revealCast = play with { ChosenModes = [.. play.ChosenModes, RevealCastCost.Choice], ChosenCostCards = [revealed] };
                        if (Validate(state, revealCast).Accepted)
                            yield return new LegalAction(revealCast, $"Cast {def.Name} (reveal)", def.Name);
                    }
                // Discard additional cost variants (mandatory): discard the chosen hand cards.
                foreach (var discardChoice in MagicCastingDiscardCosts.Choices(state, _pool.SpellEntryOf(def.Id), play))
                    if (discardChoice.ChosenCostCards.Count > 0 && Validate(state, discardChoice).Accepted)
                        yield return new LegalAction(discardChoice, $"Cast {def.Name} (discard)", def.Name);
                // Life-instead-of-mana variant (Rouse): pay the printed life, no mana.
                if (LifeInsteadCost.Of(def) is { } lifeInstead && LifeInsteadCost.ControlsLand(state, player, lifeInstead.LandType))
                {
                    var lifeCast = play with { ChosenModes = [.. play.ChosenModes, LifeInsteadCost.Choice] };
                    if (Validate(state, lifeCast).Accepted)
                        yield return new LegalAction(lifeCast, $"Cast {def.Name} (pay life)", def.Name);
                }
                // Without paying the mana cost while a commander is under the caster's control (Fierce Guardianship, Deflecting Swat).
                if (CommanderFreeCast.IsOpen(state, player, def))
                {
                    var freeCast = play with { ChosenModes = [.. play.ChosenModes, CommanderFreeCast.Choice] };
                    if (Validate(state, freeCast).Accepted)
                        yield return new LegalAction(freeCast, $"Cast {def.Name} without paying its mana cost", def.Name);
                }
                // Raid alternate cost (Admiral's Order): pay the printed alt cost instead of mana.
                if (RaidAltCast.Of(def) is not null && RaidAltCast.AttackedThisTurn(state, player))
                {
                    var raidCast = play with { ChosenModes = [.. play.ChosenModes, RaidAltCast.Choice] };
                    if (Validate(state, raidCast).Accepted)
                        yield return new LegalAction(raidCast, $"Cast {def.Name} (raid)", def.Name);
                }
                // Splice: reveal a hand card and pay its splice cost on top (CR 702.47).
                foreach (var spliceCard in Splice.Candidates(state, _pool, state.Cards.Get(id), def, player))
                {
                    var spliced = play with { ChosenModes = [.. play.ChosenModes, Splice.ChoiceFor(spliceCard)] };
                    if (Validate(state, spliced).Accepted)
                        yield return new LegalAction(spliced, $"Play {def.Name} (spliced)", def.Name);
                }
            }
        }
    }

    private static bool IsLand(CardDefinition def) => def.HasType(MagicCardTypes.Land);

    /// <summary>
    /// All legal target combinations for a card. Bounded so a pathological board size cannot turn
    /// a single legal-action query into an unbounded search.
    /// </summary>
    private IEnumerable<(IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players)> EnumerateTargetCombinations(
        MatchState state,
        IReadOnlyList<ITargetSpec> specs,
        IEnumerable<IReadOnlyList<PlayerId>> teams,
        CardInstanceId source = default,
        IReadOnlyList<string>? announcedColors = null)
    {
        const int maxCombinations = 512;
        var emitted = 0;

        if (specs is [DividedDamageTargetSpec divided])
        {
            foreach (var offer in EnumerateDividedDamageOffers(state, divided, source, maxCombinations, announcedColors))
                yield return offer;
            yield break;
        }
        if (specs is [DividedDamageAmongSpec among])
        {
            foreach (var offer in EnumerateDividedAmongOffers(state, among, source, maxCombinations, announcedColors))
                yield return offer;
            yield break;
        }
        if (specs is [DividedCountersAmongSpec dividedCounters])
        {
            foreach (var offer in EnumerateDividedCountersAmongOffers(state, dividedCounters, source, maxCombinations, announcedColors))
                yield return offer;
            yield break;
        }
        if (specs is [OneOrTwoDamageTargetsSpec oneOrTwoDamage])
        {
            foreach (var offer in EnumerateOneOrTwoDamageTargetOffers(state, oneOrTwoDamage, source, maxCombinations, announcedColors))
                yield return offer;
            yield break;
        }
        if (specs is [EvenDivideTargetsSpec evenDivide])
        {
            foreach (var offer in EnumerateEvenDivideOffers(state, evenDivide, source, maxCombinations, announcedColors))
                yield return offer;
            yield break;
        }
        if (specs is [UpToTargetsSpec upTo])
        {
            foreach (var offer in EnumerateUpToTargetOffers(state, upTo, source, maxCombinations, announcedColors))
                yield return offer;
            yield break;
        }
        if (specs is [CardsInSingleGraveyardTargetSpec singleGraveyard])
        {
            foreach (var offer in EnumerateCardsInSingleGraveyardTargetOffers(state, singleGraveyard, source, maxCombinations, announcedColors))
                yield return offer;
            yield break;
        }
        if (specs is [AnyNumberPlayerTargetsSpec])
        {
            foreach (var offer in EnumerateAnyNumberPlayerTargetOffers(state, maxCombinations))
                yield return offer;
            yield break;
        }
        if (specs is [GraveyardHandReturnTargets graveyard])
        {
            foreach (var cards in EnumerateUpToTwoGraveyardTargets(state, graveyard, maxCombinations))
                yield return (cards, Array.Empty<StackItemId>(), Array.Empty<PlayerId>());
            yield break;
        }
        // "up to one target ...": no target is one more legal choice (CR 601.2c).
        if (UpToOneTarget.AllowsNone(specs))
            yield return (Array.Empty<CardInstanceId>(), Array.Empty<StackItemId>(), Array.Empty<PlayerId>());

        // A combined modal program can carry a fixed-count "N target" slot (Blinding Beam's "Tap two
        // target creatures." beside its entwined mode); enumerate its fixed card slots one by one.
        var enumerated = new List<ITargetSpec>();
        foreach (var spec in specs)
        {
            if (spec is UpToTargetsSpec upFixed && upFixed.Min == upFixed.Max && upFixed.Min > 1)
            {
                var slot = MultiTargetGroup.Group(upFixed.Single);
                for (var fixedSlot = 0; fixedSlot < upFixed.Min; fixedSlot++) enumerated.Add(slot);
            }
            else enumerated.Add(spec);
        }

        var perSpec = new List<IReadOnlyList<(CardInstanceId? Card, StackItemId? Stack, PlayerId? Player)>>();
        foreach (var spec in enumerated)
        {
            // Target status restrictions belong to the spec, not to every spell or ability.
            // Stack objects are not physical cards; preserve the separate channels in each offer.
            List<(CardInstanceId? Card, StackItemId? Stack, PlayerId? Player)> legal;
            if (spec is DamageTargetSpec damage)
            {
                var players = damage.GetLegalPlayerTargets(state, state.PriorityPlayer)
                    .Where(id => !PlayerProtection.FromEverything(state, id) && !GainPlayerHexproofUntilEndOfTurnEffect.Holds(state, id)
                        && !PlayerHexproofStatics.HoldsFor(state, id, state.PriorityPlayer) && !PlayerShroudStatics.HoldsFor(state, id)).ToList();
                // Reserve living-player offers inside the existing cap; retain normal card-first ordering.
                legal = damage.GetLegalTargets(state, state.PriorityPlayer)
                    .Take(Math.Max(0, maxCombinations - players.Count))
                    .Select(id => ((CardInstanceId?)id, (StackItemId?)null, (PlayerId?)null)).ToList();
                legal.AddRange(players.Select(id => ((CardInstanceId?)null, (StackItemId?)null, (PlayerId?)id)));
            }
            else if (spec is ISpellOrPermanentTarget hybrid)
            {
                // One object from either channel (a spell on the stack or a nonland permanent), card offers first.
                var stackIds = hybrid.GetLegalStackTargets(state, state.PriorityPlayer).ToList();
                legal = hybrid.GetLegalTargets(state, state.PriorityPlayer)
                    .Take(Math.Max(0, maxCombinations - stackIds.Count))
                    .Select(id => ((CardInstanceId?)id, (StackItemId?)null, (PlayerId?)null)).ToList();
                legal.AddRange(stackIds.Select(id => ((CardInstanceId?)null, (StackItemId?)id, (PlayerId?)null)));
            }
            else legal = spec is PlayerTargetSpec player
                ? player.GetLegalPlayerTargets(state, state.PriorityPlayer, teams)
                    .Where(id => !PlayerProtection.FromEverything(state, id) && !GainPlayerHexproofUntilEndOfTurnEffect.Holds(state, id)
                        && !PlayerHexproofStatics.HoldsFor(state, id, state.PriorityPlayer, teams) && !PlayerShroudStatics.HoldsFor(state, id))
                    .Select(id => ((CardInstanceId?)null, (StackItemId?)null, (PlayerId?)id)).ToList()
                : spec is StackTargetSpec stack ? stack.GetLegalStackTargets(state, state.PriorityPlayer)
                    .Select(id => ((CardInstanceId?)null, (StackItemId?)id, (PlayerId?)null)).ToList()
                : (spec is EntryPermanentTargetSpec permanent ? permanent.GetLegalTargets(state, state.PriorityPlayer, teams)
                    : spec.GetLegalTargets(state, state.PriorityPlayer))
                    .Where(id => state.Cards.TryGet(id) is not null)
                    .Where(id => !(spec is EntryPermanentTargetSpec { Another: true } && source.IsValid && id == source))
                    .Select(id => ((CardInstanceId?)id, (StackItemId?)null, (PlayerId?)null)).ToList();
            // A multi-spec program's "up to N" slot may also be left empty (CR 601.2c).
            if (spec is UpToTargetsSpec { Min: 0 }) legal.Add((null, null, null));

            if (legal.Count == 0)
                yield break;

            perSpec.Add(legal);
        }

        IEnumerable<(IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players)> Recurse(
            int index, List<CardInstanceId> cards, List<StackItemId> stack, List<PlayerId> players)
        {
            if (index == perSpec.Count)
            {
                yield return (cards.ToList(), stack.ToList(), players.ToList());
                yield break;
            }

            foreach (var candidate in perSpec[index])
            {
                // CR 115.3: the slots of one "N target" word name different objects (in slot order, so each set once).
                if (candidate.Card is { } repeated && MultiTargetGroup.IsGroup(enumerated[index]) && index > 0 && ReferenceEquals(enumerated[index - 1], enumerated[index])
                    && cards.Count > 0 && repeated.Value <= cards[^1].Value) continue;
                if (candidate.Card is { } cardId) cards.Add(cardId);
                else if (candidate.Stack is { } stackId) stack.Add(stackId);
                else if (candidate.Player is { } playerId) players.Add(playerId);
                foreach (var result in Recurse(index + 1, cards, stack, players))
                    yield return result;
                if (candidate.Card.HasValue) cards.RemoveAt(cards.Count - 1);
                else if (candidate.Stack.HasValue) stack.RemoveAt(stack.Count - 1);
                else if (candidate.Player.HasValue) players.RemoveAt(players.Count - 1);
            }
        }

        foreach (var combination in Recurse(0, new List<CardInstanceId>(), new List<StackItemId>(), new List<PlayerId>()))
        {
            if (emitted++ >= maxCombinations)
                yield break;

            yield return combination;
        }
    }

    private IEnumerable<LegalAction> GetAbilityActions(MatchState state, PlayerId player)
    {
        foreach (var legal in GetVanguardActions(state, player)) yield return legal;
        foreach (var legal in GetCyclingActions(state, player)) yield return legal;
        foreach (var legal in GetCommandZoneNinjutsuActions(state, player)) yield return legal;
        foreach (var legal in GetGraveyardActivationActions(state, player)) yield return legal;
        foreach (var legal in GetUnmorphActions(state, player)) yield return legal;
        foreach (var card in state.Cards.All().Where(c => c.Zone.Kind == ZoneKind.Battlefield && !c.IsFaceDown).ToList())
        {
            var def = state.Cards.GetDefinition(card.Id);
            var controlsPermanent = card.Controller == player;
            if (!controlsPermanent && def.Name != VariableEntryCreatureActivations.FeralHydraName
                && !FlailingCreatureRecipe.Knows(def.Name) && !MongerDamageRecipe.Knows(def.Name) && def.Name != SailmongerRecipe.Name
                && !PublicDefensiveActivationRecipe.Knows(def.Name) && !PublicDiscardActivationRecipe.Knows(def.Name)
                && !PublicTimedActivationRecipe.AllowsPublicActivation(def.Name) && !PublicKeywordLossRecipe.Knows(def.Name)
                && !PublicLandAndGraveyardActivationRecipe.Knows(def.Name) && !GlitteringCatRecipe.Knows(def.Name)
                && def.Name is not (InfiniteHourglassRecipe.Name or ArmageddonClockRecipe.Name)) continue;

            foreach (var ability in GetCurrentActivatedAbilities(state, card))
            {
                if (!controlsPermanent && !CanActivateWithoutControl(def, ability)) continue;
                if (ability.Targets.Count == 0)
                {
                    var action = new ActivateAbilityAction
                    {
                        Player = player,
                        Card = card.Id,
                        AbilityId = ability.Id,
                    };

                    foreach (var costChoice in MagicActivationCardCosts.Choices(state, ability, action))
                    foreach (var dual in DualManaChoices.Expand(state, ability, costChoice,
                        player => ((IGameRules)this).OpponentsOf(state, player)))
                    foreach (var xChoice in XCostActivation.Expand(state, ability, dual))
                    foreach (var hybrid in HybridManaCost.Expand(ability, xChoice))
                    foreach (var counterChoice in CounterMana.Expand(state, ability, hybrid))
                    foreach (var choice in SacrificeSubtypeMana.Expand(state, ability, counterChoice))
                        if (Validate(state, choice).Accepted)
                        {
                            var symbol = DualManaChoices.DisplaySymbol(state, ability, choice,
                                player => ((IGameRules)this).OpponentsOf(state, player));
                            var labelSymbol = DualManaChoices.ChoiceSymbol(state, ability, choice,
                                player => ((IGameRules)this).OpponentsOf(state, player));
                            var label = ability.Costs is [HybridFilterCost, TapCost]
                                ? $"{choice.ChosenModes[0]}, {{T}}: {choice.ChosenModes[1]}"
                                : ability.Costs is [MagicManaCost generic, HybridActivationCost]
                                    ? $"{generic.Cost.Describe()}{choice.ChosenModes[0]}: {ability.Name}"
                                : labelSymbol is null ? ability.Name : ability.Name + " " + labelSymbol;
                            yield return new LegalAction(choice, label, def.Name)
                                { DisplaySymbol = symbol ?? ManaDisplaySymbol(state, ability, choice), PresentationHint = AbilityPresentationHint(ability),
                                  ResourceGain = FixedResourceGain(state, ability, choice) };
                        }

                    continue;
                }

                // The same two refusals ValidateActivation gives a tap-symbol cost (CR 302.6, 602.5b), asked once before every target
                // combination is built and validated: a board of summoning-sick tokens with a targeted {T} ability made each list take seconds.
                if (ability.Costs.Any(cost => cost is TapCost)
                    && (card.IsTapped || card.HasSummoningSickness && HasCurrentType(state, card.Id, MagicCardTypes.Creature) && !HasHaste(state, card)))
                    continue;

                // CR 802.2a: enumerated with "defending player" scoped to this permanent (MagicRules.PerAttackerDefendingPlayer.cs).
                foreach (var combination in TargetCombinationsOfActivation(state, ability, card))
                {
                    var targeted = new ActivateAbilityAction
                    {
                        Player = player,
                        Card = card.Id,
                        AbilityId = ability.Id,
                        Targets = combination.Cards,
                        StackTargets = combination.Stack,
                        PlayerTargets = combination.Players,
                    };

                    var selectsSacrifice = MagicActivationCardCosts.SelectsSacrifice(ability);
                    IEnumerable<ActivateAbilityAction> choices = (TargetedCostCardSelection.SelectsCostCards(ability) ? TargetedCostCardSelection.Offers(state, ability, targeted)
                        : selectsSacrifice || ability.Costs.Any(cost => cost is DiscardCost) ? MagicActivationCardCosts.Choices(state, ability, targeted) : [targeted])
                        .SelectMany(choice => XCostActivation.Expand(state, ability, choice))
                        .SelectMany(choice => HybridManaCost.Expand(ability, choice));
                    foreach (var choice in choices)
                        if (Validate(state, choice).Accepted)
                            yield return new LegalAction(choice, ability.Name, def.Name)
                                { PresentationHint = selectsSacrifice ? AbilityPresentationHint(ability) : null };
                }
            }
        }
    }

    /// <summary>
    /// The active player's attacker declarations.
    ///
    /// Two axes of choice, and both are real: which creatures attack (CR 508.1a) and which player is
    /// attacked (CR 508.1d). Offering only the empty declaration is what made a Commander game
    /// unwinnable: a bot that only ever saw "Declare attackers" with no creatures attached never
    /// attacked, so no player ever lost life and the match ran until the action limit.
    ///
    /// The full cross-product of attackers times defenders is combinatorial, so this offers the
    /// single-creature attacks - which is what lets a bot and a player make an incremental decision -
    /// plus the empty declaration. The engine validates any submitted combination, so a client that
    /// can assemble a larger attack still has one accepted.
    /// </summary>
    private IEnumerable<LegalAction> GetAttackerActions(MatchState state, PlayerId player, MagicCombatContext context)
    {
        // CR 805.10b: the active team's combined attack.
        if (context.AttackingTeam is not null)
        {
            foreach (var offer in TeamAttackOffers(state, player, context))
                yield return offer;
            // CR 702.141a / 805.10b: encore's tokens at their own opponents (MagicRules.EncoreAttacks.cs).
            foreach (var offer in RequiredOpponentAttackOffers(state, player))
                yield return offer;
            yield break;
        }
        if (state.Player(context.AttackingPlayer).HasLost)
        {
            var empty = new DeclareAttackersAction { Player = player };
            if (Validate(state, empty).Accepted)
                yield return new LegalAction(empty, "Declare no attackers for the departed active player");
            yield break;
        }

        var defenders = DefendingPlayers(state, player).ToList();
        // CR 802.2: an attack multiple players combat opens without a chosen defending player.
        if (_beginningOfCombat && !OpenedWithoutDefender(state, context))
        {
            defenders.RemoveAll(defender => defender != context.DefendingPlayer);
            if (defenders.Count == 0)
            {
                var skip = new DeclareAttackersAction { Player = player };
                if (Validate(state, skip).Accepted)
                    yield return new LegalAction(skip, "Attack with no creatures");
            }
        }
        if (defenders.Count == 0)
            yield break;

        var candidates = state.CardsControlledBy(player)
            .Where(c => CanAttack(c, state))
            .ToList();

        foreach (var defender in defenders)
        {
            var multi = state.Players.Count > 2;
            var defenderLabel = multi ? $" vs seat {defender}" : string.Empty;

            var empty = new DeclareAttackersAction { Player = player, Defender = defender };
            if (Validate(state, empty).Accepted)
                yield return new LegalAction(empty, $"Attack with no creatures{defenderLabel}");

            var individuallyLegal = new List<CardInstanceId>();
            foreach (var card in candidates)
            {
                var attack = new DeclareAttackersAction
                {
                    Player = player,
                    Defender = defender,
                    Attackers = new[] { card.Id },
                };

                if (Validate(state, attack).Accepted)
                {
                    individuallyLegal.Add(card.Id);
                    var name = IsFaceDownObject(card) ? "Face-down creature" : state.Cards.GetDefinition(card.Id).Name;
                    yield return new LegalAction(attack, $"{name} attacks{defenderLabel}");
                }
                // A creature that may attack but not alone (or not without a creature that must attack) still belongs to
                // the eligible group below.
                else if (ValidateAttack(state, attack, requirements: false).Accepted)
                    individuallyLegal.Add(card.Id);
            }

            // Saddled single attacks (CR 702.171): tap other creatures to saddle the attacker.
            foreach (var mountId in individuallyLegal)
            {
                if (Saddle.RequirementOf(state, mountId) is null) continue;
                var mountName = IsFaceDownObject(state.Cards.Get(mountId)) ? "Face-down creature" : state.Cards.GetDefinition(mountId).Name;
                foreach (var subset in Saddle.TapSubsets(state, player, mountId))
                {
                    var saddled = new DeclareAttackersAction
                    {
                        Player = player,
                        Defender = defender,
                        Attackers = [mountId],
                        SaddleTaps = [new SaddleTap(mountId, subset)],
                    };
                    if (Validate(state, saddled).Accepted)
                        yield return new LegalAction(saddled,
                            $"{mountName} attacks saddled by {string.Join(", ", subset.Select(id => state.Cards.GetDefinition(id).Name))}{defenderLabel}");
                }
            }

            // Enlisted single attacks (CR 702.148): tap another creature of greater or equal power.
            foreach (var attackerId in individuallyLegal)
            {
                if (!Enlist.Has(state, attackerId)) continue;
                var attackerName = IsFaceDownObject(state.Cards.Get(attackerId)) ? "Face-down creature" : state.Cards.GetDefinition(attackerId).Name;
                foreach (var tapped in state.Battlefields.Where(card => Enlist.CanEnlistWith(state, player, attackerId, [attackerId], card.Id)))
                {
                    var enlisted = new DeclareAttackersAction
                    {
                        Player = player,
                        Defender = defender,
                        Attackers = [attackerId],
                        EnlistTaps = [new EnlistTap(attackerId, tapped.Id)],
                    };
                    if (Validate(state, enlisted).Accepted)
                        yield return new LegalAction(enlisted,
                            $"{attackerName} attacks enlisting {state.Cards.GetDefinition(tapped.Id).Name}{defenderLabel}");
                }
            }

            // Exerted single attacks (CR 701.43): the attacker won't untap during its player's next untap step.
            foreach (var attackerId in individuallyLegal)
            {
                if (!Exert.Has(state, attackerId)) continue;
                var exertName = state.Cards.GetDefinition(attackerId).Name;
                var exerted = new DeclareAttackersAction
                {
                    Player = player,
                    Defender = defender,
                    Attackers = [attackerId],
                    Exerted = [attackerId],
                };
                if (Validate(state, exerted).Accepted)
                    yield return new LegalAction(exerted, $"{exertName} attacks exerted{defenderLabel}");
            }

            // Attacking with everything is usually the right first line and is what a human reaches
            // for, so it is offered explicitly rather than left for the client to assemble.
            if (candidates.Count > 1)
            {
                var all = new DeclareAttackersAction
                {
                    Player = player,
                    Defender = defender,
                    Attackers = candidates.Select(c => c.Id).ToList(),
                };

                if (Validate(state, all).Accepted)
                    yield return AttackOfferWithBanding(state, all, $"Attack with {candidates.Count} creatures{defenderLabel}");
                else if (individuallyLegal.Count > 1 && individuallyLegal.Count < candidates.Count)
                {
                    // Preserve valid full declarations; offer the eligible subset only after a full refusal.
                    // Its aggregate costs and group restrictions still pass the ordinary validator.
                    var eligible = new DeclareAttackersAction
                    {
                        Player = player, Defender = defender, Attackers = individuallyLegal,
                    };
                    if (Validate(state, eligible).Accepted)
                        yield return AttackOfferWithBanding(state, eligible, $"Attack with {individuallyLegal.Count} creatures{defenderLabel}");
                }
            }

            // Attacks aimed at the defender's planeswalkers (CR 506.3) follow the attacks on the player.
            foreach (var offer in PlaneswalkerAttackOffers(state, player, defender, individuallyLegal, defenderLabel))
                yield return offer;
        }

        // CR 802.1 / 802.3: attacks on several players follow every attack on one player.
        if (AttacksMultiplePlayers(state))
            foreach (var offer in MultiplayerAttackOffers(state, player))
                yield return offer;
        // CR 702.141a / 802.3a: encore's tokens at their own opponents (MagicRules.EncoreAttacks.cs).
        if (AttacksMultiplePlayers(state))
            foreach (var offer in RequiredOpponentAttackOffers(state, player))
                yield return offer;
    }

    private static LegalAction AttackOfferWithBanding(MatchState state, DeclareAttackersAction attack, string label)
    {
        var banders = attack.Attackers.Where(id => HasBlockingKeyword(state, state.Cards.Get(id), MagicKeywords.Banding)).ToArray();
        return new(attack, label) { AttackBandingMembers = banders.Length == 0 ? null : banders };
    }

    /// <summary>
    /// How many blockers this attacker permits: one when its printed text caps blocking at a
    /// single creature, null when the defender may answer with any number of blockers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read from the same printed text the unconditional marker reads, so "can't block" and "can't
    /// be blocked by more than one creature" are judged by one reader. The ceiling is a quantity the
    /// validator can compare a declaration count against; a boolean would force a second reader to
    /// ask the same question in a different shape.
    /// </para>
    /// <para>
    /// Returns null when nothing caps the attacker, which is the ordinary multi-blocker allowance:
    /// any number of the defender's creatures may answer.
    /// </para>
    /// </remarks>
    private int? MaxBlockersFor(MatchState state, CardInstance attacker)
    {
        // CR 708.2a: concealment removes the printed restriction along with the other printed abilities.
        if (!IsFaceDownObject(attacker))
        {
            var definition = state.Cards.GetDefinition(attacker.Id);
            if (PrintedRestrictions.CannotBlockByMoreThanOne(definition.OracleText, definition.Name) is { } own) return own;
            if (GenericAura.Restricts(state, attacker, program => program.MaxOneBlocker)) return 1;
            // An attached Equipment whose grant sentence prints the ceiling on the equipped creature
            // ("Equipped creature gets +1/+1 and can't be blocked by more than one creature.").
            foreach (var equipment in state.Battlefields)
            {
                if (equipment.IsFaceDown || equipment.AttachedTo != attacker.Id) continue;
                var equipmentText = state.Cards.GetDefinition(equipment.Id).OracleText;
                if (equipmentText.Split('$').Any(line => line.Contains("Equipped creature gets", StringComparison.Ordinal)
                    && line.Contains("can't be blocked by more than one creature", StringComparison.Ordinal)))
                    return 1;
            }
        }
        // "Each creature you control can't be blocked by more than one creature." (Familiar Ground / Yuan Shao).
        foreach (var source in state.Battlefields)
        {
            if (source.Controller != attacker.Controller || source.IsFaceDown) continue;
            foreach (var effect in MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(source.Id)))
                if (effect is ControlledCreaturesMaxBlockersEffect global)
                    return global.MaxBlockers;
        }
        return null;
    }

    /// <summary>
    /// Whether a permanent may be declared as an attacker (CR 508.1a).
    ///
    /// The definition lookup is what makes this more than a zone check: a land on the battlefield is
    /// awake and sick-free but cannot attack. The summoning-sickness and tapped checks are here
    /// rather than left to the validator so the legal-action list does not offer moves that will be
    /// rejected.
    /// </summary>
    /// <summary>
    /// CR 509.1a requires an untapped creature; summoning sickness restricts attacking
    /// and tap/untap-symbol abilities (CR 302.6), not blocking.
    /// </summary>
    private bool CanBlock(CardInstance card, MatchState state, CardInstanceId? attacker = null)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield)
            return false;

        if (card.IsTapped && !BlockPermissionStatics.AllowsTappedBlocking(state, card))
            return false;

        // CR 509.1b: the same live restriction must govern offers and manual blocker declarations.
        var definition = state.Cards.GetDefinition(card.Id);

        // A printed power-limited ban depends on the attacker, so it can only be judged when one is
        // named. The offer builder filters on the attacker-independent part and every concrete
        // assignment still goes through ValidateBlockAssignments, which names the attacker.
        if (!card.IsFaceDown && attacker is { } attackerId && state.Cards.TryGet(attackerId) is { } attackerCard)
        {
            if (!card.IsFaceDown && BlockConditionStatics.Of(definition) is { } blockGate
                && !blockGate.Allows(state, card, attackerCard))
                return false;
            // Champion of Lambholt: creatures weaker than the Champion can't block its controller's creatures.
            if (SelfEvasion.TeamRestrictionApplies(state, attackerCard, card)) return false;
            if (BowerPassageStatics.ForbidsBlock(state, card, attackerCard)) return false;
            if (!IsFaceDownObject(attackerCard))
            {
                var attackerDef = state.Cards.GetDefinition(attackerCard.Id);
                var cantBeBlockedByPower = PrintedRestrictions.CannotBeBlockedByPowerOrGreater(attackerDef.OracleText, attackerDef.Name)
                    ?? PrintedRestrictions.CannotBlockOrBeBlockedByPowerOrGreater(attackerDef.OracleText, attackerDef.Name);
                if (cantBeBlockedByPower is { } blockedMin && PowerOf(state, card) >= blockedMin)
                    return false;
                if (PrintedRestrictions.CannotBeBlockedByPowerAtMost(attackerDef.OracleText, attackerDef.Name) is { } blockedMax
                    && PowerOf(state, card) <= blockedMax)
                    return false;
                if (PrintedRestrictions.CannotBeBlockedByNonSubtype(attackerDef.OracleText, attackerDef.Name) is { } requiredBlockerSubtype
                    && !CountSubtypePermanents.HasSubtype(state.Cards.GetDefinition(card.Id), requiredBlockerSubtype))
                    return false;
                if (PrintedRestrictions.CannotBeBlockedByTwoSubtypes(attackerDef.OracleText, attackerDef.Name) is { } blockedSubtypes)
                {
                    var blockerDef = state.Cards.GetDefinition(card.Id);
                    if (CountSubtypePermanents.HasSubtype(blockerDef, blockedSubtypes.A)
                        || CountSubtypePermanents.HasSubtype(blockerDef, blockedSubtypes.B))
                        return false;
                }
                if (PrintedRestrictions.CannotBeBlockedByTokens(attackerDef.OracleText, attackerDef.Name) && card.IsToken)
                    return false;
                if (PrintedRestrictions.CannotBeBlockedByEnchantedOrEnchantmentCreatures(attackerDef.OracleText, attackerDef.Name)
                    && (HasCurrentType(state, card.Id, MagicCardTypes.Enchantment)
                        || AttachedAuraBonus.AttachedTo(state, card.Id).Any()))
                    return false;
                if (PrintedRestrictions.CannotBeBlockedByNamelessCreatures(attackerDef.OracleText, attackerDef.Name)
                    && (card.IsFaceDown || string.IsNullOrEmpty(state.Cards.GetDefinition(card.Id).Name)))
                    return false;
                if (PrintedRestrictions.CannotBeBlockedBySubtypes(attackerDef.OracleText, attackerDef.Name) is { } blockedSubtypeNames
                    && blockedSubtypeNames.All(sub => CountSubtypePermanents.HasSubtype(state.Cards.GetDefinition(card.Id), sub)))
                    return false;
            }
            if (PrintedRestrictions.CannotBlockCreatureSubtype(definition.OracleText, definition.Name) is { } cantBlockSubtype
                && CountSubtypePermanents.HasSubtype(state.Cards.GetDefinition(attackerCard.Id), cantBlockSubtype))
                return false;
            if (PrintedRestrictions.CannotBlockCreatureQuality(definition.OracleText, definition.Name) is { } cantBlockQuality
                && (cantBlockQuality == "artifact"
                    ? HasCurrentType(state, attackerCard.Id, MagicCardTypes.Artifact)
                    : HasCurrentColor(state, attackerCard.Id, cantBlockQuality)))
                return false;
            var maximum = PrintedRestrictions.CannotBlockCreaturesWithPowerAtMost(definition.OracleText, definition.Name);
            var minPower = PrintedRestrictions.CannotBlockCreaturesWithPowerOrGreater(definition.OracleText, definition.Name)
                ?? PrintedRestrictions.CannotBlockOrBeBlockedByPowerOrGreater(definition.OracleText, definition.Name);
            var hasMinimum = MinimumPowerBlockerRecipe.VerifiedPrice(definition) is not null;
            if (PrintedRestrictions.CannotBlockCreatureQualityWithPowerOrGreater(definition.OracleText, definition.Name) is { } qualityMin)
            {
                var matchesQuality = qualityMin.Quality == "artifact"
                    ? HasCurrentType(state, attackerCard.Id, MagicCardTypes.Artifact)
                    : HasCurrentColor(state, attackerCard.Id, qualityMin.Quality);
                if (matchesQuality && PowerOf(state, attackerCard) >= qualityMin.MinPower)
                    return false;
            }
            if (PrintedRestrictions.CannotBlockCreaturesWithPowerGreaterThanOwnPower(definition.OracleText, definition.Name)
                && PowerOf(state, attackerCard) > PowerOf(state, card))
                return false;
            if (maximum is not null || minPower is not null || hasMinimum)
            {
                var power = PowerOf(state, attackerCard);
                if (maximum is { } limit && power <= limit
                    || minPower is { } min && power >= min
                    || hasMinimum && power >= MinimumPowerBlockerRecipe.MinimumForbiddenPower) return false;
            }
        }

        return HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            // Switchgrass Grazer: a perpetually-stamped creature can't block (CR 509.1c).
            && !PerpetualMarks.Has(card, PerpetualMarks.CantBlockKind)
            && !LowPowerBlockRestriction.Forbids(state, card)
            && (!GroundBlockRestrictionEffect.Applies(state) || HasBlockingKeyword(state, card, MagicKeywords.Flying))
            && !card.HasTurnBound(CannotBlockUntilEndOfTurnEffect.Kind)
            && !card.HasTurnBound(CannotAttackOrBlockUntilEndOfTurnEffect.Kind)
            // Detain (CR 701.35a): it can't block until its detainer's next turn.
            && !Detain.Is(state, card)
            // Printed "this creature can't block" - read from the card itself, not from an Aura.
            && (card.IsFaceDown || !PrintedRestrictions.CannotBlock(definition.OracleText, definition.Name))
            && (card.IsFaceDown || !(PrintedRestrictions.CannotAttackOrBlockIfEnchantmentOnBattlefield(definition.OracleText, definition.Name)
                && state.Battlefields.Any(c => state.Cards.GetDefinition(c.Id).HasType(MagicCardTypes.Enchantment))))
            && !AttachedAuraBonus.AttachedTo(state, card.Id).Where(a => !a.IsFaceDown)
                .SelectMany(a => MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(a.Id)))
                .OfType<AttackProhibitionEffect>().Any(prohibition => !prohibition.MayBlock)
            && !GenericAura.Restricts(state, card, aura => aura.CantBlock)
            && !StaticCreatureGrants.Restricts(state, card, program => program.CantBlock)
            // CR 701.15b: goad restricts attacks, not blocking. A card that separately says
            // "Goaded creatures ... can't block." (Bothersome Quasit) needs its own static reader.
            // Suspected creatures may not block (CR 702.164). The must-attack half is not
            // enforced anywhere (Suspect.AngriffszwangDurchgesetzt).
            && !Suspect.IsSuspected(card)
            // Flowering Lumberknot: can't block unless paired with a creature with soulbond.
            && (!Soulbond.RestrictsAttackOrBlock(definition) || Soulbond.PairedWithSoulbond(state, card))
            && !EntryCounterChoice.ForbidsBlocking(state, card)
            && !PlanechaseRules.CreaturesCantBlock(state)
            && !BedlamStatics.Active(state)
            && !RazorjawOniStatics.ForbidsBlock(state, card)
            && !MagistratesVetoStatics.ForbidsBlock(state, card)
            && !LightOfDayStatics.Forbids(state, card)
            && !SongOfSerenityStatics.Forbids(state, card)
            && !KulrathKnightStatics.Forbids(state, card)
            && !NamedCreatureCombatBanStatics.Forbids(state, card)
            && !SpittingDilophosaurusStatics.ForbidsBlock(state, card)
            && !FreneticRaptorStatics.ForbidsBlock(state, card);
    }

    // CR 702.12b: destruction is prohibited, not targeting, exile, sacrifice or ordinary movement.
    public bool CanDestroyPermanent(MatchState state, CardInstance card) =>
        _plannedCreatureDestruction is { } planned && ReferenceEquals(planned.Fact.Card, card)
            ? planned.Fact.CanDestroy
            : !HasBlockingKeyword(state, card, MagicKeywords.Indestructible);

    public static bool HasBlockingKeyword(MatchState state, CardInstance card, string keyword) =>
        SelfAnimation.HasNoAbilities(card)
            ? SelfAnimation.GrantedAfterNoAbilities(card, keyword)
            // Colossus Hammer: "loses flying" removes flying however it was granted (CR 613.1f;
            // equipment-vs-equipment layering by timestamp is not modelled).
            : !(keyword == MagicKeywords.Flying && (EquipmentAttachment.LosesFlyingAttached(state, card.Id)
                || GenericAura.LosesFlyingAttached(state, card.Id)))
            && (Soulbond.GrantsKeyword(state, card, keyword)
            || LoseSourceKeywordEffect.IntrinsicOrGranted(state, card, keyword)
            || (keyword is MagicKeywords.Mountainwalk or MagicKeywords.Islandwalk
                && AlphaSubtypeLandwalkRecipe.LandwalksFor(state, card.Id).Contains(keyword))
            || EquipmentAttachment.GrantsKeyword(state, card.Id, keyword)
            || AuraAttachment.GrantsKeyword(state, card.Id, keyword)
            || (keyword == MagicKeywords.Indestructible && DarksteelForgeRecipe.Grants(state, card))
            || (keyword == MagicKeywords.Indestructible && AvacynStatics.Grants(state, card))
            || (keyword == MagicKeywords.Flying && AuraAttachment.GrantsFlying(state, card.Id))
            || (keyword == MagicKeywords.Reach && AuraAttachment.GrantsReach(state, card.Id))
            // A keyword counter grants its keyword while present (CR 122.1f: "flying counter").
            || card.Counters.Any(counter => counter.Type == keyword && counter.Amount > 0)
            || (keyword is MagicKeywords.Flying or MagicKeywords.Trample && Devour.GrantsDevouredFlyingTrample(state, card))
            || StaticCreatureGrants.GrantsKeyword(state, card, keyword));

    private static bool CannotAttackAlone(MatchState state, CardInstance card, CardDefinition definition) =>
        (!IsFaceDownObject(card) && PrintedRestrictions.CannotAttackAlone(definition.OracleText, definition.Name,
            card.CounterTotal(MagicCounters.PlusOnePlusOne) > 0))
        || AttachedAuraBonus.AttachedTo(state, card.Id).Any(source =>
            ActiveBestowAttachment(state, source)?.HostCannotAttackAlone == true);

    private bool CanAttack(CardInstance card, MatchState state)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield)
            return false;

        if (SicknessPreventsAttack(state, card) || card.IsTapped)
            return false;

        var definition = state.Cards.GetDefinition(card.Id);
        if (!HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            return false;

        return !DefenderPreventsAttacking(state, card, definition) && !GenericAura.Restricts(state, card, aura => aura.CantAttack)
            // Flowering Lumberknot: can't attack unless paired with a creature with soulbond.
            && (!Soulbond.RestrictsAttackOrBlock(definition) || Soulbond.PairedWithSoulbond(state, card))
            // Evil Eye of Orms-by-Gore / Urborg: "Non-Eye creatures you control can't attack."
            && !EvilEyeStatics.ForbidsAttack(state, card)
            && !AkronLegionnaireStatics.ForbidsAttack(state, card)
            && !MoatStatics.ForbidsAttack(state, card)
            && !KeywordAttackGate.ForbidsAttack(state, card)
            && !LightOfDayStatics.Forbids(state, card)
            && !SongOfSerenityStatics.Forbids(state, card)
            && !KulrathKnightStatics.Forbids(state, card)
            && !NamedCreatureCombatBanStatics.Forbids(state, card)
            && !PeacekeeperStatics.Active(state);
    }

    // CR 702.3b / 609.4: evaluate the permission only while checking the defender restriction.
    private static bool DefenderPreventsAttacking(MatchState state, CardInstance card, CardDefinition definition) =>
        (HasBlockingKeyword(state, card, MagicKeywords.Defender) && !AnimateWallRecipe.LetsAttack(state, card.Id)
            && !CombatDamageStatics.CanAttackIgnoringDefender(state, card))
        || (!card.IsFaceDown && PrintedRestrictions.CannotAttackOrBlock(definition.OracleText, definition.Name))
        || (!card.IsFaceDown && PrintedRestrictions.CannotAttackOrBlockIfEnchantmentOnBattlefield(definition.OracleText, definition.Name)
            && state.Battlefields.Any(c => state.Cards.GetDefinition(c.Id).HasType(MagicCardTypes.Enchantment)));

    // CR 800.4h: a departed seat's rule choice moves to the next surviving seat, not its objects.
    // CR 805.2 / 805.10b: a team's declaration is its primary player's - its first seat still in the game.
    private static PlayerId AttackDeclarationPlayer(MatchState state, MagicCombatContext context) =>
        context.AttackingTeam is { } team ? TeamDeclarationPlayer(state, team, context.AttackingPlayer)
        : state.TryGetPlayer(context.AttackingPlayer, out var attacker) && attacker.HasLost
            ? NextPlayerAfter(state, context.AttackingPlayer)
            : context.AttackingPlayer;

    private static PlayerId BlockDeclarationPlayer(MatchState state, MagicCombatContext context) =>
        // Odric: the attacking player declares this combat's blocks (not in split attacks).
        context.AttackerChoosesBlockers && !context.IsSplitAttack ? AttackDeclarationPlayer(state, context)
        : context.DefendingTeam is { } team ? TeamDeclarationPlayer(state, team, context.DefendingPlayer)
        // CR 802.4: each attacked player declares in APNAP order.
        : context.IsSplitAttack ? NextSplitBlockDeclarer(state, context)
        : state.TryGetPlayer(context.DefendingPlayer, out var defender) && defender.HasLost
            ? NextPlayerAfter(state, context.DefendingPlayer)
            : context.DefendingPlayer;

    /// <summary>The seat that acts next when no decision is pending.</summary>
    /// <remarks>Combat declarations can transfer to a survivor without transferring priority or combatants.</remarks>
    public static PlayerId StepOwner(MatchState state) => state.PhaseContext switch
    {
        MagicCombatContext { Current: CombatStep.DeclareAttackers, AttackingPlayer.IsValid: true } combat => AttackDeclarationPlayer(state, combat),
        MagicCombatContext { Current: CombatStep.DeclareBlockers, DefendingPlayer.IsValid: true } combat => BlockDeclarationPlayer(state, combat),
        MagicCombatContext { Current: CombatStep.AssignDamage, AttackingPlayer.IsValid: true } combat =>
            NextDamageAssignmentTurn(state, combat).Player,
        _ => state.PriorityPlayer,
    };

    /// <summary>
    /// The defending player's blocker choices.
    ///
    /// Offers no blocks, every legal single assignment, and one full eligible group per attacker.
    /// These additional groups make multi-blocking reachable without an exponential cross-product.
    /// This is not an exhaustive block editor; every whole group still passes ValidateBlock.
    /// </summary>
    private IEnumerable<LegalAction> GetBlockerActions(MatchState state, PlayerId player, MagicCombatContext context)
    {
        // Odric: the attacking player declares, but the creatures and requirements are the defender's.
        var faction = context.AttackerChoosesBlockers && !context.IsSplitAttack ? context.DefendingPlayer : player;
        var required = PlanRequiredBlocks(state, context, faction);
        if (required is { Assignments.Count: > 0 })
        {
            yield return new LegalAction(new DeclareBlockersAction { Player = player, Assignments = required.Assignments },
                "Declare required blocks") { BlockPlan = DescribeRequiredBlockChoices(state, context, player, required) };
            yield break;
        }
        yield return new LegalAction(new DeclareBlockersAction { Player = player }, "Declare no blockers")
        {
            BlockPlan = required is null ? null : DescribeRequiredBlockChoices(state, context, player, required),
        };
        if (context.DefendingTeam is null && !context.IsSplitAttack && state.Player(context.DefendingPlayer).HasLost)
            yield break;

        // CR 802.4a: in an attack on several players only the creatures attacking this player.
        var attackers = AttackersFacing(context, faction).ToList();
        var groups = new Dictionary<CardInstanceId, List<BlockAssignment>>();
        // CR 805.10d: the defending team's creatures, in a team combat.
        var candidates = (context.DefendingTeam is null ? state.CardsControlledBy(faction)
                : state.Battlefields.Where(c => OnBlockingSide(state, context, c.Controller, player)).OrderBy(c => c.Id.Value))
            .Where(c => CanBlock(c, state))
            .ToList();

        foreach (var blocker in candidates)
        {
            foreach (var attackerId in attackers)
            {
                var assignment = new DeclareBlockersAction
                {
                    Player = player,
                    Assignments = new[] { new BlockAssignment(blocker.Id, attackerId) },
                };

                if (ValidateBlockAssignments(state, assignment).Accepted)
                {
                    if (!groups.TryGetValue(attackerId, out var group)) groups[attackerId] = group = new();
                    group.Add(assignment.Assignments[0]);
                    // An eligible pair may still be an illegal complete declaration, as with menace.
                    if (!Validate(state, assignment).Accepted) continue;
                    var blockerName = state.Cards.GetDefinition(blocker.Id).Name;
                    var attackerName = state.Cards.GetDefinition(attackerId).Name;
                    yield return new LegalAction(assignment, $"{blockerName} blocks {attackerName}");
                }
            }
        }
        foreach (var attackerId in attackers.Distinct())
        {
            if (!groups.TryGetValue(attackerId, out var assignments) || assignments.Count < 2) continue;
            var group = new DeclareBlockersAction { Player = player, Assignments = assignments.ToArray() };
            if (Validate(state, group).Accepted) yield return new LegalAction(group, group.Describe());
        }
    }

    /// <summary>
    /// The ways CR 510.1b lets an attacker split damage over its blockers, in the order the
    /// blockers were declared.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every legal assignment, capped.</b> The rules say the attacking player chooses an order
    /// and an assignment; enumerating all of them is the only way to let a client express the
    /// choice without the engine inventing a default it has no basis for. With one blocker there is
    /// exactly one answer - all of it - which is the common case and the one a match spends most of
    /// its turns in.
    /// </para>
    /// <para>
    /// The cap is on the number of DISTRIBUTIONS, not on the damage, and it grows with the number of
    /// blockers rather than with the creature's power. Two blockers have three ways to split (n to
    /// the first, n-1 to the second, all to the first), which is small; a creature with a hundred
    /// points of power still has three. Without the cap, a creature with eight blockers would offer
    /// 1,024 actions and the legal-action list would cost more than the rest of the turn.
    /// </para>
    /// </remarks>
    private static IEnumerable<List<int>> VerteilungenVon(int blocker, int schaden)
    {
        if (blocker <= 0)
            yield break;

        if (blocker == 1)
        {
            yield return new List<int> { schaden };
            yield break;
        }

        // A first blocker that takes anywhere from "all of it" to "one, if there is one to go"
        // covers every order: the rest follows, because the sum is fixed.
        var grenze = Math.Min(schaden, blocker);
        for (var erster = grenze; erster >= 0; erster--)
        {
            var rest = schaden - erster;
            var links = new List<int> { erster };
            var noch = blocker - 1;
            var proRest = noch > 0 ? rest / noch : 0;

            links.AddRange(Enumerable.Repeat(proRest, Math.Max(0, noch - 1)));
            links.Add(noch > 0 ? rest - proRest * (noch - 1) : 0);
            yield return links;
        }
    }

    private IEnumerable<LegalAction> GetDamageActions(MatchState state, PlayerId player)
    {
        var combat = (MagicCombatContext)state.PhaseContext!;
        var turn = NextDamageAssignmentTurn(state, combat);
        if (turn.Player != player) yield break;
        if (turn.Blocker is { } choice)
        {
            foreach (var offer in BlockerDamageOffers(state, choice)) yield return offer;
            yield break;
        }
        if (OfferCombatDamageBatch(state, combat, player) is { } joint) yield return joint;
        foreach (var id in combat.Attackers)
        {
            var card = state.Cards.Get(id);
            if (!combat.OnAttackingSide(card.Controller))
                continue;

            if (combat.UsesStrikeDamage && combat.StrikeAssignments.Any(assignment => assignment.Attacker == id))
                continue;

            var defendingChoice = DefenderChoosesAttackerDamage(state, combat, card);
            if ((defendingChoice ? combat.DefenderOf(id) : combat.AttackingPlayer) != player) continue;
            var binding = defendingChoice ? new DefensiveBandingDamage(card.BlockedBy.ToArray(), state.LogicalTime) : null;
            // Keep the existing per-creature completion protocol even when CR 510.1a
            // assigns no damage; omitting this offer strands the step with only Concede.
            var power = CombatDamagePower(state, combat, card);

            // CR 510.1b / 800.4e: an unblocked attacker cannot choose a new defender here.
            // A zero-damage completion still consumes this creature's outstanding assignment.
            if (card.BlockedBy.Count == 0)
            {
                var defender = combat.DefenderOf(id);
                var departed = state.Player(defender).HasLost;
                var noPlayerDamage = departed || card.HasBeenBlocked && !SourceHasDamageKeyword(state, id, MagicKeywords.Trample)
                    && !UnblockedDamageAssignment.Has(state, card);
                var attack = new AssignCombatDamageAction
                {
                    Player = player,
                    Attacker = id,
                    DamageToBlockers = Array.Empty<int>(),
                    DamageToPlayer = noPlayerDamage ? 0 : power,
                    Defender = noPlayerDamage || power == 0 ? PlayerId.None : defender,
                };
                if (Validate(state, attack).Accepted)
                {
                    var label = power == 0 ? "Complete combat without damage"
                        : noPlayerDamage && card.HasBeenBlocked ? "No remaining blockers to damage"
                        : departed ? "No damage to departed defender"
                        : state.Players.Count > 2 ? $"Deal {power} to seat {defender}" : "Assign damage";
                    yield return new LegalAction(attack, label, state.Cards.GetDefinition(id).Name);
                }
                continue;
            }

            // CR 510.1c: "assign its combat damage as though it weren't blocked" - everything to the defending player.
            if (power > 0 && UnblockedDamageAssignment.Has(state, card) && !state.Player(combat.DefenderOf(id)).HasLost)
            {
                var unblocked = new AssignCombatDamageAction
                {
                    Player = player, Attacker = id, DamageToBlockers = new int[card.BlockedBy.Count],
                    DamageToPlayer = power, Defender = combat.DefenderOf(id), DefensiveBanding = binding,
                };
                if (Validate(state, unblocked).Accepted)
                    yield return new LegalAction(unblocked, $"Assign {power} to the player as though unblocked", state.Cards.GetDefinition(id).Name);
            }

            // Offer intermediate single-blocker Trample splits within a bounded menu budget.
            // Multiple blockers retain the maximum-excess convenience offer; manual validation is unchanged.
            if (SourceHasDamageKeyword(state, id, MagicKeywords.Trample) && !state.Player(combat.DefenderOf(id)).HasLost)
            {
                var lethal = card.BlockedBy.Select(blocker => defendingChoice
                    ? DefensiveTrampleLethalDamage(state, combat, id, blocker)
                    : TrampleLethalDamage(state, id, blocker)).ToArray();
                var total = lethal.Sum(amount => (long)amount);
                if (total < power)
                {
                    var maximum = power - (int)total;
                    var playerAmounts = lethal.Length == 1
                        ? SingleBlockerTramplePlayerAmounts(maximum)
                        : new[] { maximum };
                    foreach (var playerAmount in playerAmounts)
                    {
                        var excess = new AssignCombatDamageAction
                        {
                            Player = player, Attacker = id,
                            DamageToBlockers = lethal.Length == 1 ? new[] { power - playerAmount } : lethal,
                            DamageToPlayer = playerAmount, Defender = combat.DefenderOf(id), DefensiveBanding = binding,
                        };
                        if (Validate(state, excess).Accepted)
                            yield return new LegalAction(excess, "Assign damage", state.Cards.GetDefinition(id).Name);
                    }
                }
            }

            // CR 510.1b: the damage goes to the blockers, in an order the attacker chooses. One
            // action per ordering is the smallest thing that lets a client express the choice, and
            // the engine validates every assignment it is given.
            foreach (var verteiler in VerteilungenVon(card.BlockedBy.Count, power))
            {
                var attack = new AssignCombatDamageAction
                {
                    Player = player,
                    Attacker = id,
                    DamageToBlockers = verteiler,
                    DamageToPlayer = 0, DefensiveBanding = binding,
                };

                if (Validate(state, attack).Accepted)
                {
                    yield return new LegalAction(
                        attack,
                        $"Assign {power} to {string.Join("/", verteiler)}",
                        state.Cards.GetDefinition(id).Name);
                }
            }
        }
    }

    /// <summary>
    /// The players an attacker may aim an unblocked creature at. In a duel that is the single
    /// opponent; in a free-for-all it is everyone else; in a team game it is the other team.
    /// </summary>
    private IEnumerable<PlayerId> DefendingPlayers(MatchState state, PlayerId attacker) =>
        state.OpponentsOf(attacker, Teams).Where(player => !player.HasLost).Select(player => player.Id);

    /// <summary>
    /// Who this player is fighting, by seat name — the one form a test can check.
    /// </summary>
    /// <remarks>
    /// <b>Public because "who are the opponents of seat 0" is a question with a right answer.</b> The
    /// rule that reads this is private and there was no way to ask the question from outside, which
    /// is how a room could announce a 2v2 and play a free-for-all for a long time without a test
    /// failing: nothing outside the class was able to see the mistake. A method nobody can call
    /// cannot be tested, and an untestable rule is a rule that has only ever been assumed correct.
    /// </remarks>
    /// <param name="state">The match, for the seated players.</param>
    /// <param name="player">Whose opponents to report.</param>
    public IReadOnlyList<PlayerId> OpponentsOf(MatchState state, PlayerId player) =>
        DefendingPlayers(state, player).ToList();

    public MatchOutcome? GetOutcome(MatchState state) => ResolveOutcome(state).TwoPlayerFlagOrNull();

    public bool IsMatchConcluded(MatchState state) => ResolveOutcome(state).Concluded;

    public bool ShouldShowPendingDecisionsInView(MatchState state) => !IsMatchConcluded(state);

    /// <summary>
    /// The full outcome, including which seats won. This is the one that matters for Commander and
    /// for team play; <see cref="GetOutcome"/> remains a projection for callers of the legacy enum.
    /// </summary>
    public MatchResolver.Result ResolveOutcome(MatchState state) =>
        MatchResolver.Resolve(state.Players.ToList(), Seating, Teams);

    /// <summary>
    /// Commander rules for this match, or null when the format does not use them. Null in a duel
    /// means the life-loss path is the plain "below zero loses" rule.
    /// </summary>
    public CommanderRules? Commander { get; private set; }

    /// <summary>Turns on Commander rules for this match: 40 life, damage passed along the table.</summary>
    /// <summary>
    /// Applies what a Magic format fixes rather than lets a lobby choose.
    /// </summary>
    /// <remarks>
    /// Commander is the only format that does, and it does all three at once: the rules object
    /// itself, the seating, and the damage tracking - which is per match, so re-running a match in
    /// the same process must not inherit the previous match's totals or a player would be
    /// eliminated before any damage.
    /// </remarks>
    public void EnableFormatRules()
    {
        // Auf beide Signale schauen. Der Raum kann Commander auf zwei Wegen bekommen: ueber das
        // Format, das die Lobby nennt, oder ueber die eigene Commander-Auswahl. Nur das Format zu
        // pruefen liess eine Lobby, die "Commander" angeklickt und kein Format genannt hat, als
        // Zweierkampf laufen - mit zwei Teams, in denen je zwei sitzen. Der Formatname allein war
        // die halbe Antwort; die andere Haelfte ist die Absicht des Hosts.
        if (Format == MagicFormat.Commander || LobbyWillCommander)
            EnableCommander();
    }

    /// <summary>
    /// Turns on Commander: free-for-all seating (CR 907.1), forty life, and a player with an empty
    /// library stays in the game until their life total runs out.
    /// </summary>
    /// <remarks>
    /// Named and public because it is the one format with a real behaviour, and because a test
    /// that wants Commander without a lobby would otherwise have to fake one.
    /// </remarks>
    public void EnableCommander()
    {
        Commander = new CommanderRules((state, id) => state.OpponentsOf(id, Teams).Select(p => p.Id).ToList());

        // Damage tracking is per match. Replaying or re-running a match in the same process must not
        // inherit the previous match's totals, or a player would be eliminated before any damage.
        Commander.ResetDamageTracking();

        // <b>Die Teams loeschen - aber nur, wenn dieses Format keine hat.</b>
        //
        // CR 907.1 macht Commander zum Free-for-all, und fuer dieses Format stimmt das. Die Regel
        // loeschte die Teams aber bedingungslos, also auch fuer die Team-Variante, in der sie
        // genau das Falsche tut: ein Host, der "Commander, zwei Teams" gewaehlt hatte, bekam
        // Free-for-all, und im Vierertisch hatte jeder einen Gegner statt zwei. Der Host hat es
        // gewaehlt, das Format sagt, ob es zaehlt, und die Regel raeumt nur auf, was nicht
        // gebraucht wird - sonst entscheidet eine Regel ueber etwas, das der Host entschieden hat.
        //
        // Und ohne benanntes Format ist es klassisches Commander: ein Raum, der die
        // Commander-Regeln ohne Format ueber den Schalter einschaltet, meint CR 907.1.
        if (Format?.TeamFormat is not true)
        {
            Seating = Seating.FreeForAll;
            Teams = Array.Empty<IReadOnlyList<PlayerId>>();
        }
    }

    /// <summary>
    /// Turns on the Commander rules for a named format, so the format decides for itself whether
    /// it is played in teams.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The server reaches Commander through <see cref="EnableFormatRules"/>, which reads the name
    /// out of the lobby configuration. This is the same step with the format given directly, for
    /// the caller that already has one in hand - a test, and a room that was built rather than
    /// joined.
    /// </para>
    /// <para>
    /// <b>It exists so a test can ask the question the server asks.</b> Setting the private field
    /// from a test would test a path the server never takes, and a test reaching a state the
    /// production code cannot reach proves something about itself rather than about the game.
    /// </para>
    /// </remarks>
    public void CommanderAktivierenFuer(MagicFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);

        Format = format;
        EnableCommander();
    }

    /// <summary>Seating for this match. Commander is free-for-all; 1v1 and 2v2 use teams.</summary>
    public Seating Seating { get; private set; } = Seating.FreeForAll;

    /// <summary>Team membership, one list per team. Empty for a free-for-all.</summary>
    public IReadOnlyList<IReadOnlyList<PlayerId>> Teams { get; private set; } = Array.Empty<IReadOnlyList<PlayerId>>();

    /// <summary>
    /// Configures the seating. This is what makes 1v1, 2v2 and Commander expressible without
    /// changing the rules engine: the rules already ask "who are this player's opponents", and the
    /// answer comes from the seating.
    /// </summary>
    public void ConfigureSeating(Seating seating, IReadOnlyList<IReadOnlyList<PlayerId>>? teams = null)
    {
        Seating = seating;
        Teams = teams ?? Array.Empty<IReadOnlyList<PlayerId>>();
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>
    /// A creature's power right now: printed, plus stat modifiers, plus its +1/+1 counters
    /// (CR 122.1a / 613.4c).
    /// </summary>
    /// <remarks>
    /// The counters were missing, and it is the kind of missing that hides: a 2/2 with a +1/+1 counter
    /// reported 2. Combat damage used this same function, so a game where anyone put a +1/+1 counter
    /// on anything dealt the wrong damage - and a buff spell was worth nothing. A counter is the most
    /// common way a creature grows in Magic, so its absence is not an edge case.
    /// </remarks>
    // CR 613.4d: "switch power and toughness" applies after every other power/toughness change (SwitchPowerToughness).
    public static int PowerOf(MatchState state, CardInstance card) =>
        card.PhasedOut ? 0 : SwitchPowerToughness.IsSwitched(state, card) ? RawToughnessOf(state, card) : RawPowerOf(state, card);

    /// <summary>A creature's toughness right now, by the same reckoning as <see cref="PowerOf"/>.</summary>
    public static int ToughnessOf(MatchState state, CardInstance card) =>
        card.PhasedOut ? 0 : SwitchPowerToughness.IsSwitched(state, card) ? RawPowerOf(state, card) : RawToughnessOf(state, card);

    private static int RawPowerOf(MatchState state, CardInstance card) =>
        // CR 708.2a: use the modeled face-down base without discarding external modifiers.
        BoundedCurrentStat((decimal)BaseCreatureStat(state, card, toughness: false)
        + card.StatModifiers.Where(m => m.Stat == "power").Sum(m => (decimal)m.Delta)
        + PerpetualStatBonus(card)
        + StatCounterBonus(card, toughness: false)
        + BoardWideStatBonus(state, card.Id, toughness: false)
        + InfiniteHourglassRecipe.PowerBonus(state, card)
        + AttachedAuraBonus.PowerSumFor(state, card.Id));

    private static int RawToughnessOf(MatchState state, CardInstance card) =>
        BoundedCurrentStat((decimal)BaseCreatureStat(state, card, toughness: true)
        + card.StatModifiers.Where(m => m.Stat == "toughness").Sum(m => (decimal)m.Delta)
        + PerpetualStatBonus(card)
        + StatCounterBonus(card, toughness: true)
        + BoardWideStatBonus(state, card.Id, toughness: true)
        + AttachedAuraBonus.ToughnessSumFor(state, card.Id));

    private static int BaseCreatureStat(MatchState state, CardInstance card, bool toughness)
    {
        if (card.IsFaceDown && card.Zone.Kind == ZoneKind.Battlefield) return 2;
        // Living Lands / Kormus Bell: "All Forests/Swamps are 1/1 creatures that are still lands" (layer 7b base).
        if (LivingLandsStatics.BaseStat(state, card, toughness) is { } animatedBase) return animatedBase;
        // Titania's Song: base power and toughness are each the artifact's mana value (layer 7b).
        if (TitaniaSongStatics.Applies(state, card))
            return (int)Math.Clamp(MagicPermanentManaValue.Of(state, card), 0L, int.MaxValue);
        var definition = state.Cards.GetDefinition(card.Id);
        // Layer 7b: a self-animation sets the printed base power and toughness (SelfAnimation);
        // Druid Class's dynamic form is each equal to the lands its controller controls (CR 604.3c).
        if (BasePowerToughness.Of(state, card) is { } basePt)
            return toughness ? basePt.Toughness : basePt.Power;
        if (SelfAnimation.Of(state, card) is { } animation)
            return animation.DynamicLandsCount ? CountCurrentLands(state, card.Controller, null)
                : toughness ? animation.Toughness : animation.Power;
        // Layer 7b: Duplicant takes the last imprinted creature card's printed base.
        if (DuplicantStatics.LastImprintedCreature(state, card) is { } imprinted)
            return toughness ? imprinted.Stats.Toughness : imprinted.Stats.Power;
        // Layer 7b: "Creatures you control become X/X until end of turn" (Biomass Mutation).
        if (BecomeCreaturesXXEffect.Of(state, card) is { } becomeXX) return becomeXX;
        // Layer 7b: a leveler's band sets its base power and toughness (LevelUp).
        if (LevelBandStats(card, definition) is { } level) return toughness ? level.Toughness : level.Power;
        // Layer 7b: a Spacecraft's creature box (Station).
        if (StationStats(card, definition) is { } station) return toughness ? station.Toughness : station.Power;
        // Layer 7b sets the animated artifact's base, before counters and additive modifiers.
        if (AnimateArtifactRecipe.Animates(state, card, UnanimatedTypeSymbols(state, card)))
            return (int)Math.Clamp(MagicPermanentManaValue.Of(state, card), 0L, int.MaxValue);
        // These two conditional base-setting abilities function only on the battlefield (CR 604.3a).
        // Declaration legality still sees the nonattacking creature; only a declared attacker has a defender.
        if (card.Zone.Kind == ZoneKind.Battlefield && GaeasLiegeRecipe.Matches(definition))
            return CountCurrentLands(state, AttackDefender(state, card) ?? card.Controller, MagicBasicLands.Forest);
        // Layer 7a defines the base before counters and the ordinary additive modifiers above.
        if (CharacteristicBase(state, card, definition) is { } stats)
            return toughness ? stats.Toughness : stats.Power;
        return toughness ? definition.Stats.Toughness : definition.Stats.Power;
    }

    /// <summary>
    /// What the permanents on the battlefield add to one creature's stats right now.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read from the board on every question rather than written onto the creature when a permanent
    /// arrives, because these numbers move. Coat of Arms counts the creatures that share a type with
    /// this one, and that count falls when one of them dies - a bonus stamped on entry would still be
    /// there after the board had changed out from under it, which is a combat that goes differently
    /// from the sheet.
    /// </para>
    /// </remarks>
    private static int BoardWideStatBonus(MatchState state, CardInstanceId creature, bool toughness)
    {
        if (state is null || !creature.IsValid)
            return 0;

        return SharedCreatureTypeStatBonus.BoardBonusFor(state, creature)
            + Soulbond.StatBonusFor(state, creature, toughness)
            + ControllerCreatureAnthemEffect.BoardBonusFor(state, creature, toughness)
            + AlphaAnthemRecipe.BoardBonusFor(state, creature, toughness)
            + AlphaSubtypeLandwalkRecipe.BoardBonusFor(state, creature)
            + StaticCreatureGrants.StatBonus(state, creature, toughness)
            + PlanechaseRules.StatBonus(state, creature, toughness)
            + SchemeStatBonus(state, creature, toughness);
    }

    internal CardTiming GetTiming(CardDefinition def)
    {
        var timing = _pool.GetTiming(def);
        // Flash changes a spell's normal sorcery timing, never the rules for playing a land.
        return timing == CardTiming.MainPhase && !IsLand(def) && def.HasKeyword(MagicKeywords.Flash)
            ? CardTiming.Instant : timing;
    }

    // Both counters are match state, not module bookkeeping. A snapshot restore that leaves them
    // running produces a match that looks identical and behaves differently: the same card on the
    // stack gets a different id the second time round, and a replay of the rolled-back line no
    // longer matches a replay of the original. That is the whole point of a rollback.
    private long _nextAbilityId = 1;
    private long _nextStackId = 1;

    private const string AbilityCounter = "magic.ability";
    private const string StackCounter = "magic.stack";

    public IReadOnlyDictionary<string, long> CounterValues()
    {
        var counters = new Dictionary<string, long>
        {
            [AbilityCounter] = _nextAbilityId,
            [StackCounter] = _nextStackId,
            [PendingResolutionCounter] = _openPayments.Count,
        };
        if (_beginningOfCombat) counters[CombatOpeningMarker] = 1;
        CaptureCommanderDamageCounters(counters);
        CaptureSpellPaymentCounters(counters);
        CaptureCommanderReturnCounters(counters);
        CaptureAuraTargetIncarnationCounters(counters);
        CaptureAnimateDeadReturns(counters);
        CaptureAnimateDeadWarp(counters);
        if (_idealSearch is { } ideal) counters.Add(IdealBindingKey(ideal), ideal.Question);
        CaptureEquipmentTargetCounters(counters);
        CaptureEntryTriggerCounters(counters);
        CaptureCleanupCounters(counters);
        CaptureLegendCounters(counters);
        CaptureGraveyardOrderCounters(counters);
        CaptureRaidCounters(counters);
        CaptureDamagedPlayers(counters);
        CaptureDealtDamageToOpponent(counters);
        CaptureTurnFacts(counters);
        CaptureDrawsThisTurn(counters);
        CaptureDeclaredAttacks(counters);
        CaptureExtraTurnCounters(counters);
        CaptureTurnLandPlayGrants(counters);
        CaptureChannelGrants(counters);
        CapturePlanechaseCounters(counters);
        CaptureSignatureSpellCounters(counters);
        CaptureOathbreakerReturnCounters(counters);
        CaptureCommanderMoveCounters(counters);
        return counters;
    }

    public void RestoreCounters(IReadOnlyDictionary<string, long> counters)
    {
        _openPayments.Clear();
        RestoreCommanderDamageCounters(counters);
        RestoreSpellPaymentCounters(counters);
        RestoreCommanderReturnCounters(counters);
        RestoreAuraTargetIncarnationCounters(counters);
        RestoreAnimateDeadReturns(counters);
        RestoreAnimateDeadWarp(counters);
        if (!TryReadIdealBinding(counters, out _idealSearch))
            throw new InvalidOperationException("Malformed Enduring Ideal search continuation.");
        RestoreInstillUses(counters);
        RestoreEquipmentTargetCounters(counters);
        RestoreEntryTriggerCounters(counters);
        RestoreCounterSources(counters);
        RestoreBlessingPumps(counters);
        RestoreDiskActivations(counters);
        RestoreDepartedEntryManaSources(counters);
        RestoreDepartedOwnGraveyardLibraryTopSources(counters);
        RestoreBalanceCounters(counters);
        RestoreEachOpponentDiscardCounters(counters);
        RestoreCommanderAbilityDrawSources(counters);
        RestoreActivatedLootPhases(counters);
        RestoreEntryLootPhases(counters);
        RestoreEntryRummagePhases(counters);
        RestoreCastingSacrificeValues(counters);
        RestoreCleanupCounters(counters);
        RestoreLegendCounters(counters);
        RestoreGraveyardOrderCounters(counters);
        RestoreRaidCounters(counters);
        RestoreDamagedPlayers(counters);
        RestoreDealtDamageToOpponent(counters);
        RestoreTurnFacts(counters);
        RestoreDrawsThisTurn(counters);
        RestoreDeclaredAttacks(counters);
        RestoreExtraTurnCounters(counters);
        RestoreTurnLandPlayGrants(counters);
        RestoreChannelGrants(counters);
        RestorePlanechaseCounters(counters);
        RestoreSignatureSpellCounters(counters);
        RestoreOathbreakerReturnCounters(counters);
        RestoreCommanderMoveCounters(counters);

        if (counters.TryGetValue(AbilityCounter, out var ability))
            _nextAbilityId = ability;

        if (counters.TryGetValue(StackCounter, out var stack))
            _nextStackId = stack;
    }
}

/// <summary>Steps of the combat phase, in rules order.</summary>
public enum CombatStep
{
    None = 0,
    DeclareAttackers = 1,
    DeclareBlockers = 2,
    AssignDamage = 3,
    BeforeDamagePriority = 4,
    BeforeBlockersPriority = 5,
    AfterDamagePriority = 6,
    EndOfCombatPriority = 7,
    ChooseDefendingPlayer = 8,
    BeginningOfCombatPriority = 9,
}

/// <summary>Combat sub-state, stored opaquely in <see cref="MatchState.PhaseContext"/>.</summary>
public sealed partial class MagicCombatContext : IPhaseContext
{
    public CombatStep Current { get; set; } = CombatStep.DeclareAttackers;

    public PlayerId AttackingPlayer { get; set; }

    /// <summary>
    /// The defending player, chosen at combat opening (CR 507.1) or at legacy declaration.
    /// Only their creatures may block, and unblocked damage is dealt to that seat.
    /// </summary>
    public PlayerId DefendingPlayer { get; set; }

    /// <summary>Remembers the empty-declaration boundary separately from later combat removal.</summary>
    public bool NoAttackersDeclared { get; set; }

    public List<CardInstanceId> Attackers { get; set; } = new();

    // Combat roles may change while this trigger is waiting; the declared objects do not.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<long, long>? DeclaredAttackIncarnations { get; set; }

    // A removed attacker no longer appears in Attackers, but its declaration may still resolve.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<long>? RemovedDeclaredAttackers { get; set; }

    internal void NoteAttackerRemoval(CardInstanceId id)
    {
        if (Current == CombatStep.BeforeBlockersPriority && DeclaredAttackIncarnations?.ContainsKey(id.Value) == true)
            (RemovedDeclaredAttackers ??= []).Add(id.Value);
    }

    /// <summary>Current blocking roles survive the departure of every creature they were blocking (CR 509.1g).</summary>
    public List<CardInstanceId> BlockingCreatures { get; set; } = new();

    /// <summary>
    /// Whether the assign-damage step has been entered and not yet left.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The step itself says nothing about whether it has run. It is set to <c>AssignDamage</c> and
    /// the next priority pass arrives, so "the current step is AssignDamage" means both "just
    /// entered" and "already finished" - and the combat code has to tell those apart.
    /// </para>
    /// <para>
    /// Its own flag rather than a look at the event log, for two reasons. The log grows without
    /// bound, so every damage event of the match would be scanned on every priority pass; and a
    /// restored snapshot brings back the events but not the step, so a rollback into the middle of
    /// a combat would either deal the damage twice or end a combat that was still running. Being
    /// combat state, it is captured and restored with the rest of it.
    /// </para>
    /// </remarks>
    public bool DamageStepEntered { get; set; }

    public string Step => Current.Name();

    /// <summary>A turn-based choice or declaration, not a priority window.</summary>
    public bool IsAwaitingInput => Current is CombatStep.ChooseDefendingPlayer or CombatStep.DeclareAttackers or CombatStep.DeclareBlockers;
}

public static class CombatStepExtensions
{
    internal static bool IsPriorityWindow(this CombatStep step) => step is CombatStep.BeginningOfCombatPriority
        or CombatStep.BeforeBlockersPriority or CombatStep.BeforeDamagePriority or CombatStep.AfterDamagePriority
        or CombatStep.EndOfCombatPriority;

    public static CombatStep Next(this CombatStep step) => step switch
    {
        CombatStep.ChooseDefendingPlayer => CombatStep.BeginningOfCombatPriority,
        CombatStep.BeginningOfCombatPriority => CombatStep.DeclareAttackers,
        CombatStep.DeclareAttackers => CombatStep.BeforeBlockersPriority,
        CombatStep.BeforeBlockersPriority => CombatStep.DeclareBlockers,
        CombatStep.DeclareBlockers => CombatStep.BeforeDamagePriority,
        CombatStep.BeforeDamagePriority => CombatStep.AssignDamage,
        CombatStep.AssignDamage => CombatStep.None,
        _ => CombatStep.None,
    };

    public static string Name(this CombatStep step) => step switch
    {
        CombatStep.ChooseDefendingPlayer or CombatStep.BeginningOfCombatPriority => "beginning of combat",
        CombatStep.DeclareAttackers => "declare attackers",
        CombatStep.BeforeBlockersPriority => "declare attackers",
        CombatStep.DeclareBlockers => "declare blockers",
        CombatStep.BeforeDamagePriority => "declare blockers",
        CombatStep.AssignDamage or CombatStep.AfterDamagePriority => "combat damage",
        CombatStep.EndOfCombatPriority => "end of combat",
        _ => "none",
    };
}

/// <summary>When a card may be cast. Sorceries and creatures are main-phase only; instants are always legal.</summary>
public enum CardTiming
{
    Any = 0,
    MainPhase = 1,
    Instant = 2,
    EndStep = 3,
}
