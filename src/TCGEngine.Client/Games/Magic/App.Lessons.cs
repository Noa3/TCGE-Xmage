// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Bots;
using TCGEngine.Client.Presentation;
using TCGEngine.Games.Magic;

namespace TCGEngine.Client;

public partial class App
{
    private TutorialScreen? _tutorialScreen;

    /// <summary>
    /// Opens one lesson.
    /// </summary>
    /// <remarks>
    /// <b>The pool is the client's own, not a second one.</b> A lesson played with a different
    /// pool than the rest of the game teaches a game the player does not then play.
    /// </remarks>
    private void ShowLesson(Tutorial lektion)
    {
        Clear();
        var screen = new TutorialScreen(lektion, StarterCards.Build());
        _tutorialScreen = screen;
        _screen.AddChild(screen);
        // Back to the picker, not to the login: someone who goes back and has to press "lesson"
        // again has made the same journey twice, and the journey is what this screen is for.
        screen.Finished += ShowTutorialPicker;
        screen.Noted += note => Zeile(note, MatchStyle.Text);
        _status.Text = Localization.UiLocalization.Text("frontend.lessons.status_lesson", lektion.Name);
        _status.AddThemeColorOverride("font_color", MatchStyle.Mint);
    }
}
