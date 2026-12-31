// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Client.Updates;

namespace TCGEngine.Client.Presentation;

/// <summary>The window about newer versions: which one there is, what it brings, how far the download is, and the button for the next step.</summary>
/// <remarks><see cref="UpdateService"/> asks and loads and goes on when the window is closed; the panel only shows its status.</remarks>
public partial class UpdatePanel : VBoxContainer
{
    private readonly UpdateService _service;
    private readonly Action _close;
    private readonly Func<UpdateService, Task> _install;
    private readonly Label _heading, _own, _news, _state;
    private readonly ScrollContainer _scroll;
    private readonly ProgressBar _bar = Bar();
    private readonly Button _go, _page, _later;
    private readonly FrontendToggle _search;
    private UpdateStatus? _shown;

    /// <summary>The change itself is under way: the window stays until it is decided.</summary>
    public bool Changing { get; private set; }

    /// <param name="close">Closes the window the panel stands in.</param>
    /// <param name="install">The last step: this game ends for the new one, or the system's installer takes over.</param>
    public UpdatePanel(UpdateService service, Action close, Func<UpdateService, Task> install)
    {
        (_service, _close, _install) = (service, close, install);
        Name = "UpdatePanel"; SizeFlagsVertical = SizeFlags.ExpandFill; AddThemeConstantOverride("separation", 12);
        _heading = Line("UpdateHeading", FrontendStyle.Heading("", 26, true)); _own = Line("UpdateOwn", FrontendStyle.Text("", 15, MatchStyle.Muted, true));
        _scroll = FrontendStyle.Scroll("UpdateNewsScroll"); _scroll.SizeFlagsVertical = SizeFlags.ExpandFill; AddChild(_scroll);
        _news = FrontendStyle.Text("", 16, FrontendStyle.Sage, true); _news.Name = "UpdateNews"; _news.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _news.AutoTranslateMode = AutoTranslateModeEnum.Disabled; _scroll.AddChild(_news);
        AddChild(_bar);
        _state = Line("UpdateState", FrontendStyle.Text("", 16, null, true));
        _search = FrontendStyle.Toggle("UpdateSearch", "update.search"); _search.CustomMinimumSize = new Vector2(0, 48); _search.TooltipText = "update.search_help";
        _search.SetPressedNoSignal(ClientPreferences.Load().SearchUpdates); _search.Toggled += on => Save(p => p with { SearchUpdates = on });
        AddChild(_search);
        var actions = FrontendStyle.Row(8); AddChild(actions);
        _go = Button("UpdateGo", true); _go.SizeFlagsHorizontal = SizeFlags.ExpandFill; actions.AddChild(_go); _go.Pressed += Go;
        _page = Button("UpdatePage", false); _page.Text = "update.page"; _page.CustomMinimumSize = new Vector2(210, 56); actions.AddChild(_page);
        _page.Pressed += () => OS.ShellOpen(_service.Page.AbsoluteUri);
        _later = Button("UpdateLater", false); _later.CustomMinimumSize = new Vector2(170, 56); actions.AddChild(_later); _later.Pressed += () => { if (!Changing) _close(); };
    }

    private Label Line(string name, Label label) { label.Name = name; label.AutoTranslateMode = AutoTranslateModeEnum.Disabled; AddChild(label); return label; }

    private static Button Button(string name, bool main)
    {
        var button = FrontendStyle.Action("", main); button.Name = name; button.CustomMinimumSize = new Vector2(0, 56);
        return button;
    }

    private static ProgressBar Bar()
    {
        var bar = new ProgressBar { Name = "UpdateBar", ShowPercentage = false, MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, 10) };
        var back = new StyleBoxFlat { BgColor = new Color(MatchStyle.Muted, .25f) }; var fill = new StyleBoxFlat { BgColor = MatchStyle.Gold };
        foreach (var box in new[] { back, fill }) box.SetCornerRadiusAll(5);
        bar.AddThemeStyleboxOverride("background", back); bar.AddThemeStyleboxOverride("fill", fill);
        return bar;
    }

    public override void _Ready() { Show(_service.Status); (_go.Visible ? _go : _later).GrabFocus(true); }

    public override void _Notification(int what) { if (what == NotificationTranslationChanged) _shown = null; }

    public override void _Process(double delta) { var status = _service.Status; if (status != _shown) Show(status); }

    private static void Save(Func<ClientPreferences, ClientPreferences> change)
    {
        var error = change(ClientPreferences.Load()).Save();
        if (error != Error.Ok) GD.PushWarning("[Updates] The choice could not be saved: " + error);
    }

    private void Go()
    {
        if (Changing) return;
        switch (_service.Status)
        {
            case { Phase: UpdatePhase.Loading or UpdatePhase.Preparing }: _service.Cancel(); break;
            case { Phase: UpdatePhase.Ready }: _ = Install(); break;
            case { HasOffer: true }: if (_service.Way == UpdateWay.Page) OS.ShellOpen(_service.Page.AbsoluteUri); else _ = _service.LoadAsync(); break;
            default: _ = _service.CheckAsync(); break;
        }
    }

    private async Task Install()
    {
        // The installer of a phone comes over the game, which may go on; a game that replaces itself takes no other step now.
        Changing = _service.Way == UpdateWay.Replace; _shown = null; Show(_service.Status);
        await _install(_service);
        // Still here: the new version did not come up, and the status says why.
        if (_service.Status.Phase == UpdatePhase.Failed) { Changing = false; _shown = null; }
    }

    private void Show(UpdateStatus status)
    {
        _shown = status;
        var version = status.Offer?.Version.ToString(3) ?? ""; var package = _service.Package;
        var own = _service.Own.ToString(3); static int Megabytes(long bytes) => (int)Math.Ceiling(bytes / 1048576.0);
        if (status.Offer is not null && ClientPreferences.Load().UpdateSeen != version) Save(p => p with { UpdateSeen = version });
        _heading.Text = UiLocalization.Text(status.HasOffer ? "update.heading.new" : "update.heading.own", status.HasOffer ? version : own);
        _own.Text = UiLocalization.Text("update.own", own); _own.Visible = status.HasOffer;
        _news.Text = status.Offer is null ? "" : string.Join("\n", status.Offer.NewsIn(UiCatalogue.NormalizeLocale(TranslationServer.GetLocale())).Select(line => "\u2022  " + line));
        var busy = status.Phase is UpdatePhase.Loading or UpdatePhase.Preparing;
        _bar.Visible = busy; _bar.MaxValue = Math.Max(1, status.Total); _bar.Value = status.Done;
        _state.Text = Changing ? UiLocalization.Text("update.state.changing") : status.Phase switch
        {
            UpdatePhase.Asking or UpdatePhase.Unknown => UiLocalization.Text("update.state.asking"),
            UpdatePhase.Newest => UiLocalization.Text("update.state.newest"),
            UpdatePhase.Loading => UiLocalization.Text("update.state.loading", Megabytes(status.Done), Megabytes(status.Total)),
            UpdatePhase.Preparing => UiLocalization.Text("update.state.preparing"),
            UpdatePhase.Ready => UiLocalization.Text(_service.Way == UpdateWay.Installer ? "update.state.ready_installer" : "update.state.ready"),
            UpdatePhase.Failed => UiLocalization.Text(Reason(status.Problem)),
            _ => UiLocalization.Text(_service.Way switch
            {
                UpdateWay.Page => "update.state.offered_page", UpdateWay.Installer => "update.state.offered_installer", _ => "update.state.offered",
            }),
        };
        _state.AddThemeColorOverride("font_color", status.Phase == UpdatePhase.Failed && !Changing ? MatchStyle.Danger : FrontendStyle.Sage);
        // One main button that says what it does next.
        var pageOnly = status.HasOffer && _service.Way == UpdateWay.Page;
        _go.Text = pageOnly ? "update.page" : status.Phase switch
        {
            UpdatePhase.Loading or UpdatePhase.Preparing => "common.cancel",
            UpdatePhase.Ready => _service.Way == UpdateWay.Installer ? "update.install" : "update.restart",
            UpdatePhase.Failed => "update.again",
            UpdatePhase.Offered => UiLocalization.Text("update.go", Megabytes(package?.Bytes ?? 0)),
            _ => "update.check",
        };
        _go.Disabled = Changing || status.Phase is UpdatePhase.Asking; _later.Disabled = Changing;
        _page.Visible = !pageOnly && status.Phase == UpdatePhase.Failed;
        _later.Text = busy ? "update.background" : status.HasOffer ? "update.later" : "common.close";
    }

    private static string Reason(UpdateProblem problem) => problem switch
    {
        UpdateProblem.Offline => "update.problem.offline",
        UpdateProblem.NotBelieved => "update.problem.not_believed",
        UpdateProblem.Damaged => "update.problem.damaged",
        UpdateProblem.DiskFull => "update.problem.disk",
        UpdateProblem.NotWritable => "update.problem.folder",
        UpdateProblem.DoesNotStart => "update.problem.start",
        UpdateProblem.NoInstaller => "update.problem.installer",
        _ => "update.problem.replace",
    };
}

/// <summary>The release number in the main menu's last row. It opens the window about updates, and stands out while there is one.</summary>
public partial class UpdateButton : Button
{
    private readonly UpdateService _service;
    private UpdateStatus? _shown;
    private bool _standsOut;

    public UpdateButton(UpdateService service)
    {
        _service = service; Name = "Version"; AutoTranslateMode = AutoTranslateModeEnum.Disabled; CustomMinimumSize = new Vector2(0, 42);
        MouseDefaultCursorShape = CursorShape.PointingHand; FrontendStyle.StyleQuiet(this); FrontendStyle.OnPicture(this);
        AddThemeFontSizeOverride("font_size", 14); TooltipText = "update.button_help";
    }

    public override void _Notification(int what) { if (what == NotificationTranslationChanged) _shown = null; }

    public override void _Process(double delta)
    {
        var status = _service.Status;
        if (status == _shown) return;
        _shown = status;
        Text = status.Phase switch
        {
            UpdatePhase.Loading => UiLocalization.Text("update.button.loading", (int)(100 * status.Done / Math.Max(1, status.Total))),
            UpdatePhase.Preparing => UiLocalization.Text("update.button.loading", 100),
            UpdatePhase.Ready => UiLocalization.Text("update.button.ready"),
            _ => status.HasOffer ? UiLocalization.Text("update.button.new", status.Offer!.Version.ToString(3)) : _service.Own.ToString(3),
        };
        if (status.HasOffer == _standsOut) return;
        // As strong as the main button of a window: whoever only looks at the pictures of the menu still sees that there is something.
        _standsOut = status.HasOffer;
        if (_standsOut) FrontendStyle.StyleAction(this, true); else { FrontendStyle.StyleQuiet(this); FrontendStyle.OnPicture(this); }
        AddThemeFontSizeOverride("font_size", _standsOut ? 15 : 14);
    }
}
