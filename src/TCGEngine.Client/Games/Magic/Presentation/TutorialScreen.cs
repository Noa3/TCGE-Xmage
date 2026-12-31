// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using SysThread = System.Threading.Thread;
using TCGEngine.Bots;
using TCGEngine.Client.Localization;
using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// A guided lesson, played locally, with no room and no server.
/// </summary>
/// <remarks>
/// <para>
/// <b>It is a full screen and not a dialog, because it is the game.</b> The card-image dialog sits
/// over a board; a lesson replaces it. The two bots are a MatchEngine the client runs itself, so
/// nothing here sends a message and nothing here waits for one - a player who has never started a
/// server can still learn the game, which is the point.
/// </para>
/// <para>
/// <b>The hint is read before every turn, and that ordering is the whole design.</b> A step
/// advances on the action and is shown between actions, so a client that observes first and asks
/// second has already passed the step it was supposed to explain. <see cref="Pump"/> reads first,
/// every time, for the player and the opponent alike.
/// </para>
/// <para>
/// <b>Two numbers, and the second one is the honest one.</b> "Schritt 3 von 5" says how far the
/// lesson got; "3 erklärt" says how much of it the player was actually told. They differ whenever a
/// step is completed by the action that would have made it visible, and showing only the first is
/// how a lesson claims to have taught something it never mentioned.
/// </para>
/// </remarks>
public partial class TutorialScreen : Control
{
    private readonly Tutorial _tutorial;
    private readonly MagicCardPool _pool;
    private readonly ulong _seed;

    private TutorialPracticeBot? _schueler;
    private TutorialBot? _tutor;
    private MatchEngine? _engine;
    private IMagicBot? _lehrer;
    private BotMatchRunner? _lauf;

    private Label _schrittTitel = null!;
    private Label _erklaerung = null!;
    private Label _fortschritt = null!;
    private Label _lessonName = null!;
    private Label _lessonSummary = null!;
    private VBoxContainer _fuehrung = null!;
    private Button _start = null!;
    private Button _weiter = null!;
    private Label _status = null!;

    /// <summary>Creates the screen for one lesson over one card pool.</summary>
    /// <param name="tutorial">The lesson to teach.</param>
    /// <param name="pool">
    /// The cards the lesson is played with. A pool the client already has, not a second one, so
    /// the lesson is played with the same cards the rest of the game uses.
    /// </param>
    /// <param name="seed">The match seed, so a lesson can be replayed identically.</param>
    public TutorialScreen(Tutorial tutorial, MagicCardPool pool, ulong seed = 0xC0FFEE_1234_5678UL)
    {
        _tutorial = tutorial ?? throw new ArgumentNullException(nameof(tutorial));
        _pool = pool ?? throw new ArgumentNullException(nameof(pool));
        _seed = seed;
    }

    /// <summary>Raised when the player wants to leave the lesson.</summary>
    public event Action? Finished;

    /// <summary>Raised with one line of text the client shows, for anything worth reporting.</summary>
    public event Action<string>? Noted;

    public override void _Ready()
    {
        Name = "TutorialScreen";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        // The same ground as every other menu screen: a lesson is part of the client, not a console.
        FrontendStyle.AddBackdrop(this);

        var margin = new MarginContainer();
        AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (var seite in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
            margin.AddThemeConstantOverride(seite, 48);

        var spalten = new HBoxContainer();
        spalten.AddThemeConstantOverride("separation", 24);
        margin.AddChild(spalten);

        // Links: der Schritt. Das ist der Grund warum der Spieler hier ist.
        var links = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(560, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        links.AddThemeConstantOverride("separation", 12);
        var schrittFlaeche = FrontendStyle.Surface(32, featured: true);
        schrittFlaeche.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        spalten.AddChild(schrittFlaeche);
        schrittFlaeche.AddChild(links);

        // The lesson's name and summary are catalogue content when the lesson gives a catalogue
        // key (lesson.magic.*); otherwise they stay the English text as written, same as before.
        // AutoTranslateMode is disabled because the shown text is already resolved - a value that
        // happened to equal another catalogue key must not be translated a second time by Godot.
        _lessonName = Content(MatchStyle.Label(string.Empty, 30, MatchStyle.Gold));
        links.AddChild(_lessonName);
        _lessonSummary = Content(MatchStyle.Label(string.Empty, 16, MatchStyle.Muted));
        links.AddChild(_lessonSummary);

        _fortschritt = MatchStyle.Label(string.Empty, 16, MatchStyle.Mint);
        links.AddChild(_fortschritt);

        _schrittTitel = Content(MatchStyle.Label(string.Empty, 24));
        links.AddChild(_schrittTitel);

        _erklaerung = Content(MatchStyle.Label(string.Empty, 17));
        _erklaerung.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        links.AddChild(_erklaerung);

        links.AddChild(FrontendStyle.Section("frontend.lesson.moves"));
        _fuehrung = new VBoxContainer();
        _fuehrung.AddThemeConstantOverride("separation", 6);
        links.AddChild(_fuehrung);

        // Rechts: der Tisch. Kein 3D-Brett fuer eine Lektion - die Karten als Liste reichen,
        // und ein Brett das man bauen muss um eine Lektion zu zeigen ist ein Brett, das man
        // zuerst warten muss.
        var rechts = new VBoxContainer { CustomMinimumSize = new Vector2(340, 0) };
        rechts.AddThemeConstantOverride("separation", 12);
        var ablaufFlaeche = FrontendStyle.Surface(24);
        ablaufFlaeche.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        spalten.AddChild(ablaufFlaeche);
        ablaufFlaeche.AddChild(rechts);
        rechts.AddChild(FrontendStyle.Section("frontend.lesson.flow"));

        // Untereinander und in der Reihenfolge, in der man sie braucht: starten, weiter, zurueck.
        var knoepfe = new VBoxContainer();
        knoepfe.AddThemeConstantOverride("separation", 8);
        rechts.AddChild(knoepfe);

        _start = FrontendStyle.Action("frontend.lesson.start", true);
        _start.CustomMinimumSize = new Vector2(0, 52);
        _start.AddThemeFontSizeOverride("font_size", 19);
        UiActionGlyphs.Apply(_start, UiActionGlyph.Start);
        _start.Pressed += StartLauf;
        knoepfe.AddChild(_start);

        _weiter = FrontendStyle.Action("frontend.lesson.next");
        _weiter.Pressed += () => { _engine = null; _lauf = null; _start.Disabled = false; };
        knoepfe.AddChild(_weiter);

        var zurueck = FrontendStyle.Action("frontend.lesson.back");
        UiActionGlyphs.Apply(zurueck, UiActionGlyph.Back);
        zurueck.Pressed += () =>
        {
            _lauf = null;
            Finished?.Invoke();
        };
        knoepfe.AddChild(zurueck);

        _status = MatchStyle.Label(string.Empty, 15, MatchStyle.Muted);
        _status.Name = "LessonStatus";
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        rechts.AddChild(_status);

        ShowStep(null);
        _localizationReady = true;
        RefreshLessonHeading();
    }

    /// <summary>The lesson's own name and summary, resolved from the catalogue when it has a key.</summary>
    private void RefreshLessonHeading()
    {
        _lessonName.Text = Localized(_tutorial.NameId, _tutorial.Name).ToUpperInvariant();
        _lessonSummary.Text = Localized(_tutorial.SummaryId, _tutorial.Summary);
    }

    /// <summary>
    /// A catalogue key's text in the player's language, or the English fallback when there is no
    /// key - which is every lesson's text before it had one, and still the only answer for a
    /// lesson that never gets one.
    /// </summary>
    private static string Localized(string? id, string fallback) =>
        id is null ? fallback : UiLocalization.Text(id);

    // The progress and status lines are formatted (numbers, supplied reasons), so a language change rewords them here.
    private bool _localizationReady;
    private TutorialHint? _shownHint;
    private string? _statusKey;
    private object[] _statusArguments = [];

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _localizationReady && IsInsideTree() && !IsQueuedForDeletion())
            Callable.From(RefreshLanguage).CallDeferred();
    }

    private void RefreshLanguage()
    {
        if (!_localizationReady || !IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
        RefreshLessonHeading();
        ShowStepText(_shownHint);
        RenderStatus();
    }

    private void SetStatus(string key, params object[] arguments)
    {
        _statusKey = key;
        _statusArguments = arguments;
        RenderStatus();
    }

    private void RenderStatus() =>
        _status.Text = _statusKey is null ? string.Empty : UiLocalization.Text(_statusKey, FormatArguments(_statusArguments));

    /// <summary>A nested (key, arguments) pair is worded first; everything else is supplied and stays as it is.</summary>
    private static object[] FormatArguments(object[] arguments) => Array.ConvertAll(arguments,
        argument => argument is (string key, object[] nested) ? UiLocalization.Text(key, FormatArguments(nested)) : argument);

    private static Label Content(Label label)
    {
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        return label;
    }

    /// <summary>
    /// Reads the hint for the current turn, before any action is taken.
    /// </summary>
    /// <remarks>
    /// The order is the whole point and it is easy to get wrong: <c>Observe</c> advances the
    /// lesson, so a hint read after it describes the next step. This runs for both seats, because
    /// a lesson about blocking advances when the opponent attacks.
    /// </remarks>
    private void Pump(MatchState zustand, IReadOnlyList<LegalAction> legal)
    {
        if (_tutor is null) return;

        if (_tutor.Describe(zustand, _schuelerSeat, legal) is not { } h) return;

        ShowStep(h);
        Progressed?.Invoke(new TutorialProgress(
            DisplayIndex(h.StepIndex), _tutorial.Steps.Count, _tutor.ShownSteps, Localized(h.TitleId, h.Title)));
    }

    /// <summary>
    /// The step index a player's screen is allowed to show, clamped to the lesson's own range.
    /// </summary>
    /// <remarks>
    /// The fix for "Step 6 of 5" lives in <see cref="TutorialDisplay.DisplayIndex"/>, a Godot-free
    /// helper a managed test can check directly; this is the thin binding to the lesson's own
    /// length.
    /// </remarks>
    private int DisplayIndex(int stepIndex) => TutorialDisplay.DisplayIndex(stepIndex, _tutorial.Steps.Count);

    /// <summary>
    /// Hands a hint to the main thread, where the labels live.
    /// </summary>
    /// <remarks>
    /// <b>CallDeferred, not Invoke.</b> Godot 4 accepts a deferred call from any thread; an
    /// immediate one from a background thread is the thing that produced the "caller thread"
    /// errors. The cost is that the hint arrives a frame later, which for a line of text a player
    /// reads is invisible - and the alternative is a lesson whose guidance never appears at all.
    ///
    /// <b>The method name is a string.</b> Godot's generated <c>MethodName</c> holds only bound
    /// methods, and this one is deliberately private, so it is not in there. <c>CallDeferred</c>
    /// takes the name as a string and resolves it on the node that owns the method - which is
    /// this one.
    /// </remarks>
    private void ZeigeAufDemHauptThread(TutorialHint hinweis)
    {
        // Als Variant-Argumente, nicht als Struct: CallDeferred nimmt Godot.Variant, und ein
        // readonly record struct aus einer anderen Assembly konvertiert nicht in eine. Die
        // catalogue ids reisen als leere Zeichenkette statt null mit - Variant kennt kein
        // C#-null fuer string in dieser Signatur, und eine leere Id bedeutet ohnehin "keine".
        CallDeferred(
            "ZeigeHinweis",
            hinweis.StepIndex,
            hinweis.Title,
            hinweis.Explanation,
            hinweis.OnTable,
            hinweis.TitleId ?? "",
            hinweis.ExplanationId ?? "");
    }

    private void ZeigeHinweis(int schritt, string titel, string text, bool aufDemTisch, string titelId, string textId)
    {
        // Die Fuehrungsliste kann der Hintergrundthread nicht als Variant mitgeben, also wird
        // sie im Hauptthread nachgerechnet - dieselbe Stellung, dieselbe Frage.
        var hinweis = new TutorialHint(
            schritt, titel, text, [], aufDemTisch,
            TitleId: titelId.Length == 0 ? null : titelId,
            ExplanationId: textId.Length == 0 ? null : textId);

        ShowStep(hinweis);

        Progressed?.Invoke(new TutorialProgress(
            DisplayIndex(schritt), _tutorial.Steps.Count, _tutor?.ShownSteps ?? 0, Localized(hinweis.TitleId, titel)));
    }

    /// <summary>
    /// Reads the lesson's next hint off the engine, without touching a single UI node.
    /// </summary>
    /// <remarks>
    /// <b>Why this is separate from <see cref="Pump"/>.</b> The match runs on a background thread -
    /// a few hundred actions would freeze a window otherwise - and Godot 4 refuses every scene-tree
    /// call from anywhere but the main thread. <c>Pump</c> used to be called from that thread and
    /// did both jobs at once, so every turn of every lesson printed
    /// <c>The caller thread can't call the function</c> and the guidance line never appeared.
    ///
    /// <b>The split.</b> The hint is a fact about the position and can be computed anywhere. Showing
    /// it is a fact about the window and can only happen there. So the thread computes and hands
    /// the hint over, and the main thread shows it - the same division the completion report below
    /// already uses, extended to the part that runs hundreds of times instead of once.
    /// </remarks>
    private TutorialHint? LeseHinweis(MatchState zustand, IReadOnlyList<LegalAction> legal) =>
        _tutor?.Describe(zustand, _schuelerSeat, legal);

    private PlayerId _schuelerSeat;

    private int _zuege;

    private readonly List<string> _protokoll = [];

    private readonly HashSet<PlayerId> _blockerSeen = [];
    private readonly List<string> _dbg = [];
    private readonly HashSet<PlayerId> _attackerSeen = [];

    /// <summary>
    /// What the player could do right now, which is what the guidance is matched against.
    /// </summary>
    /// <remarks>
    /// <b>Read through the engine, not from a cached list.</b> A guidance line that names an
    /// action the engine would refuse is worse than no line: the player presses the button the
    /// lesson suggested and the match rejects it, and the lesson looks broken rather than wrong.
    /// </remarks>
    private IReadOnlyList<LegalAction> LegalActions() =>
        _engine is null
            ? []
            : _engine.Rules.GetLegalActions(_engine.State, _schuelerSeat).ToList();

    private void ShowStep(TutorialHint? hinweis)
    {
        foreach (var kind in _fuehrung.GetChildren())
            kind.QueueFree();

        _shownHint = hinweis;
        ShowStepText(hinweis);
        if (hinweis is not { } h) return;

        foreach (var (was, wasId, empfohlen) in h.Guidance)
        {
            var zeile = Content(MatchStyle.Label(
                (empfohlen ? "\u25B8 " : "  ") + Localized(wasId, was), 16,
                empfohlen ? MatchStyle.Gold : MatchStyle.Muted));
            _fuehrung.AddChild(zeile);
        }
    }

    /// <summary>The step heading and the progress line, now resolved from the catalogue when the hint carries an id.</summary>
    private void ShowStepText(TutorialHint? hinweis)
    {
        if (hinweis is not { } h)
        {
            _schrittTitel.Text = UiLocalization.Text(_tutorial.Steps.Count == 0 ? "frontend.lesson.no_steps" : "frontend.lesson.waiting");
            _erklaerung.Text = string.Empty;
            return;
        }

        // Clamped so a finished lesson - whose StepIndex lands one past the last step, by design -
        // never reads "Step 6 of 5". See DisplayIndex for why the clamp belongs here.
        var zahl = DisplayIndex(h.StepIndex) + 1;

        var titel = Localized(h.TitleId, h.Title);
        var erklaerung = Localized(h.ExplanationId, h.Explanation);

        // The engine does not say "not right now" itself: a step whose own text is already a
        // catalogue key must not have English prose spliced in ahead of it.
        if (!h.OnTable)
            erklaerung = UiLocalization.Text("frontend.lesson.not_now", erklaerung);

        _schrittTitel.Text = $"{zahl}. {titel}";
        _erklaerung.Text = erklaerung;
        _fortschritt.Text = UiLocalization.Text("frontend.lesson.progress", zahl, _tutorial.Steps.Count, _tutor?.ShownSteps ?? 0);
    }

    private void StartLauf()
    {
        if (_engine is not null) return;

        _start.Disabled = true;

        var decks = new Dictionary<string, IReadOnlyList<string>>
        {
            // Das Lehrdeck, nicht das Spieldeck.
            //
            // Gemessen: mit mono-green bleibt die dritte Lektionsstufe auf der Haelfte
            // der Bretter unerreichbar - eine Eroeffnungshand haelt dann Forest, Serra
            // Avatar (6) und Air Elemental (4) und keine Kreatur, die ein Land bezahlt.
            // Ein Deck fuer eine Lehrpartie gehoert nicht in die Raumauswahl, und es ist
            // absichtlich kleiner als das Constructed-Minimum: eine Lehrpartie soll kurz
            // sein und etwas zeigen, nicht zwanzig Runden laufen.
            ["P0"] = _pool.GetDeckById("lehr-gruen"),
            ["P1"] = _pool.GetDeckById("lehr-rot"),
        };

        var config = new MatchConfig
        {
            Players =
            [
                // Seat names the client chooses for this local match, in the player's language at the start.
                new PlayerConfig { DisplayName = UiLocalization.Text("frontend.lesson.player_you"), DeckListId = "lehr-gruen" },
                new PlayerConfig { DisplayName = UiLocalization.Text("frontend.lesson.player_opponent"), DeckListId = "lehr-rot" },
            ],
            StartingHandSize = 7,
        };

        _engine = new MatchEngine(config, new MagicRules(_pool), decks, seed: _seed);
        _schuelerSeat = _engine.State.Players[0].Id;
        _schueler = new TutorialPracticeBot(_tutorial);
        _tutor = new TutorialBot(_tutorial);

        // Der Gegner ist leicht, aber er angreift. Das ist kein Zufall: eine Lektion, die dem
        // Spieler das Blocken beibringen soll, braucht jemanden, der angreift - und ein Gegner,
        // der nie angreift, macht aus Schritt fuenf eine Lektion, die sich selbst ueberspringt und
        // es nicht sagt. Genau das war gemessen: 3 von 5 Schritten erklaert, Lektion beendet.
        //
        // "Leicht" bleibt trotzdem richtig. Eine Lektion, die man verliert, ist eine Lektion, die
        // man unterbricht - und ein starker Gegner macht aus dem ersten Land eine Entscheidung,
        // die jemand lernen sollte, bevor er sie trifft.
        _lehrer = new HeuristicMagicBot(BotDifficulty.Casual);
        _lauf = new BotMatchRunner(
            _engine,
            new Dictionary<PlayerId, IMagicBot>
            {
                [_schuelerSeat] = _schueler,
                [_engine.State.Players[1].Id] = _lehrer,
            },
            20_000);

        SetStatus("frontend.lesson.running");
        Noted?.Invoke(UiLocalization.Text("frontend.lesson.started", _tutorial.Name));

        // Der Lauf ist ein Block von mehreren hundert Aktionen und darf den Hauptthread nicht
        // anhalten - ein eingefrorenes Fenster ist ein Fenster, aus dem der Spieler aussteigt.
        //
        // CallDeferred, nicht Invoke: der Bericht muss im Godot-Thread landen und der Thread hier
        // ist keiner. Ein Invoke von einem Hintergrundthread ist in Godot 4 eine Warnung und in
        // manchen Faellen ein Absturz, und beides faellt erst bei einem langen Lauf auf.
        var lauf = _lauf;
        var motor = _engine;
        var schueler = _schueler;
        var tutor = _tutor;
        var sitz = _schuelerSeat;

        // Der Thread startet den Lauf, nicht der Aufrufer. Ein eingefrorenes Fenster ist ein
        // Fenster, aus dem der Spieler aussteigt - und der Lauf sind mehrere hundert Aktionen.
        new SysThread(() =>
        {
            try
            {
                var res = lauf!.Run(
                    // Der Hinweis wird VOR der Aktion gelesen, und das ist der ganze Punkt.
                    //
                    // Nach der Aktion steht der Schritt-Zustand des naechsten Zuges, und ein
                    // Schritt der nur einen einzigen Moment auf dem Tisch liegt - "lege eine
                    // Kreatur aus" etwa - ist in diesem Moment schon vorbei. Die erste Fassung
                    // las im Nachlauf des Observers und kam auf 0 von 5.
                    before: zug =>
                    {
                        // Beide Sitze werden gelesen, nicht nur der Schueler. Ein Schritt wie
                        // "blocke die Attacke" liegt auf dem Tisch, wenn der GEGNER angreift -
                        // und eine Lektion, die nur den eigenen Sitz liest, zeigt genau die
                        // Schritte nicht, die man als Verteidiger braucht.
                        Positions++;

                        // Der Thread liest, der Haupt-Thread zeigt. Der Hinweis selbst ist eine
                        // Aussage ueber die Stellung und darf hier berechnet werden; das Label
                        // dahinter nicht.
                        if (LeseHinweis(zug.State, zug.LegalActions) is { } hinweis)
                            ZeigeAufDemHauptThread(hinweis);
                    },
                    observer: ev =>
                    {
                        // Hier wird nichts mehr erklaert. Der Tutor schaut sich nur an, was
                        // passiert ist, damit er weiterkommt - eine Erklaerung an dieser Stelle
                        // beschreibt die Lage nach dem Zug und damit den naechsten Schritt.
                        schueler!.Observe(motor!.State, sitz, ev.Action);
                        tutor!.Observe(motor!.State, sitz, ev.Action);
                    });

                // CallDeferred, nicht Invoke: der Bericht muss im Godot-Thread landen und der
                // Thread hier ist keiner. Ein Invoke von einem Hintergrundthread ist in Godot 4
                // eine Warnung und in manchen Faellen ein Absturz, und beides faellt erst bei
                // einem langen Lauf auf - also erst beim Spieler, nie im Test.
                //
                // The outcome travels as a catalogue key and its values and is worded on the main thread,
                // in the language the player has when it arrives (and again after a language change).
                CallDeferred(
                    nameof(ReportOutcome),
                    tutor.IsFinished ? "frontend.lesson.outcome.done"
                        : res.Converged ? "frontend.lesson.outcome.partial" : "frontend.lesson.outcome.aborted",
                    tutor.ShownSteps, _tutorial.Steps.Count, res.Failure ?? string.Empty);
            }
            catch (Exception e)
            {
                CallDeferred(nameof(ReportFailure), e.Message);
            }
        }).Start();
    }

    /// <summary>
    /// How many positions the lesson has been shown.
    /// </summary>
    /// <remarks>
    /// <b>A turn here is one decision, not one game turn.</b> It counts every position the tutor
    /// was asked about, which is what a client wants for a spinner and what the headless check
    /// wants to know the loop is not dead. Naming it after turns would promise a number it does not
    /// deliver.
    /// </remarks>
    public int Positions { get; private set; }

    /// <summary>Raised whenever the lesson moves to a step, for a client that shows a log.</summary>
    public event Action<TutorialProgress>? Progressed;

    private void ReportFailure(string grund)
    {
        SetStatus("frontend.lesson.failed", grund);
        _start.Disabled = false;
    }

    private void ReportOutcome(string ergebnis, int gezeigt, int schritte, string fehler)
    {
        // The engine's failure text is supplied prose; only an absent one is worded here.
        object[] werte = ergebnis switch
        {
            "frontend.lesson.outcome.done" => [gezeigt, schritte],
            "frontend.lesson.outcome.aborted" => [fehler.Length > 0 ? fehler : (object)("frontend.lesson.outcome.unknown", Array.Empty<object>())],
            _ => [],
        };
        SetStatus("frontend.lesson.game_over", (ergebnis, werte));
        _start.Disabled = false;

        if (_tutor is { } t && t.IsFinished)
            Noted?.Invoke(UiLocalization.Text("frontend.lesson.completed", t.ShownSteps, _tutorial.Steps.Count));
    }
}

/// <summary>
/// How far a lesson is, at one moment.
/// </summary>
/// <remarks>
/// <para>
/// <b>A value the screen hands out, not one it keeps.</b> The screen keeps a label; the lesson's
/// numbers live in the tutor. Two copies of "step 3" in two objects is two things that can
/// disagree, and the one that would disagree is the display.
/// </para>
/// </remarks>
/// <param name="StepIndex">Which step the lesson is on.</param>
/// <param name="Total">How many steps the lesson has.</param>
/// <param name="Shown">How many distinct steps have been described so far.</param>
/// <param name="Title">The current step's heading.</param>
public readonly record struct TutorialProgress(
    int StepIndex,
    int Total,
    int Shown,
    string Title);
