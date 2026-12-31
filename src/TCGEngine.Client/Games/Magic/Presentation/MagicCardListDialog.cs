// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Games.Magic;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The question for the Magic card list where none is embedded: what is missing, where it comes from, how big it is and
/// that it is stored on this computer. Download (with progress and cancel), choose a file, or later. On success the
/// engine reads the new list at once (<see cref="BundledMagicCatalogue.UseFile"/>), no restart.
/// </summary>
public partial class MagicCardListDialog : Control
{
    private Label _body = null!, _status = null!;
    private ProgressBar _bar = null!;
    private Button _download = null!, _choose = null!, _cancel = null!, _later = null!;
    private CancellationTokenSource? _running;

    /// <summary>Raised on the scene thread after a list was installed and the engine reads it.</summary>
    public event Action? Installed;

    /// <summary>The folder of this computer the list is stored in.</summary>
    public static string Folder => ProjectSettings.GlobalizePath("user://magic");

    /// <summary>The stored list, when there is one.</summary>
    public static string StoredFile => Path.Combine(Folder, MagicCardListSource.FileName);

    /// <summary>Hands a stored list to the engine at start, where none is embedded. True when the cards can be read.</summary>
    public static bool UseStored()
    {
        if (BundledMagicCatalogue.IsEmbedded) return true;
        if (File.Exists(StoredFile)) BundledMagicCatalogue.UseFile(StoredFile);
        return BundledMagicCatalogue.IsAvailable;
    }

    /// <summary>The file's size in megabytes (10^6 bytes), with one decimal in the player's language: 13.4 or 13,4.</summary>
    /// <remarks>By hand, not by a CultureInfo: the exported build runs .NET without culture data (invariant globalization).</remarks>
    public static string SizeInMegabytes()
    {
        var text = (MagicCardListSource.Size / 1_000_000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        var language = TranslationServer.GetLocale();
        return language.StartsWith("de", StringComparison.Ordinal) || language.StartsWith("es", StringComparison.Ordinal)
            ? text.Replace('.', ',') : text;
    }

    /// <summary>A path cut in its middle to at most <paramref name="length"/> characters, its start and its end kept.</summary>
    public static string Shortened(string path, int length)
    {
        if (path.Length <= length) return path;
        var head = (length - 1) / 3;
        return path[..head] + "…" + path[^(length - 1 - head)..];
    }

    public static MagicCardListDialog Open(Node host)
    {
        var dialog = new MagicCardListDialog { ZIndex = FrontendStyle.DialogLayer };
        host.AddChild(dialog);
        return dialog;
    }

    public override void _Ready()
    {
        Name = "MagicCardListDialog";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var shade = new ColorRect { Color = new Color(0, 0, 0, .82f), MouseFilter = MouseFilterEnum.Stop };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer();
        AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(640, 0) };
        center.AddChild(panel);
        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 18);
        panel.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        margin.AddChild(column);
        column.AddChild(new Label { Text = UiLocalization.Text("magic_cards.title"), ThemeTypeVariation = "HeaderLarge" });
        _body = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(600, 0),
            Text = UiLocalization.Text(UiLook.Edition?.CardsFromServer == true ? "magic_cards.question_workshop" : "magic_cards.question", MagicCardListSource.Project, SizeInMegabytes()) };
        column.AddChild(_body);
        // The folder on a line of its own, so that it never wraps inside a folder name.
        column.AddChild(new Label { Name = "MagicCardListFolder", Text = Shortened(Folder, 60), TooltipText = Folder,
            AutowrapMode = TextServer.AutowrapMode.Off, ClipText = true, CustomMinimumSize = new Vector2(600, 0) });
        column.AddChild(new Label { Text = UiLocalization.Text("magic_cards.nothing_else"), AutowrapMode = TextServer.AutowrapMode.WordSmart });
        _bar = new ProgressBar { Name = "MagicCardListProgress", MinValue = 0, MaxValue = MagicCardListSource.Size, ShowPercentage = true, Visible = false };
        column.AddChild(_bar);
        _status = new Label { Name = "MagicCardListStatus", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        column.AddChild(_status);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        column.AddChild(row);
        _download = FrontendStyle.Action("magic_cards.download", true); _download.Name = "MagicCardListDownload";
        _choose = FrontendStyle.Action("magic_cards.choose"); _choose.Name = "MagicCardListChoose";
        _cancel = FrontendStyle.Action("magic_cards.cancel"); _cancel.Name = "MagicCardListCancel"; _cancel.Visible = false;
        _later = FrontendStyle.Action("magic_cards.later"); _later.Name = "MagicCardListLater";
        foreach (var button in new[] { _download, _choose, _cancel, _later }) row.AddChild(button);
        _download.Pressed += () => _ = DownloadAsync();
        _choose.Pressed += Choose;
        _cancel.Pressed += () => _running?.Cancel();
        _later.Pressed += () => { _running?.Cancel(); QueueFree(); };
    }

    private void SetBusy(bool busy)
    {
        _download.Disabled = _choose.Disabled = busy;
        _cancel.Visible = _bar.Visible = busy;
    }

    private async Task DownloadAsync()
    {
        using var cancel = _running = new CancellationTokenSource();
        SetBusy(true);
        _status.Text = UiLocalization.Text("magic_cards.downloading");
        var progress = new Progress<long>(bytes => { if (IsInstanceValid(this)) _bar.Value = bytes; });
        var result = await Task.Run(() => MagicCardListDownload.RunAsync(Folder, progress, cancel.Token));
        _running = null;
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        Finish(result);
    }

    private void Choose()
    {
        var chooser = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true,
            Title = "magic_cards.choose", Filters = new[] { "*.txt;mtg-cards-data.txt" },
        };
        AddChild(chooser);
        chooser.FileSelected += path => { chooser.QueueFree(); Finish(MagicCardListDownload.Copy(path, Folder)); };
        chooser.Canceled += chooser.QueueFree;
        chooser.PopupCentered(new Vector2I(900, 620));
    }

    private void Finish(MagicCardListResult result)
    {
        SetBusy(false);
        GD.Print("MAGIC_CARD_LIST: ", result);
        if (result != MagicCardListResult.Installed)
        {
            _status.Text = UiLocalization.Text("magic_cards.result." + result.ToString().ToLowerInvariant());
            return;
        }
        BundledMagicCatalogue.UseFile(StoredFile);
        _status.Text = UiLocalization.Text("magic_cards.result.installed");
        Installed?.Invoke();
        _later.Text = UiLocalization.Text("magic_cards.close");
        _download.Visible = _choose.Visible = false;
    }
}
