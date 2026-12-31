// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Bots;

/// <summary>
/// One lesson: a situation the player has to recognise, and the thing they should do about it.
/// </summary>
/// <remarks>
/// <para>
/// <b>A step is a situation, not a move.</b> "Play a land" would be wrong as a rule and right as a
/// hint, because the player may already hold four lands and want to attack with them. What the
/// engine can check is whether the situation is still on the table - am I in the main phase, do I
/// have an untapped land, is it still my turn - and the player picks the move inside that. A step
/// that named the action would teach one deck and no other.
/// </para>
/// <para>
/// <b>Why not just tell the player what to do.</b> Because the point of a lesson is that the player
/// arrives at the move themselves. The tutor narrows the choices to the ones that make the lesson
/// possible and says why; it does not press the button.
/// </para>
/// </remarks>
public sealed record TutorialStep
{
    /// <summary>What the tutor is trying to teach, in English - the fallback when no id is set.</summary>
    public required string Title { get; init; }

    /// <summary>
    /// The catalogue key (lesson.magic.*) a client looks up for <see cref="Title"/>, in the
    /// player's language. Null means there is no catalogue entry and a client shows the English
    /// text as it is - which is what every lesson had before this existed.
    /// </summary>
    public string? TitleId { get; init; }

    /// <summary>One or two sentences on why this matters, not a restatement of the title - English, the fallback.</summary>
    public required string Explanation { get; init; }

    /// <summary>The catalogue key for <see cref="Explanation"/>, or null for the English fallback.</summary>
    public string? ExplanationId { get; init; }

    /// <summary>
    /// Whether the step's situation is still on the table, and so whether the player is ready for it.
    /// </summary>
    /// <remarks>
    /// Re-checked on every decision rather than latched once, because a player who passes priority
    /// can undo most of the setup for a step without ever having been ready for it.
    /// </remarks>
    public required Func<MatchState, PlayerId, bool> IsOnTable { get; init; }

    /// <summary>
    /// The choices this step allows, and what each teaches.
    /// </summary>
    /// <remarks>
    /// <b>An empty list lets everything through.</b> Some steps are lessons about reading the board
    /// rather than about making a particular move - the untap step before the first attack, say -
    /// and a step that filtered there would be teaching a choice that does not exist.
    /// </remarks>
    public IReadOnlyList<StepOption> Options { get; init; } = [];

    /// <summary>
    /// Whether the step has been completed, which is what moves the tutorial on.
    /// </summary>
    /// <remarks>
    /// <b>Checked against the action, not against the state afterwards.</b> A step that asked for a
    /// land drop and then looked for a land on the battlefield would also accept a land that
    /// arrived some other way, and the player would be moved past a lesson they had not learned.
    /// </remarks>
    public Func<MatchState, PlayerId, GameAction, bool>? IsComplete { get; init; }

    /// <summary>
    /// What to do once every step is done, and this one was not.
    /// </summary>
    /// <remarks>
    /// <b>Passing is the default and is deliberate.</b> A guided match is also a match, and a
    /// player who wants to explore rather than be taught should be able to. The tutorial ends when
    /// they stop, not when the engine drags them forward.
    /// </remarks>
    public GameAction? WhenOffTable { get; init; }
}

/// <summary>
/// One thing a player may do at a step, and what choosing it means.
/// </summary>
/// <remarks>
/// <para>
/// <b>The state is passed in rather than closed over.</b> "Play a land" cannot be answered from the
/// action alone - the action names a card, and whether that card is a land is a question about the
/// match. Capturing the state at step-construction time would freeze it, and the step is built
/// before the game exists.
/// </para>
/// </remarks>
/// <param name="Matches">Whether this is the action the step is about.</param>
/// <param name="Why">Shown when the player hovers the choice - English, the fallback.</param>
public sealed record StepOption(Func<MatchState, GameAction, bool> Matches, string Why)
{
    /// <summary>The catalogue key for <see cref="Why"/>, or null for the English fallback.</summary>
    public string? WhyId { get; init; }
}

/// <summary>
/// A named run of steps, which is what a lobby holds and what a player selects.
/// </summary>
/// <remarks>
/// <para>
/// <b>A tutorial is data, not code.</b> The alternative - a hand-written bot per lesson - means the
/// seventh lesson is a class, and a lesson that needs the board set up in a particular way needs a
/// fixture as well. Here a lesson is steps plus an optional starting position, and a new archetype
/// exercise is the same shape as a new tutorial rather than a new subsystem.
/// </para>
/// <para>
/// <b>Archetypes fit here without being bolted on.</b> "Cast a card that costs four or more" is a
/// step. So is "get three lands onto the battlefield". Those are the two halves of every ramp and
/// aggro deck, and a deck-specific exercise is the same mechanism with different steps - not a
/// different kind of exercise.
/// </para>
/// </remarks>
public sealed class Tutorial
{
    /// <summary>Creates a tutorial with an id and a display name.</summary>
    /// <param name="id">Stable identifier, so a save or a replay can name it.</param>
    /// <param name="name">What the player reads.</param>
    public Tutorial(string id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Id = id;
        Name = name;
    }

    /// <summary>Stable identifier.</summary>
    public string Id { get; }

    /// <summary>What the player reads in the menu - English, the fallback when <see cref="NameId"/> is unset.</summary>
    public string Name { get; }

    /// <summary>
    /// The catalogue key (lesson.magic.*) a client looks up for <see cref="Name"/>, in the
    /// player's language. Null means a client shows the English text as it is.
    /// </summary>
    public string? NameId { get; init; }

    /// <summary>One line describing what the player will practise - English, the fallback.</summary>
    public string Summary { get; init; } = "";

    /// <summary>The catalogue key for <see cref="Summary"/>, or null for the English fallback.</summary>
    public string? SummaryId { get; init; }

    /// <summary>The steps, in order.</summary>
    public IReadOnlyList<TutorialStep> Steps { get; init; } = [];

    /// <summary>
    /// The deck the lesson is played with, when the lesson needs a specific one.
    /// </summary>
    /// <remarks>
    /// <b>Null means the player's own deck.</b> A first lesson that quietly swapped in a different
    /// deck would teach the rules on cards the player will not own, and the moment they used their
    /// own deck the lesson would not fit any more.
    /// </remarks>
    public Func<IReadOnlyList<string>>? DeckProvider { get; init; }
}