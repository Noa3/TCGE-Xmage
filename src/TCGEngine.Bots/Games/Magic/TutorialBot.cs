// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Bots;

/// <summary>
/// What the tutor tells the player at this moment.
/// </summary>
/// <remarks>
/// <para>
/// <b>A separate value from the bot's decision.</b> The client needs the text and the offered
/// choices; the match runner needs an action. Keeping them apart means the tutor can be run
/// without a match at all - which is how the tests use it, and how a replay viewer could show what
/// the player was being taught without playing it again.
/// </para>
/// </remarks>
/// <param name="StepIndex">Which step this is, or -1 when the lesson has ended.</param>
/// <param name="Title">The step's heading, or a closing message - English, the fallback.</param>
/// <param name="Explanation">Why the step matters right now - English, the fallback.</param>
/// <param name="Guidance">
/// One line per offered choice: the English fallback text, the catalogue key for it (or null for
/// no catalogue entry), and whether it is the lesson's recommended choice.
/// </param>
/// <param name="OnTable">Whether the step's situation is still on the table.</param>
/// <param name="TitleId">The catalogue key for <see cref="Title"/>, or null for the English text.</param>
/// <param name="ExplanationId">The catalogue key for <see cref="Explanation"/>, or null for the English text.</param>
public readonly record struct TutorialHint(
    int StepIndex,
    string Title,
    string Explanation,
    IReadOnlyList<(string Why, string? WhyId, bool IsRecommended)> Guidance,
    bool OnTable,
    string? TitleId = null,
    string? ExplanationId = null);

/// <summary>
/// A bot that teaches.
/// </summary>
/// <remarks>
/// <para>
/// <b>It narrows and explains; it does not play.</b> The whole value of a guided lesson is that the
/// player makes the move. A tutor bot that decided for you would be a demo, and would teach nothing
/// that a recorded replay would not teach as well.
/// </para>
/// <para>
/// <b>The same machinery serves archetypes.</b> Nothing here knows what a tutorial is - it knows a
/// list of steps and whether each is on the table. An archetype exercise is a list of steps with
/// other contents, and an interactive lesson is a list of steps that ends.
/// </para>
/// <para>
/// <b>When the step is no longer on the table the tutor shuts up.</b> Carrying on with a hint about
/// a situation that no longer exists teaches the wrong thing, and the most common way that happens
/// is a step about the main phase surviving into the combat damage step, where the advice is not
/// merely unhelpful but impossible to follow.
/// </para>
/// </remarks>
public sealed class TutorialBot : IMagicBot
{
    private readonly Tutorial _tutorial;
    private int _step;
    private bool _finished;

    /// <summary>Creates a tutor for the given lesson, starting at its first step.</summary>
    public TutorialBot(Tutorial tutorial, int startStep = 0)
    {
        ArgumentNullException.ThrowIfNull(tutorial);

        _tutorial = tutorial;
        _step = Math.Clamp(startStep, 0, Math.Max(0, tutorial.Steps.Count - 1));

        // Eine Lektion ohne Schritte ist fertig, nicht kaputt. Ohne das bleibt IsFinished false
        // und CurrentStep null, und ein Client, der den Tutor anzeigt solange !IsFinished, zeigt
        // einen Tutor an, der nichts zu sagen hat und nie aufhoert - weil nichts den Zustand
        // aendert, der ihn beenden wuerde.
        _finished = tutorial.Steps.Count == 0;
    }

    /// <summary>What the player is being told, for the client to show.</summary>
    public TutorialHint? LastHint { get; private set; }

    /// <summary>The current step, or null once the lesson is over.</summary>
    public TutorialStep? CurrentStep =>
        _finished || _step >= _tutorial.Steps.Count ? null : _tutorial.Steps[_step];

    /// <summary>True once every step has been completed.</summary>
    public bool IsFinished => _finished;

    /// <inheritdoc/>
    public string Name => $"Tutor ({_tutorial.Name})";

    /// <summary>
    /// Records what the player did and returns the hint for the next moment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Called after every action, by the player as well as the opponent's.</b> A step is
    /// completed by the player doing the thing, and the player is not the only one acting - the
    /// completion test looks at the action regardless of who took it, because "cast a spell" is
    /// done by the player and "attack" is a thing the opponent also does, and both advance the
    /// lesson.
    /// </para>
    /// </remarks>
    public void Observe(MatchState state, PlayerId player, GameAction action)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(action);

        var step = CurrentStep;

        if (step is null)
            return;

        if (step.IsComplete?.Invoke(state, player, action) != true)
            return;

        _step++;
        _finished = _step >= _tutorial.Steps.Count;
    }

    /// <summary>
    /// How many distinct steps the lesson has actually shown.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Shown, not passed.</b> This is the number a client displays and the number a test
    /// asserts: a lesson where three steps are complete and one was never described is a lesson
    /// that skipped something, and the only way to know is to count the steps that were on the
    /// table at some point.
    /// </para>
    /// <para>
    /// A step is counted once, the first time <see cref="Describe"/> finds it on the table.
    /// Counting it on every call would make a step that sits on the table across nine priority
    /// passes look like nine separate things taught.
    /// </para>
    /// <para>
    /// <b>Why this is not derivable from the step index.</b> A step can be completed on the very
    /// action that first put it on the table - casting the land that was the step - so the index
    /// can be past a step the player never saw explained. The count is the only honest answer, and
    /// it is why the ordering of Describe and Observe is a rule and not a convention.
    /// </para>
    /// </remarks>
    /// <summary>
    /// Which step the lesson is on, or -1 when it is done.
    /// </summary>
    /// <remarks>
    /// <b>Different from <see cref="ShownSteps"/>, and the difference is the interesting one.</b>
    /// This counts steps that completed, whether or not they were ever described; that counts
    /// steps that were described, whether or not they were completed. A client shows both, because
    /// a lesson that reports "step 3 of 5" and has shown nothing is a lesson that skipped three
    /// steps without saying so.
    /// </remarks>
    public int StepIndex => _finished ? -1 : _step;

    public int ShownSteps => _gezeigt.Count;

    private readonly HashSet<int> _gezeigt = [];

    /// <inheritdoc/>
    /// <remarks>
    /// <para>
    /// <b>Returns null.</b> A tutor does not act on the player's behalf - not even when it sees a
    /// move that would advance the lesson, and not even in a demonstration. The runner treats a
    /// null from a non-concluding step as a bot bug, so this is the honest answer rather than the
    /// convenient one.
    /// </para>
    /// </remarks>
    public GameAction? Decide(
        MatchState state,
        PlayerId self,
        IReadOnlyList<LegalAction> legalActions)
    {
        LastHint = Describe(state, self, legalActions);
        return null;
    }

    /// <summary>
    /// Works out what to tell the player, and which of the offered choices is the lesson's.
    /// </summary>
    /// <remarks>
    /// <b>The recommendation is a label, not a removal.</b> Everything stays available, because a
    /// player who wants to do something the step did not anticipate should be able to - the
    /// tutor's job is to make the intended move obvious, not to make the other one impossible.
    /// </remarks>
    public TutorialHint? Describe(
        MatchState state,
        PlayerId self,
        IReadOnlyList<LegalAction> legalActions)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(legalActions);

        if (_finished)
            return new TutorialHint(
                _step,
                "Lesson complete",
                "Every step of this lesson is done. Play it out from here if you like.",
                [],
                OnTable: true,
                TitleId: "frontend.lesson.step_complete_title",
                ExplanationId: "frontend.lesson.step_complete_text");

        var step = CurrentStep;

        if (step is null)
            return null;

        var onTable = step.IsOnTable(state, self);

        // Ein Schritt zaehlt als gezeigt, sobald er zum ersten Mal auf dem Tisch war - nicht
        // sobald er erledigt ist. Die beiden sind nicht dasselbe: ein Schritt kann durch genau
        // die Aktion fertig werden, die ihn sichtbar gemacht hat, und wer nur den Index zaehlt,
        // meldet eine Lektion als vollstaendig, in der etwas nie erklaert wurde.
        if (onTable)
            _gezeigt.Add(_step);

        var fuehrung = new List<(string, string?, bool)>();

        foreach (var legal in legalActions)
        {
            // Passing priority is what happens when nothing is left to do, and explaining it on
            // every step would bury the one choice the step is about.
            if (legal.Action is PassPriorityAction && step.Options.Count > 0)
                continue;

            var option = step.Options.FirstOrDefault(o => o.Matches(state, legal.Action));

            if (step.Options.Count > 0 && option is null)
                continue;

            fuehrung.Add((option?.Why ?? legal.Label, option?.WhyId, option is not null));
        }

        return new TutorialHint(
            _step,
            step.Title,
            step.Explanation,
            fuehrung,
            onTable,
            TitleId: step.TitleId,
            ExplanationId: step.ExplanationId);
    }
}