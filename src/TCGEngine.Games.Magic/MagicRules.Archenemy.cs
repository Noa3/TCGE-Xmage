// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The Archenemy rules (CR 314, 701.32, 701.33, 704.6e, 904): scheme decks, setting a scheme in motion
/// at the archenemy's precombat main phase, ongoing schemes, abandoning, and the programs of the
/// implemented schemes.
/// </summary>
/// <remarks>
/// <para>
/// Everything a scheme needs lives in <see cref="MatchState"/>: the face-down scheme deck is the owner's
/// <see cref="ZoneKind.SchemeDeck"/> zone, a face-up scheme sits in the owner's
/// <see cref="ZoneKind.CommandZone"/>, an archenemy is marked by <see cref="MagicArchenemy.ArchenemyResource"/>,
/// counters on a scheme are ordinary card counters, and a scheme trigger waits in the module's trigger
/// queue (captured with the module counters) like any other. A snapshot therefore carries an Archenemy
/// match without any private field of its own.
/// </para>
/// <para>
/// Which setups run is decided in one place, <see cref="MagicArchenemy.SetupRefusal"/>; Setup refuses
/// the others with the same sentence the lobby shows.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    private const string SchemeQuestionPrefix = "magic.archenemy:";
    private const string DoomCounter = "doom";

    /// <summary>Player resource: the turn number up to which "You have no maximum hand size until your next turn" applies.</summary>
    internal const string NoMaximumHandSizeResource = "magic.archenemy.no-maximum-hand-size";

    /// <summary>Player resource: the turn on which <see cref="ExtraLandPlaysResource"/> applies ("You may play an additional land this turn.").</summary>
    internal const string ExtraLandPlaysTurnResource = "magic.archenemy.extra-land-plays-turn";

    /// <summary>Player resource: how many additional lands that turn allows.</summary>
    internal const string ExtraLandPlaysResource = "magic.archenemy.extra-land-plays";

    /// <summary>Whether this match plays the Archenemy rules (CR 904): its format is one of the two Archenemy formats.</summary>
    public bool IsArchenemyGame => MagicArchenemy.IsArchenemyFormat(Format);

    private static bool IsArchenemy(MatchState state, PlayerId player) =>
        state.TryGetPlayer(player, out var p) && p.Resources[MagicArchenemy.ArchenemyResource] == 1;

    internal static bool IsSchemeCard(MatchState state, CardInstanceId id) =>
        id.IsValid && state.Cards.TryGet(id) is { } card && ArchenemySchemes.IsSchemeDefinitionId(card.DefinitionId);

    /// <summary>The face-up schemes in the command zones, oldest first (CR 314.2, 904.8).</summary>
    private static IEnumerable<CardInstance> FaceUpSchemes(MatchState state) =>
        state.Cards.All().Where(card => card.Zone.Kind == ZoneKind.CommandZone
            && ArchenemySchemes.IsSchemeDefinitionId(card.DefinitionId)).OrderBy(card => card.Id.Value);

    // ------------------------------------------------------------------------------------- setup

    /// <summary>
    /// Deals the scheme decks and sets the starting life totals of an Archenemy match (CR 103.3a, 904.3,
    /// 904.5, 904.13b), or refuses a setup the engine cannot run.
    /// </summary>
    private void SetupArchenemy(MatchState state, MatchConfig config, IRandomSource rng, IEffectRuntime runtime)
    {
        if (!IsArchenemyGame)
        {
            // A scheme option without an Archenemy format would be a room that claims cards it never deals.
            if (config.Options.ContainsKey(MagicArchenemy.SetupOptionKey) || config.Options.ContainsKey(MagicArchenemy.SchemesOptionKey))
                throw new NotSupportedException("Archenemy options were given for a game that is not an Archenemy game.");
            return;
        }

        var setup = MagicArchenemy.SetupOf(config.Options);
        ConfigureArchenemySetup(setup, state.Players.Count);

        var commander = MagicArchenemy.IsCommanderVariant(Format);
        var selection = MagicArchenemy.ParseSelection(config.Options.GetValueOrDefault(MagicArchenemy.SchemesOptionKey));
        if (MagicArchenemy.ValidateSelection(selection, commander) is { } invalid)
            throw new NotSupportedException(invalid);

        // The archenemy still draws on the first turn. The official format page: "The archenemy starts with 40 life
        // and always goes first. They still draw a card during their first draw step." CR 904.2 makes the variant a
        // Team vs. Team game with shared team turns, so the multiplayer rule CR 103.8c (nobody skips) is the one the
        // variant plays, not the two-player rule CR 103.8a - with one hero as well, where the two teams have one
        // player each. With more heroes the shared team turns already say so (MagicArchenemy.TeamTurnsFor).
        if (setup == ArchenemySetup.Team)
            state.SkipFirstDraw = false;

        var seats = MagicArchenemy.ArchenemySeats(setup, state.Players.Count);
        for (var seat = 0; seat < state.Players.Count; seat++)
        {
            var player = state.Players[seat];
            var archenemy = seats.Contains(seat);
            // Supervillain Rumble: every player starts with 40 life, in Archenemy Commander as well (the official pages).
            var life = setup == ArchenemySetup.SupervillainRumble ? MagicArchenemy.RumbleStartingLife
                : MagicArchenemy.StartingLife(commander, archenemy);
            player.Life = Math.Min(life, MagicScoreSystem.MaximumLife);
            if (archenemy) player.Resources.Set(MagicArchenemy.ArchenemyResource, 1);
        }

        foreach (var seat in seats)
        {
            var owner = state.Players[seat].Id;
            var deck = selection.Count > 0 ? selection : MagicArchenemy.AutomaticDeck(rng, commander);
            var zone = state.TryGetZone(ZoneId.Of(ZoneKind.SchemeDeck, owner), out var existing)
                ? existing : state.RegisterZone(ZoneId.Of(ZoneKind.SchemeDeck, owner));
            foreach (var name in deck)
            {
                var definition = ArchenemySchemes.DefinitionOf(name);
                if (!state.Cards.TryGetDefinition(definition.Id, out _))
                    state.Cards.RegisterDefinition(definition);
                var card = new CardInstance(new CardInstanceId(state.NextCardInstanceId()), definition.Id, zone.Id, owner, owner);
                state.Cards.Add(card);
                zone.InsertAtTop(card.Id);
            }
            // CR 103.3a: each supplementary deck's owner shuffles it.
            runtime.Shuffle(zone.Id);
            runtime.Log($"{state.Players[seat].DisplayName} is an archenemy with a scheme deck of {deck.Count} cards.");
        }
    }

    /// <summary>
    /// The CR 904.2 call site: a setup the engine cannot run (Supervillain Rumble with fewer than three players) is refused
    /// with the sentence the lobby shows. The team setup is played: with one hero by the duel's turn structure, with more by
    /// the shared team turns option, switched on for those seats by <see cref="ConfigureFormatTeamTurns"/>
    /// (<see cref="ArchenemyTeamTurns"/>). Supervillain Rumble is a free-for-all with the attack multiple players option
    /// (CR 904.12a, <see cref="AttacksMultiplePlayers"/>) and a random starting player (<see cref="BeginSupervillainRumble"/>).
    /// </summary>
    private void ConfigureArchenemySetup(ArchenemySetup setup, int players)
    {
        if (MagicArchenemy.SetupRefusal(setup, players) is { } refusal)
            throw new NotSupportedException(refusal);
    }

    /// <summary>
    /// The teams of an Archenemy team setup with more than one hero (CR 904.2, 805; <see cref="MagicArchenemy.TeamTurnsFor"/>),
    /// or null for every other game: another format, Supervillain Rumble, a single hero, or a setup value
    /// <see cref="MagicArchenemy.SetupOf"/> refuses (Setup then refuses it with that sentence).
    /// </summary>
    private static MagicTeamTurns? ArchenemyTeamTurns(MagicFormat? format, IReadOnlyDictionary<string, string> options,
        IReadOnlyList<PlayerId> seats) =>
        MagicArchenemy.IsArchenemyFormat(format) && MagicArchenemy.TrySetupOf(options) is { } setup
        && MagicArchenemy.SharesTeamTurns(setup, seats.Count)
            ? MagicArchenemy.TeamTurnsFor(seats, MagicArchenemy.IsCommanderVariant(format))
            : null;

    // ------------------------------------------------------------------------------------- set in motion

    /// <summary>
    /// CR 904.9: immediately after the archenemy's precombat main phase begins, they set the top scheme
    /// of their scheme deck in motion (a turn-based action that does not use the stack).
    /// </summary>
    private void SetSchemeInMotionAtPrecombatMain(MatchState state, IEffectRuntime runtime, string phase)
    {
        if (phase != nameof(MagicPhase.PrecombatMain) || !IsArchenemyGame) return;
        var active = state.Player(state.ActivePlayer);
        if (active.HasLost || active.Resources[MagicArchenemy.ArchenemyResource] != 1) return;
        if (active.Resources[MagicArchenemy.NoSchemesTurnResource] == state.TurnNumber)
        {
            runtime.Log($"Schemes can't be set in motion this turn, so {active.DisplayName} sets no scheme in motion.");
            return;
        }
        SetSchemeInMotion(state, active.Id, runtime);
    }

    /// <summary>CR 701.32b: move the top scheme off the scheme deck and turn it face up; its "When you set this scheme in motion" triggers.</summary>
    private void SetSchemeInMotion(MatchState state, PlayerId archenemy, IEffectRuntime runtime)
    {
        if (!state.TryGetZone(ZoneId.Of(ZoneKind.SchemeDeck, archenemy), out var deck) || deck.Order.Count == 0)
        {
            runtime.Log($"{state.Player(archenemy).DisplayName} has no scheme left to set in motion.");
            return;
        }
        var scheme = deck.Order[0];
        runtime.MoveCard(scheme, ZoneId.Of(ZoneKind.CommandZone, archenemy));
        var definition = state.Cards.GetDefinition(scheme);
        runtime.Log($"{state.Player(archenemy).DisplayName} sets {definition.Name} in motion.");
        if (ArchenemySchemes.AbilityOf(definition, SchemePart.Motion) is { } motion)
            QueueSchemeTrigger(state, runtime, motion, scheme, archenemy, "set in motion");
        // A second "When you set this scheme in motion" ability triggers on the same event; an intervening "if"
        // is checked as it triggers (CR 603.4) and again as it resolves.
        if (ArchenemySchemes.AbilityOf(definition, SchemePart.SecondMotion) is { } second
            && SchemeTriggerConditionHolds(state, definition.Name, SchemePart.SecondMotion, archenemy))
            QueueSchemeTrigger(state, runtime, second, scheme, archenemy, "set in motion");
    }

    private void QueueSchemeTrigger(MatchState state, IEffectRuntime runtime, TriggeredAbility ability, CardInstanceId scheme,
        PlayerId controller, string reason)
    {
        _waitingTriggers.Add(new TriggerEngine.Pending
        {
            Id = FormattableString.Invariant($"{ability.Trigger}:{scheme}:{_triggers.NextSequence++}"),
            Ability = ability,
            Source = scheme,
            Controller = controller,
            Reason = reason,
            Targets = ability.Targets,
        });
        runtime.Log($"{state.Player(controller).DisplayName} has a waiting trigger: {state.Cards.GetDefinition(scheme).Name}");
    }

    // ------------------------------------------------------------------------------------- state-based actions

    /// <summary>
    /// CR 704.6e / 904.10: a face-up non-ongoing scheme goes face down to the bottom of its owner's
    /// scheme deck once no triggered ability of any scheme is on the stack or waiting to be put there.
    /// </summary>
    private void ApplySchemeStateBasedActions(MatchState state, IEffectRuntime runtime, List<string> applied)
    {
        if (!IsArchenemyGame) return;
        var faceUp = FaceUpSchemes(state).Where(card => !ArchenemySchemes.IsOngoing(state.Cards.GetDefinition(card.Id))).ToArray();
        if (faceUp.Length == 0) return;
        if (_waitingTriggers.Any(pending => IsSchemeCard(state, pending.Source))
            || state.Stack.Any(entry => entry.Kind == StackItemKind.TriggeredAbility && IsSchemeCard(state, entry.SourceCard)))
            return;
        foreach (var scheme in faceUp)
        {
            PutSchemeOnBottom(state, scheme.Id, runtime);
            applied.Add($"{state.Cards.GetDefinition(scheme.Id).Name} is put on the bottom of its owner's scheme deck.");
        }
    }

    /// <summary>Turns a face-up scheme face down and puts it on the bottom of its owner's scheme deck (CR 701.33b, 904.10).</summary>
    private static void PutSchemeOnBottom(MatchState state, CardInstanceId scheme, IEffectRuntime runtime)
    {
        var card = state.Cards.Get(scheme);
        var deck = ZoneId.Of(ZoneKind.SchemeDeck, card.Owner);
        runtime.MoveCard(scheme, deck);
        var zone = state.Zone(deck);
        zone.Remove(scheme);
        zone.InsertAtBottom(scheme);
        // A face-down scheme keeps nothing of the object it was (no doom counters survive a later set in motion).
        card.Counters.Clear();
        card.TurnBound.RemoveAll(effect => effect.Kind is SchemeTargetsKind or SchemeModeKind);
    }

    /// <summary>CR 701.33: abandon a face-up ongoing scheme.</summary>
    private void AbandonScheme(MatchState state, CardInstanceId scheme, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(scheme) is not { Zone.Kind: ZoneKind.CommandZone } card
            || !ArchenemySchemes.IsOngoing(state.Cards.GetDefinition(scheme)))
            return;
        PutSchemeOnBottom(state, scheme, runtime);
        runtime.Log($"{state.Player(card.Owner).DisplayName} abandons {state.Cards.GetDefinition(scheme).Name}.");
    }

    // ------------------------------------------------------------------------------------- ongoing triggers

    /// <summary>The step triggers of face-up schemes (CR 904.8), collected with the other "at the beginning of" triggers.</summary>
    /// <remarks>
    /// With shared team turns the heroes take one end step together (CR 805.4): "your opponents' end step" is that
    /// step, and the scheme triggers once in it, as it does on a single hero's end step.
    /// </remarks>
    private void CollectSchemeStepTriggers(MatchState state, IEffectRuntime runtime, string phase)
    {
        if (!IsArchenemyGame) return;
        if (phase == nameof(MagicPhase.Upkeep))
        {
            CollectSchemeUpkeepTriggers(state, runtime);
            return;
        }
        if (phase != nameof(MagicPhase.End)) return;
        var actives = state.ActivePlayers;
        foreach (var scheme in FaceUpSchemes(state).ToArray())
        {
            if (state.Player(scheme.Owner).HasLost) continue;
            var definition = state.Cards.GetDefinition(scheme.Id);
            if (actives.Contains(scheme.Owner) && ArchenemySchemes.AbilityOf(definition, SchemePart.YourEndStep) is { } yours
                && SchemeTriggerConditionHolds(state, definition.Name, SchemePart.YourEndStep, scheme.Owner))
                QueueSchemeTrigger(state, runtime, yours, scheme.Id, scheme.Owner, "the beginning of your end step");
            if (OpponentsOf(state, scheme.Owner).Any(actives.Contains)
                && ArchenemySchemes.AbilityOf(definition, SchemePart.OpponentsEndStep) is { } theirs)
                QueueSchemeTrigger(state, runtime, theirs, scheme.Id, scheme.Owner, "the beginning of an opponent's end step");
        }
    }

    /// <summary>"You have no maximum hand size until your next turn" ends as that player's next turn begins.</summary>
    private static void ExpireArchenemyUntilYourNextTurn(MatchState state, PlayerId incoming)
    {
        var player = state.Player(incoming);
        if (player.Resources[NoMaximumHandSizeResource] != 0)
            player.Resources.Set(NoMaximumHandSizeResource, 0);
    }

    /// <summary>Whether a scheme took away this player's maximum hand size (Your Puny Minds Cannot Fathom).</summary>
    internal static bool HasNoMaximumHandSizeFromScheme(MatchState state, PlayerId player) =>
        state.Player(player).Resources[NoMaximumHandSizeResource] != 0;

    /// <summary>The additional land plays a scheme gave this player this turn (This World Belongs to Me, My Tendrils Run Deep).</summary>
    internal static long SchemeLandPlayBonus(MatchState state, PlayerId player)
    {
        var resources = state.Player(player).Resources;
        return (resources[ExtraLandPlaysTurnResource] == state.TurnNumber ? resources[ExtraLandPlaysResource] : 0)
            + OngoingSchemeLandPlays(state, player);
    }

    // ------------------------------------------------------------------------------------- scheme programs

    /// <summary>
    /// Runs one scheme instruction as its ability resolves. Returns true when it asked a question and
    /// the resolution waits for the answer (the entry is put back on the stack by the caller).
    /// </summary>
    private bool RunSchemeInstruction(EffectContext ctx, SchemeInstruction instruction) =>
        ContinueScheme(ctx, instruction, step: string.Empty, answer: null);

    private bool ContinueScheme(EffectContext ctx, SchemeInstruction instruction, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var state = ctx.State;
        var runtime = ctx.Runtime;
        var you = ctx.Controller;
        var scheme = ctx.Resolution.Source;
        if (state.Player(you).HasLost) return false;
        switch (instruction.Scheme, instruction.Part)
        {
            case ("look-skyward-and-despair", SchemePart.Motion):
                CreateSchemeTokens(ctx, ArchenemySchemes.Dragon, 1);
                return false;
            case ("roots-of-all-evil", SchemePart.Motion):
                CreateSchemeTokens(ctx, ArchenemySchemes.Saproling, 5);
                return false;
            case ("the-iron-guardian-stirs", SchemePart.Motion):
                CreateSchemeTokens(ctx, ArchenemySchemes.Golem, 1);
                return false;
            case ("evil-comes-to-fruition", SchemePart.Motion):
                // "If you control ten or more lands, create seven 3/3 green Elemental creature tokens instead."
                CreateSchemeTokens(ctx, LandsControlledBy(state, you) >= 10 ? ArchenemySchemes.Elemental : ArchenemySchemes.Plant, 7);
                return false;
            case ("i-delight-in-your-convulsions", SchemePart.Motion):
            {
                var lost = 0;
                foreach (var opponent in runtime.OpponentsOf(you))
                {
                    var before = state.Player(opponent).Life;
                    runtime.LoseLife(opponent, 3);
                    lost += Math.Max(0, before - state.Player(opponent).Life);
                }
                // "You gain life equal to the life lost this way."
                if (lost > 0) runtime.GainLife(you, lost);
                return false;
            }
            case ("know-naught-but-fire", SchemePart.Motion):
                foreach (var opponent in runtime.OpponentsOf(you))
                {
                    var cards = state.Zone(ZoneId.Of(ZoneKind.Hand, opponent)).Order.Count;
                    if (cards > 0) runtime.DealDamageToPlayer(new PlayerDamage(scheme, you, opponent, cards));
                }
                return false;
            case ("mortal-flesh-is-weak", SchemePart.Motion):
            {
                var opponents = runtime.OpponentsOf(you);
                if (opponents.Count == 0) return false;
                var lowest = opponents.Min(opponent => state.Player(opponent).Life);
                // CR 119.5: a life total that "becomes" a number loses or gains the difference.
                foreach (var opponent in opponents)
                {
                    var life = state.Player(opponent).Life;
                    if (life > lowest) runtime.LoseLife(opponent, life - lowest);
                }
                return false;
            }
            case ("the-mighty-will-fall", SchemePart.Motion):
                return MightyWillFall(ctx, answer);
            case ("embrace-my-diabolical-vision", SchemePart.Motion):
                EmbraceMyDiabolicalVision(ctx);
                return false;
            case ("your-fate-is-thrice-sealed", SchemePart.Motion):
                YourFateIsThriceSealed(ctx);
                return false;
            case ("your-puny-minds-cannot-fathom", SchemePart.Motion):
                runtime.DrawCard(you, 4);
                state.Player(you).Resources.Set(NoMaximumHandSizeResource, 1);
                runtime.Log($"{state.Player(you).DisplayName} has no maximum hand size until their next turn.");
                return false;
            case ("this-world-belongs-to-me", SchemePart.Motion):
            {
                runtime.DrawCard(you, 2);
                var resources = state.Player(you).Resources;
                var already = resources[ExtraLandPlaysTurnResource] == state.TurnNumber ? resources[ExtraLandPlaysResource] : 0;
                resources.Set(ExtraLandPlaysTurnResource, state.TurnNumber);
                resources.Set(ExtraLandPlaysResource, already + 1);
                runtime.Log($"{state.Player(you).DisplayName} may play an additional land this turn.");
                return false;
            }
            case ("your-inescapable-doom", SchemePart.YourEndStep):
                return YourInescapableDoom(ctx, answer);
            case ("pay-tribute-to-me", SchemePart.Motion):
                return PayTributeToMe(ctx, step, answer);
            case ("only-blood-ends-your-nightmares", SchemePart.Motion):
                return OnlyBloodEndsYourNightmares(ctx, step, answer);
            case ("no-one-will-hear-your-cries", SchemePart.Motion):
                return NoOneWillHearYourCries(ctx, step, answer);
            case ("feed-the-machine", SchemePart.Motion):
                return SelfOrOthers(ctx, step, answer, "Feed the Machine",
                    "You sacrifice two creatures.", "Each other opponent of the archenemy sacrifices a creature.",
                    self: (target, resume) => Edict(ctx, "self", [target], 2, Creature, "Sacrifice two creatures.", resume),
                    others: (others, resume) => Edict(ctx, "others", others, 1, Creature, "Sacrifice a creature.", resume));
            case ("may-civilization-collapse", SchemePart.Motion):
                return SelfOrOthers(ctx, step, answer, "May Civilization Collapse",
                    "You sacrifice two lands.", "Each other opponent of the archenemy sacrifices a land.",
                    self: (target, resume) => Edict(ctx, "self", [target], 2, Land, "Sacrifice two lands.", resume),
                    others: (others, resume) => Edict(ctx, "others", others, 1, Land, "Sacrifice a land.", resume));
            case ("surrender-your-thoughts", SchemePart.Motion):
                return SelfOrOthers(ctx, step, answer, "Surrender Your Thoughts",
                    "You discard four cards.", "Each other opponent of the archenemy discards two cards.",
                    self: (target, resume) => Discards(ctx, "self", [target], 4, resume),
                    others: (others, resume) => Discards(ctx, "others", others, 2, resume));
            case ("the-fate-of-the-flammable", SchemePart.Motion):
                return SelfOrOthers(ctx, step, answer, "The Fate of the Flammable",
                    "This scheme deals 6 damage to you.", "This scheme deals 3 damage to each other opponent of the archenemy.",
                    self: (target, _) =>
                    {
                        ctx.Runtime.DealDamageToPlayer(new PlayerDamage(scheme, you, target, 6));
                        return false;
                    },
                    others: (others, _) =>
                    {
                        foreach (var other in others)
                            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(scheme, you, other, 3));
                        return false;
                    });
            case ("make-yourself-useful", SchemePart.Motion):
            {
                // "destroy target creature an opponent controls. If a creature is destroyed this way, you gain
                // life equal to its toughness." The toughness is the creature's last known value (CR 608.2h).
                // Ruling: a creature that isn't destroyed (indestructible, regenerated) or left before
                // resolution gains nothing. Destroyed = it left the battlefield, as DestroyWithLifeGainEffect reads it.
                if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return false;
                var toughness = ToughnessOf(state, target);
                runtime.DestroyPermanent(target.Id, "Make Yourself Useful");
                var destroyed = state.Cards.TryGet(target.Id) is not { Zone.Kind: ZoneKind.Battlefield };
                if (destroyed && toughness > 0) runtime.GainLife(you, toughness);
                return false;
            }
            case ("your-will-is-not-your-own", SchemePart.Motion):
            {
                // "gain control of target creature an opponent controls until end of turn. Untap that creature.
                // It gets +3/+3 and gains trample and haste until end of turn."
                if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield }) return false;
                new GainControlUntilEndOfTurnEffect(untapAndHaste: true).Resolve(ctx);
                new ModifyStatsEffect(3, 3, "until end of turn").Resolve(ctx);
                new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Trample).Resolve(ctx);
                return false;
            }
            case ("my-forces-are-innumerable", SchemePart.YourEndStep):
                CreateSchemeTokens(ctx, ArchenemySchemes.Horror, 1);
                return false;
            case ("my-forces-are-innumerable", SchemePart.OpponentsEndStep):
                return MyForcesAreInnumerable(ctx, step, answer);
            default:
                // The schemes of the second round live in MagicRules.SchemePrograms.cs.
                if (ContinueAddedScheme(ctx, instruction, step, answer) is { } asked) return asked;
                throw new InvalidOperationException($"The scheme instruction {instruction.Id} has no program.");
        }
    }

    private static int LandsControlledBy(MatchState state, PlayerId player) =>
        state.Battlefields.Count(card => card.Controller == player && HasCurrentType(state, card.Id, MagicCardTypes.Land));

    private static void CreateSchemeTokens(EffectContext ctx, TokenDefinitionSpec token, int count)
    {
        if (count == 1) ctx.Runtime.CreateToken(token.DefinitionId, ctx.Controller, ZoneId.Battlefield);
        else ctx.Runtime.CreateBattlefieldTokensTogether(token.DefinitionId, ctx.Controller, count);
        ctx.Log(count == 1 ? $"Create a {token.Name} token." : $"Create {count} {token.Name} tokens.");
    }

    /// <summary>"Choose an opponent with the highest life total among your opponents. That player loses 7 life."</summary>
    private bool MightyWillFall(EffectContext ctx, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        if (answer is { } chosen)
        {
            var player = new PlayerId(chosen.Request.Options.Single(option => option.Id == chosen.Answer.SelectedOptionIds[0]).Amount);
            if (!ctx.State.Player(player).HasLost) ctx.Runtime.LoseLife(player, 7);
            return false;
        }
        var highest = HighestLifeOpponents(ctx);
        if (highest.Length == 0) return false;
        if (highest.Length == 1)
        {
            ctx.Runtime.LoseLife(highest[0], 7);
            return false;
        }
        AskScheme(ctx, ctx.Controller, DecisionKind.ChooseOne, "Choose an opponent with the highest life total to lose 7 life.",
            highest.Select(player => new DecisionOption(PlayerOptionId(player), ctx.State.Player(player).DisplayName, Amount: player.Value)).ToArray(),
            1, 1, "mighty");
        return true;
    }

    /// <summary>
    /// "At the beginning of your end step, put a doom counter on this scheme, then this scheme deals damage
    /// equal to the number of doom counters on it to the opponent with the highest life total among your
    /// opponents. If two or more players are tied for highest life total, you choose one."
    /// </summary>
    private bool YourInescapableDoom(EffectContext ctx, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var scheme = ctx.Resolution.Source;
        if (answer is { } chosen)
        {
            var player = new PlayerId(chosen.Request.Options.Single(option => option.Id == chosen.Answer.SelectedOptionIds[0]).Amount);
            DoomDamage(ctx, scheme, player);
            return false;
        }
        // CR 314.7: "this scheme" is the card in the command zone that is the source of the ability.
        if (ctx.State.Cards.TryGet(scheme) is not { Zone.Kind: ZoneKind.CommandZone }) return false;
        ctx.Runtime.AddCounter(scheme, DoomCounter, 1);
        var highest = HighestLifeOpponents(ctx);
        if (highest.Length == 0) return false;
        if (highest.Length == 1)
        {
            DoomDamage(ctx, scheme, highest[0]);
            return false;
        }
        AskScheme(ctx, ctx.Controller, DecisionKind.ChooseOne, "Choose the opponent this scheme deals damage to.",
            highest.Select(player => new DecisionOption(PlayerOptionId(player), ctx.State.Player(player).DisplayName, Amount: player.Value)).ToArray(),
            1, 1, "doom");
        return true;
    }

    private static void DoomDamage(EffectContext ctx, CardInstanceId scheme, PlayerId player)
    {
        var amount = ctx.State.Cards.Get(scheme).CounterTotal(DoomCounter);
        if (amount > 0 && !ctx.State.Player(player).HasLost)
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(scheme, ctx.Controller, player, amount));
    }

    private static PlayerId[] HighestLifeOpponents(EffectContext ctx)
    {
        var opponents = ctx.Runtime.OpponentsOf(ctx.Controller);
        if (opponents.Count == 0) return [];
        var highest = opponents.Max(player => ctx.State.Player(player).Life);
        return opponents.Where(player => ctx.State.Player(player).Life == highest).OrderBy(player => player.Value).ToArray();
    }

    /// <summary>
    /// "Each player shuffles their hand and graveyard into their library. You draw seven cards, then each
    /// other player draws four cards."
    /// </summary>
    private void EmbraceMyDiabolicalVision(EffectContext ctx)
    {
        var state = ctx.State;
        var players = TurnOrderFromActive(state).Where(player => !state.Player(player).HasLost).ToArray();
        foreach (var player in players)
        {
            var library = ZoneId.Of(ZoneKind.Library, player);
            var cards = state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
                .Concat(state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order).ToArray();
            foreach (var card in cards)
                ctx.Runtime.MoveCard(card, library);
            ctx.Runtime.Shuffle(library);
        }
        ctx.Runtime.DrawCard(ctx.Controller, 7);
        foreach (var player in TurnOrderFrom(state, ctx.Controller).Where(player => player != ctx.Controller && !state.Player(player).HasLost))
            ctx.Runtime.DrawCard(player, 4);
    }

    /// <summary>"Reveal the top three cards of your library. Put all land cards revealed this way onto the battlefield and the rest into your hand."</summary>
    private static void YourFateIsThriceSealed(EffectContext ctx)
    {
        var state = ctx.State;
        var revealed = state.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller)).Order.Take(3).ToArray();
        if (revealed.Length == 0) return;
        var names = string.Join(", ", revealed.Select(id => state.Cards.GetDefinition(id).Name));
        ctx.Runtime.Log($"{state.Player(ctx.Controller).DisplayName} reveals {names}.");
        var lands = revealed.Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land)).ToArray();
        if (lands.Length > 0) ctx.Runtime.MoveCardsToBattlefieldTogether(lands);
        foreach (var card in revealed.Except(lands))
            ctx.Runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, ctx.Controller));
    }

    private static IEnumerable<PlayerId> TurnOrderFromActive(MatchState state) => TurnOrderFrom(state, state.ActivePlayer);

    private static IEnumerable<PlayerId> TurnOrderFrom(MatchState state, PlayerId first)
    {
        var order = state.TurnOrder.ToList();
        var start = order.IndexOf(first);
        return start <= 0 ? order : order.Skip(start).Concat(order.Take(start));
    }

    // ------------------------------------------------------------------------------------- choices by opponents

    private static bool Creature(MatchState state, CardInstance card) => HasCurrentType(state, card.Id, MagicCardTypes.Creature);

    private static bool Land(MatchState state, CardInstance card) => HasCurrentType(state, card.Id, MagicCardTypes.Land);

    /// <summary>The archenemy's living opponents in APNAP order (CR 101.4).</summary>
    private PlayerId[] OpponentsInApnapOrder(EffectContext ctx)
    {
        var opponents = ctx.Runtime.OpponentsOf(ctx.Controller);
        return TurnOrderFromActive(ctx.State).Where(opponents.Contains).ToArray();
    }

    private static string Ids(IEnumerable<long> ids) => string.Join(',', ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));

    private static List<long> ParseIds(string text) =>
        text.Length == 0 ? [] : text.Split(',').Select(part => long.Parse(part, CultureInfo.InvariantCulture)).ToList();

    private static IEnumerable<long> Chosen(DecisionRequest request, DecisionAnswer answer) =>
        answer.SelectedOptionIds.Select(id => request.Options.Single(option => option.Id == id).Card!.Value.Value);

    /// <summary>The state of one round of choices: whose turn to choose is after <c>Last</c>, and what was chosen so far.</summary>
    private readonly record struct Round(string Tag, PlayerId Last, List<long> Chosen, string Rest)
    {
        public static Round Parse(string step)
        {
            var parts = step.Split('|');
            return new(parts[0], new PlayerId(int.Parse(parts[1], CultureInfo.InvariantCulture)), ParseIds(parts[2]), parts.Length > 3 ? parts[3] : string.Empty);
        }

        public string Encode() => FormattableString.Invariant($"{Tag}|{Last.Value}|{Ids(Chosen)}|{Rest}");
    }

    /// <summary>
    /// "Each of these players sacrifices N [kind] of their choice": the players choose in APNAP order (each
    /// with more than N matching permanents is asked; fewer or exactly N means every one of them), then
    /// everything chosen is sacrificed at once (CR 101.4, 701.21). Returns true while a question is open;
    /// <paramref name="done"/> runs once every player has chosen.
    /// </summary>
    private bool Edict(EffectContext ctx, string tag, IReadOnlyList<PlayerId> players, int count,
        Func<MatchState, CardInstance, bool> matches, string prompt, (Round Round, DecisionRequest Request, DecisionAnswer Answer)? resume,
        Action<IReadOnlyCollection<PlayerId>>? done = null)
    {
        var chosen = resume?.Round.Chosen ?? [];
        var start = 0;
        if (resume is { } back)
        {
            chosen.AddRange(Chosen(back.Request, back.Answer));
            start = players.ToList().IndexOf(back.Round.Last) + 1;
        }
        for (var index = start; index < players.Count; index++)
        {
            var player = players[index];
            if (ctx.State.Player(player).HasLost) continue;
            var candidates = ctx.State.Battlefields.Where(card => card.Controller == player && matches(ctx.State, card))
                .OrderBy(card => card.Id.Value).ToArray();
            if (candidates.Length == 0) continue;
            if (candidates.Length <= count)
            {
                chosen.AddRange(candidates.Select(card => card.Id.Value));
                continue;
            }
            AskScheme(ctx, player, DecisionKind.ChooseCard, prompt,
                candidates.Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                    card.IsFaceDown ? "Face-down creature" : ctx.State.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray(),
                count, count, new Round(tag, player, chosen, resume?.Round.Rest ?? string.Empty).Encode());
            return true;
        }
        var victims = chosen.Select(id => new CardInstanceId(id))
            .Where(id => ctx.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray();
        // Who sacrificed is who controlled the permanent as it was sacrificed (CR 701.21a).
        var sacrificers = victims.Select(id => ctx.State.Cards.Get(id).Controller).ToHashSet();
        if (victims.Length == 1) Sacrifices.One(ctx.Runtime, victims[0]);
        else if (victims.Length > 1) Sacrifices.Together(ctx.Runtime, victims);
        done?.Invoke(sacrificers);
        return false;
    }

    /// <summary>"Each of these players discards N cards": choices in APNAP order, then one discard of everything chosen.</summary>
    private bool Discards(EffectContext ctx, string tag, IReadOnlyList<PlayerId> players, int count,
        (Round Round, DecisionRequest Request, DecisionAnswer Answer)? resume, string rest = "")
    {
        var chosen = resume?.Round.Chosen ?? [];
        var start = 0;
        if (resume is { } back)
        {
            chosen.AddRange(Chosen(back.Request, back.Answer));
            start = players.ToList().IndexOf(back.Round.Last) + 1;
        }
        for (var index = start; index < players.Count; index++)
        {
            var player = players[index];
            if (ctx.State.Player(player).HasLost) continue;
            var hand = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray();
            if (hand.Length == 0) continue;
            if (hand.Length <= count)
            {
                chosen.AddRange(hand.Select(id => id.Value));
                continue;
            }
            AskScheme(ctx, player, DecisionKind.ChooseCard,
                count == 2 ? "Discard two cards." : count == 4 ? "Discard four cards." : $"Discard {count} cards.",
                hand.Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture), ctx.State.Cards.GetDefinition(id).Name, id)).ToArray(),
                count, count, new Round(tag, player, chosen, resume?.Round.Rest ?? rest).Encode());
            return true;
        }
        var cards = chosen.Select(id => new CardInstanceId(id))
            .Where(id => ctx.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand }).ToArray();
        if (cards.Length > 0) ctx.Runtime.DiscardCardsTogether(cards);
        return false;
    }

    /// <summary>"Each opponent sacrifices a creature of their choice. If you control six or more lands, each opponent sacrifices another creature of their choice."</summary>
    private bool PayTributeToMe(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        // Ruling 2017-06-13: an opposing team chooses together (MagicRules.ArchenemyTeamChoices.cs).
        if (IsTeamStep(step) || answer is null && OpposingTeamOf(ctx) is not null) return TeamPayTributeToMe(ctx, step, answer);
        var opponents = OpponentsInApnapOrder(ctx);
        var resume = answer is { } a ? (Round.Parse(step), a.Request, a.Answer) : ((Round, DecisionRequest, DecisionAnswer)?)null;
        if (resume is null || resume.Value.Item1.Tag == "first")
        {
            if (Edict(ctx, "first", opponents, 1, Creature, "Sacrifice a creature.", resume)) return true;
            // The condition is read after the first sacrifice, as the sentence order says.
            if (LandsControlledBy(ctx.State, ctx.Controller) < 6) return false;
            return Edict(ctx, "second", OpponentsInApnapOrder(ctx), 1, Creature, "Sacrifice another creature.", null);
        }
        return Edict(ctx, "second", opponents, 1, Creature, "Sacrifice another creature.", resume);
    }

    /// <summary>"Each opponent sacrifices a creature of their choice. Then each opponent who didn't sacrifice a creature discards two cards."</summary>
    private bool OnlyBloodEndsYourNightmares(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var resume = answer is { } a ? (Round.Parse(step), a.Request, a.Answer) : ((Round, DecisionRequest, DecisionAnswer)?)null;
        if (resume is null || resume.Value.Item1.Tag == "sacrifice")
        {
            var opponents = OpponentsInApnapOrder(ctx);
            IReadOnlyCollection<PlayerId> sacrificers = [];
            if (Edict(ctx, "sacrifice", opponents, 1, Creature, "Sacrifice a creature.", resume, who => sacrificers = who))
                return true;
            var discarders = opponents.Where(player => !sacrificers.Contains(player)).ToArray();
            return Discards(ctx, "discard", discarders, 2, null,
                string.Join(',', discarders.Select(player => player.Value.ToString(CultureInfo.InvariantCulture))));
        }
        var round = resume.Value.Item1;
        var remaining = round.Rest.Length == 0 ? [] : round.Rest.Split(',').Select(id => new PlayerId(int.Parse(id, CultureInfo.InvariantCulture))).ToArray();
        return Discards(ctx, "discard", remaining, 2, resume);
    }

    /// <summary>"Each opponent chooses a creature they control, then sacrifices the rest."</summary>
    private bool NoOneWillHearYourCries(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        // Ruling 2017-06-13: an opposing team chooses together (MagicRules.ArchenemyTeamChoices.cs).
        if (IsTeamStep(step) || answer is null && OpposingTeamOf(ctx) is not null) return TeamNoOneWillHearYourCries(ctx, step, answer);
        var opponents = OpponentsInApnapOrder(ctx);
        var kept = new List<long>();
        var start = 0;
        if (answer is { } a)
        {
            var round = Round.Parse(step);
            kept = round.Chosen;
            kept.AddRange(Chosen(a.Request, a.Answer));
            start = opponents.ToList().IndexOf(round.Last) + 1;
        }
        for (var index = start; index < opponents.Length; index++)
        {
            var player = opponents[index];
            var creatures = ctx.State.Battlefields.Where(card => card.Controller == player && Creature(ctx.State, card))
                .OrderBy(card => card.Id.Value).ToArray();
            if (creatures.Length == 0) continue;
            if (creatures.Length == 1)
            {
                kept.Add(creatures[0].Id.Value);
                continue;
            }
            AskScheme(ctx, player, DecisionKind.ChooseCard, "Choose a creature to keep; you sacrifice the rest.",
                creatures.Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                    card.IsFaceDown ? "Face-down creature" : ctx.State.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray(),
                1, 1, new Round("keep", player, kept, string.Empty).Encode());
            return true;
        }
        var rest = ctx.State.Battlefields.Where(card => opponents.Contains(card.Controller) && Creature(ctx.State, card)
            && !kept.Contains(card.Id.Value)).Select(card => card.Id).ToArray();
        if (rest.Length == 1) Sacrifices.One(ctx.Runtime, rest[0]);
        else if (rest.Length > 1) Sacrifices.Together(ctx.Runtime, rest);
        return false;
    }

    /// <summary>
    /// "Target opponent chooses self or others. If that player chooses self, [self]. If the player chooses
    /// others, [others]" (Feed the Machine, May Civilization Collapse, Surrender Your Thoughts, The Fate of
    /// the Flammable). "Others" are the archenemy's other opponents; with one opponent that is no one.
    /// </summary>
    private bool SelfOrOthers(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer, string scheme,
        string selfLabel, string othersLabel,
        Func<PlayerId, (Round, DecisionRequest, DecisionAnswer)?, bool> self,
        Func<IReadOnlyList<PlayerId>, (Round, DecisionRequest, DecisionAnswer)?, bool> others)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } target) return false;
        var otherOpponents = OpponentsInApnapOrder(ctx).Where(player => player != target.Id).ToArray();
        if (answer is not { } a)
        {
            AskScheme(ctx, target.Id, DecisionKind.ChooseOne, $"Choose self or others for {scheme}.",
                [new DecisionOption("self", selfLabel), new DecisionOption("others", othersLabel)], 1, 1, "choice");
            return true;
        }
        if (step == "choice")
            return a.Answer.SelectedOptionIds[0] == "self" ? self(target.Id, null) : others(otherOpponents, null);
        var round = Round.Parse(step);
        return round.Tag == "self" ? self(target.Id, (round, a.Request, a.Answer)) : others(otherOpponents, (round, a.Request, a.Answer));
    }

    /// <summary>
    /// "At the beginning of your opponents' end step, they may sacrifice two creatures of their choice. If they do,
    /// abandon this scheme." A player with fewer than two creatures cannot sacrifice two and is not asked.
    /// </summary>
    /// <remarks>
    /// With shared team turns the opponents whose end step it is are the whole active team, and the ruling of
    /// 2017-06-13 reads the cost as "two creatures total", which "may be controlled by different teammates": the
    /// team's primary player - its first seat still in the game (CR 805.2) - answers for it and picks two among
    /// every teammate's creatures, and each creature is sacrificed by its controller. With one hero that is the
    /// hero and their own creatures, as before.
    /// </remarks>
    private bool MyForcesAreInnumerable(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var scheme = ctx.Resolution.Source;
        var opponents = ctx.Runtime.OpponentsOf(ctx.Controller);
        var team = ctx.State.ActivePlayers.Where(player => opponents.Contains(player) && !ctx.State.Player(player).HasLost).ToArray();
        if (team.Length == 0) return false;
        var player = team[0];
        var creatures = ctx.State.Battlefields.Where(card => team.Contains(card.Controller) && Creature(ctx.State, card))
            .OrderBy(card => card.Id.Value).ToArray();
        if (answer is not { } a)
        {
            if (creatures.Length < 2) return false;
            AskScheme(ctx, player, DecisionKind.ChooseOne, "Sacrifice two creatures to make the archenemy abandon My Forces Are Innumerable?",
                [new DecisionOption("sacrifice", "Sacrifice two creatures."), new DecisionOption("decline", "Don't sacrifice.")], 1, 1, "may");
            return true;
        }
        IReadOnlyList<CardInstanceId> victims;
        if (step == "may")
        {
            if (a.Answer.SelectedOptionIds[0] != "sacrifice") return false;
            if (creatures.Length > 2)
            {
                AskScheme(ctx, player, DecisionKind.ChooseCard, "Sacrifice two creatures.",
                    creatures.Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                        card.IsFaceDown ? "Face-down creature" : ctx.State.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray(),
                    2, 2, "which");
                return true;
            }
            victims = creatures.Select(card => card.Id).ToArray();
        }
        else
            victims = Chosen(a.Request, a.Answer).Select(id => new CardInstanceId(id)).ToArray();
        Sacrifices.Together(ctx.Runtime, victims);
        AbandonScheme(ctx.State, scheme, ctx.Runtime);
        return false;
    }

    // ------------------------------------------------------------------------------------- questions

    private static string PlayerOptionId(PlayerId player) => "player:" + player.Value.ToString(CultureInfo.InvariantCulture);

    private static string SchemeQuestionKey(AbilityResolution resolution, string step) =>
        FormattableString.Invariant($"{SchemeQuestionPrefix}{resolution.Id.Value}:{step}");

    private static bool IsSchemeQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(SchemeQuestionPrefix, StringComparison.Ordinal) == true;

    private static void AskScheme(EffectContext ctx, PlayerId chooser, DecisionKind kind, string prompt,
        IReadOnlyList<DecisionOption> options, int min, int max, string step)
    {
        var id = ctx.Runtime.NewDecisionId();
        ctx.Resolution.SuspendForDecision(id);
        ctx.Runtime.CreateDecision(new DecisionRequest(id, chooser, kind, prompt, options, min, max, SchemeQuestionKey(ctx.Resolution, step)));
    }

    /// <summary>The resolving scheme ability a scheme question belongs to: the top of the stack, waiting on exactly this question.</summary>
    private static StackEntry? SchemeQuestionEntry(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Kind: StackItemKind.TriggeredAbility, Countered: false }
            && entry.Resolution.SuspendedDecision == request.Id
            && entry.Resolution.Ability.Effects is [SchemeInstruction]
            && request.AbilityId?.StartsWith(SchemeQuestionKey(entry.Resolution, string.Empty), StringComparison.Ordinal) == true
            ? entry : null;
    }

    private DecisionValidation ValidateSchemeAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        if (!state.TryGetPlayer(request.Player, out var player) || player.HasLost)
            return DecisionValidation.Fail("The chooser has left the game.");
        return SchemeQuestionEntry(state, request) is null
            ? DecisionValidation.Fail("This scheme choice is no longer bound to its resolving scheme.")
            : DecisionValidation.Ok;
    }

    private DecisionValidation ApplySchemeAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateSchemeAnswer(state, request, answer);
        if (!validation.Success) return validation;
        var entry = SchemeQuestionEntry(state, request)!;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
        var instruction = (SchemeInstruction)entry.Resolution.Ability.Effects[0];
        var step = request.AbilityId![SchemeQuestionKey(entry.Resolution, string.Empty).Length..];
        if (ContinueScheme(context, instruction, step, (request, answer)))
            state.PushStack(entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
