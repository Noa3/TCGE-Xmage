// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Bots;

/// <summary>
/// A bot that follows the lesson, for practising without a player at the keyboard.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the tutorial played alone.</b> <see cref="TutorialBot"/> deliberately returns null
/// from <c>Decide</c> - it narrows and explains, and the player makes the move. That is the
/// right behaviour for a lesson and the wrong one for a practice run, because a match with two
/// bots and one of them silent produces nine actions and no game. This bot plays the
/// recommended option of the current step, which is the same advice a player is given, so
/// practising teaches the same thing the lesson explains.
/// </para>
/// <para>
/// <b>It follows, it does not improve.</b> Once the lesson is finished - or once the current step
/// has no option that matches a legal action - it hands over to a plain heuristic bot rather
/// than continuing to play the last advice. A practice run that kept making the same move after
/// the lesson ended would be a worse opponent than one that never started, and a player who
/// wanted a game did not ask for a replay of step four.
/// </para>
/// <para>
/// <b>The bot is not the authority on what is legal.</b> Options are matched against the legal
/// actions the engine offers, so a step that names a card the player does not have produces no
/// match and no illegal submission. The engine's legality check is what decides, and this bot
/// only chooses between what it was offered.
/// </para>
/// </remarks>
public sealed class TutorialPracticeBot : IMagicBot
{
    private readonly TutorialBot _tutor;
    private readonly IMagicBot _fallback;

    /// <summary>Creates a practice bot for one lesson.</summary>
    /// <param name="tutorial">The lesson to follow.</param>
    /// <param name="startStep">Which step to begin at, for resuming a saved lesson.</param>
    /// <param name="fallback">
    /// What plays once the lesson is over. Null means a normal-difficulty heuristic bot.
    /// </param>
    public TutorialPracticeBot(
        Tutorial tutorial,
        int startStep = 0,
        IMagicBot? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(tutorial);

        _tutor = new TutorialBot(tutorial, startStep);
        _fallback = fallback ?? new HeuristicMagicBot();
    }

    /// <summary>The advice for the current step, or null when the lesson is over.</summary>
    public TutorialHint? Hint => _tutor.LastHint;

    /// <summary>Whether the lesson is done, and the bot has handed over.</summary>
    public bool LessonFinished => _tutor.IsFinished;

    /// <summary>
    /// Which step the lesson is on, or -1 when it is done.
    /// </summary>
    /// <remarks>
    /// Read from the hint rather than kept here. The hint carries the step index because the
    /// tutor already tracks it, and a second copy of the same counter in two classes is two
    /// places that can disagree - and this one would disagree silently, showing a step the tutor
    /// has already passed.
    /// </remarks>
    public int StepIndex => Hint?.StepIndex ?? -1;

    public string Name => $"Practice ({_tutor.Name})";

    /// <summary>Records a move so the tutor can advance.</summary>
    /// <remarks>
    /// A client calls <see cref="Hint"/> before it takes its turn, exactly as a player would, and
    /// this is where the action lands afterwards. The order is the whole difference: a tutor that
    /// advances before it has spoken has skipped its own step.
    /// </remarks>
    public void Observe(MatchState state, PlayerId player, GameAction action) =>
        _tutor.Observe(state, player, action);

    /// <summary>
    /// The advice for the current step, computed now rather than left over from a decision.
    /// </summary>
    /// <remarks>
    /// <b>Reading this is what shows the step.</b> A step is counted as taught when the hint is
    /// read while it is on the table, so a client that only plays and never reads would finish the
    /// lesson having explained nothing - which is what the first run measured, and the reason this
    /// is a separate call rather than a side effect of <see cref="Decide"/>.
    /// </remarks>
    public TutorialHint? CurrentHint(MatchState state, PlayerId self) =>
        _tutor.Describe(state, self, []);

    /// <summary>How many distinct steps the lesson has shown.</summary>
    public int ShownSteps => _tutor.ShownSteps;

    public GameAction? Decide(
        MatchState state,
        PlayerId self,
        IReadOnlyList<LegalAction> legalActions)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(legalActions);

        // Der Hinweis wird immer berechnet, auch wenn nicht gespielt wird: die Anzeige braucht
        // ihn unabhaengig davon, wer gerade zieht.
        _tutor.Decide(state, self, legalActions);

        if (_tutor.IsFinished)
            return _fallback.Decide(state, self, legalActions);

        var schritt = _tutor.CurrentStep;

        if (schritt is null || schritt.Options.Count == 0)
            return _fallback.Decide(state, self, legalActions);

        foreach (var option in schritt.Options)
        {
            foreach (var legal in legalActions)
            {
                if (option.Matches(state, legal.Action))
                    return legal.Action;
            }
        }

        // Keine Option passt auf eine legale Aktion. Das ist kein Fehler - der Schritt ist
        // vielleicht noch nicht an der Reihe, oder die Karten fehlen - und der richtige
        // Fallback ist der normale Bot, nicht ein Nichtstun.
        return _fallback.Decide(state, self, legalActions);
    }
}
