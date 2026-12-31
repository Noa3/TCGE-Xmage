// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// The lessons a player meets in their first game.
/// </summary>
/// <remarks>
/// <para>
/// <b>Four steps plus one, because that is what the first game needs.</b> Land, second land,
/// creature, attack, block. Everything else can be worked out while playing; none of these can be -
/// a player who does not know that a land is played sideways is stuck before they hold a card
/// worth playing.
/// </para>
/// <para>
/// <b>Every title is the situation, not the answer.</b> "Play a land" as a heading teaches the
/// answer and leaves nothing to work out; "Get a land onto the battlefield" states the goal and
/// lets the player discover that lands go sideways, which is the thing actually being learned.
/// </para>
/// <para>
/// <b>Written against strings, not enums.</b> MatchState.Phase and IPhaseContext.Step are strings,
/// and comparing them to MagicPhase and CombatStep here would make the bots project depend on the
/// Magic rules module - the wrong way round, because the tutorial mechanism is meant to serve every
/// game. A rename in the rules module breaks the build here rather than silently making a step
/// unreachable, which is the failure this is written to avoid.
/// </para>
/// </remarks>
public static class MagicTutorials
{
    /// <summary>The phase name the rules module uses for the main phase.</summary>
    /// <summary>
    /// The two main phases, as one test.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>There is no phase called "MainPhase".</b> Magic has a precombat main phase and a
    /// postcombat main phase, and the engine names them <c>PrecombatMain</c> and
    /// <c>PostcombatMain</c>. The three steps that needed "the main phase" compared against a
    /// string that never appears, so their IsOnTable was never true - and the tutor stayed silent
    /// through the first two turns of every lesson. It looked like the bot was broken; the
    /// predicate was.
    /// </para>
    /// <para>
    /// Both phases count. A step that is about putting a card on the battlefield is equally true
    /// in either, and a player who wants to attack may well play their land postcombat.
    /// </para>
    /// </remarks>
    private static bool IsMainPhase(MatchState state) =>
        state.Phase is nameof(MagicPhase.PrecombatMain) or nameof(MagicPhase.PostcombatMain);

    /// <summary>The combat step name the rules module uses when attackers are declared.</summary>
    /// <summary>
    /// The combat step a step is looking for.
    /// </summary>
    /// <remarks>
    /// <b>An enum, not a name.</b> This used to be the string "DeclareAttackers" compared against
    /// <c>MagicCombatContext.Step</c>, which is <c>CombatStep.Name()</c> - a human-facing label
    /// that reads "declare attackers". The comparison was therefore never true, in any match, ever:
    /// both combat steps were invisible to every lesson and the first game reported three of five
    /// steps explained without any of it being wrong in a way a reader could see.
    ///
    /// <b>Why the label cannot be compared and only displayed.</b> It is a phrase in English, it
    /// exists so a log line says something a player can read, and a label that is also a key is a
    /// label that someone will eventually reword. Comparing the enum has no such failure mode.
    /// </remarks>
    private const CombatStep DeclareAttackers = CombatStep.DeclareAttackers;

    /// <summary>The combat step a step is looking for when blockers are declared.</summary>
    private const CombatStep DeclareBlockers = CombatStep.DeclareBlockers;

    /// <summary>Land, a second land, a creature, an attack, and a block.</summary>
    /// <summary>
    /// The registry id Magic's lessons are filed under.
    /// </summary>
    /// <remarks>
    /// <b>Must match the game registry's id.</b> It is written out rather than referenced because
    /// the bots project does not reference the game modules - the tutorial mechanism is meant to
    /// serve every game, and a reference from here to Magic would be the wrong way round. A
    /// mismatch shows up as an empty lesson list, not as a build break, which is the lesser
    /// failure and worth saying so here.
    /// </remarks>
    public const string GameId = "magic";

    /// <summary>Every lesson Magic offers.</summary>
    public static IReadOnlyList<Tutorial> All() => [FirstGame()];

    /// <summary>
    /// Files Magic's lessons under the shared catalogue.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>No parameter, and that is forced rather than chosen.</b> <see cref="TutorialCatalogue"/>
    /// is a static class, so it cannot be handed around as an argument. An earlier version took
    /// one and did not compile; the fix is not to make the catalogue an instance, because a
    /// catalogue that exists per caller is a catalogue whose contents depend on who is holding it.
    /// </para>
    /// <para>
    /// <b>Called once, from the game's own factory.</b> A module that registered on load would
    /// register twice in a host that loads it twice, and the registry would silently keep the
    /// last one - right by luck rather than by design.
    /// </para>
    /// </remarks>
    public static void RegisterWith() => TutorialCatalogue.Register(GameId, All);

    public static Tutorial FirstGame() => new("magic.first-game", "Your first game")
    {
        NameId = "lesson.magic.first_game.name",
        Summary = "Land, a creature, an attack and a block.",
        SummaryId = "lesson.magic.first_game.summary",

        Steps =
        [
            new TutorialStep
            {
                Title = "Get a land onto the battlefield",
                TitleId = "lesson.magic.first_game.step.land1.title",
                Explanation =
                    "Lands make mana, and mana pays for everything else. A land enters the "
                    + "battlefield tapped - that is why it is played sideways.",
                ExplanationId = "lesson.magic.first_game.step.land1.text",

                // "Noch kein Land" ist die Bedingung dafuer, dass der Schritt Arbeit offen hat -
                // nicht dafuer, dass er sichtbar ist. Beides in eine Bedingung zu schreiben ist
                // der Fehler, der diesen Schritt nie zeigen liess: im Moment in dem der Spieler
                // zum ersten Mal fragt, hat er das Land schon gelegt, die Bedingung ist falsch,
                // und der Schritt wird uebersprungen statt erklaert.
                //
                // Sichtbar heisst: der Spieler ist dran und die Phase ist eine Hauptphase. Sobald
                // das Land liegt, ist die Lage fuer diesen Schritt vorbei - dann soll er
                // verschwinden, nicht leise bleiben.
                IsOnTable = (state, self) =>
                    state.ActivePlayer == self
                    && IsMainPhase(state)
                    && Count(state, self, "Land") == 0,

                Options =
                [
                    new StepOption(
                        (state, a) => a is PlayCardAction { Card: var id } && IsOfType(state, id, "Land"),
                        "Play a land from your hand. It arrives tapped.")
                    {
                        WhyId = "lesson.magic.first_game.step.land1.option",
                    },
                ],

                IsComplete = (state, _, action) => action is PlayCardAction { Card: var id }
                    && IsOfType(state, id, "Land"),
            },

            new TutorialStep
            {
                Title = "Get a second land down",
                TitleId = "lesson.magic.first_game.step.land2.title",
                Explanation =
                    "One land buys a one-mana spell. Two buy a two-mana one, which is where most "
                    + "creatures start. Your mana only refills when your next turn begins.",
                ExplanationId = "lesson.magic.first_game.step.land2.text",

                IsOnTable = (state, self) =>
                    state.ActivePlayer == self
                    && IsMainPhase(state)
                    && Count(state, self, "Land") == 1,

                Options =
                [
                    new StepOption(
                        (state, a) => a is PlayCardAction { Card: var id } && IsOfType(state, id, "Land"),
                        "Play another land.")
                    {
                        WhyId = "lesson.magic.first_game.step.land2.option",
                    },
                ],

                IsComplete = (state, _, action) => action is PlayCardAction { Card: var id }
                    && IsOfType(state, id, "Land"),
            },

            new TutorialStep
            {
                Title = "Put a creature onto the battlefield",
                TitleId = "lesson.magic.first_game.step.creature.title",
                Explanation =
                    "Creatures are how you affect the other player. A creature that has just "
                    + "arrived cannot attack this turn - summoning sickness - so putting one down "
                    + "early is worth more than putting a large one down late.",
                ExplanationId = "lesson.magic.first_game.step.creature.text",

                IsOnTable = (state, self) =>
                    state.ActivePlayer == self
                    && IsMainPhase(state)
                    && Count(state, self, "Creature") == 0,

                Options =
                [
                    new StepOption(
                        (state, a) => a is PlayCardAction { Card: var id } && IsOfType(state, id, "Creature"),
                        "Cast a creature.")
                    {
                        WhyId = "lesson.magic.first_game.step.creature.option",
                    },
                ],

                IsComplete = (state, _, action) => action is PlayCardAction { Card: var id }
                    && IsOfType(state, id, "Creature"),
            },

            new TutorialStep
            {
                Title = "Attack with a creature",
                TitleId = "lesson.magic.first_game.step.attack.title",
                Explanation =
                    "Declaring an attacker turns it sideways. Your opponent gets to block, and "
                    + "every attacker without a blocker deals its power to them.",
                ExplanationId = "lesson.magic.first_game.step.attack.text",

                IsOnTable = (state, self) =>
                    state.ActivePlayer == self
                    && IsStep(state, DeclareAttackers)
                    && Count(state, self, "Creature") > 0,

                Options =
                [
                    new StepOption(
                        (_, a) => a is DeclareAttackersAction { Attackers.Count: > 0 },
                        "Attack with one of your creatures.")
                    {
                        WhyId = "lesson.magic.first_game.step.attack.option",
                    },
                ],

                IsComplete = (_, _, action) =>
                    action is DeclareAttackersAction { Attackers.Count: > 0 },
            },

            new TutorialStep
            {
                Title = "Block the attack",
                TitleId = "lesson.magic.first_game.step.block.title",
                Explanation =
                    "This is what stops an attack. A creature that blocks neither takes nor deals "
                    + "damage - it simply keeps yours from getting through, and dies to anything "
                    + "big enough.",
                ExplanationId = "lesson.magic.first_game.step.block.text",

                IsOnTable = (state, _) =>
                    IsStep(state, DeclareBlockers)
                    && state.PhaseContext is MagicCombatContext combat
                    && combat.DefendingPlayer.IsValid,

                Options =
                [
                    new StepOption(
                        (_, a) => a is DeclareBlockersAction,
                        "Declare your blockers - or none, if you have nothing to block with.")
                    {
                        WhyId = "lesson.magic.first_game.step.block.option",
                    },
                ],

                // "Eine Aktion dieser Art wurde abgegeben" ist nicht dasselbe wie "ein Blocker
                // wurde deklariert". DeclareBlockersAction traegt Assignments, und die koennen
                // leer sein - "keine Blocker" ist eine legale Antwort auf eine Attacke. Ohne die
                // Pruefung gilt der Schritt als erledigt, wenn der Spieler ausdruecklich NICHT
                // blockt, und die Lektion behauptet dann etwas Falsches.
                //
                // Die Option darueber bleibt "oder keine, wenn du nichts hast": der Spieler darf
                // den Schritt nicht blockieren muessen, nur weil er ihn nicht kennt. Er muss
                // ihn nur einmal richtig machen.
                IsComplete = (_, _, action) => action is DeclareBlockersAction { Assignments.Count: > 0 },
            },
        ],
    };

    /// <summary>
    /// How many of a card type a player controls on the battlefield.
    /// </summary>
    /// <remarks>
    /// <b>On the battlefield only.</b> A land in hand is a land the player wants, not a land they
    /// have, and the first step is about exactly that difference.
    /// </remarks>
    private static int Count(MatchState state, PlayerId player, string type) =>
        state.CardsControlledBy(player)
            .Count(c => c.Zone.Kind == ZoneKind.Battlefield && HasType(state, c.DefinitionId, type));

    /// <summary>
    /// Whether the match is in a given combat step.
    /// </summary>
    /// <remarks>
    /// <b>A null phase context means "no combat", not "unknown".</b> A game without a combat step
    /// never sets one, and treating that as a match would offer a block step in a game that has no
    /// blocking.
    /// </remarks>
    private static bool IsStep(MatchState state, CombatStep step) =>
        state.PhaseContext is MagicCombatContext combat && combat.Current == step;

    /// <summary>
    /// Whether a definition's type line names the given type.
    /// </summary>
    /// <remarks>
    /// <b>Exact membership, not a substring.</b> A substring test on the joined type line would
    /// match "Land" inside "Island" and inside "Plains", which is the difference between a step that
    /// appears when it should and one that never appears at all.
    /// </remarks>
    private static bool HasType(MatchState state, string definitionId, string type) =>
        state.Cards.TryGetDefinition(definitionId, out var definition)
        && definition.Types.Any(t => string.Equals(t, type, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a card of the given type was played by this action.</summary>
    private static bool IsOfType(MatchState state, CardInstanceId id, string type) =>
        state.Cards.TryGet(id) is { } card && HasType(state, card.DefinitionId, type);
}