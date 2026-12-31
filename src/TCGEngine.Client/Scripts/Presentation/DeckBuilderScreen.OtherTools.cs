// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

// Reading other tools' deck lists and writing a deck for them (DeckDialects, DeckExports): the deck tools of the
// games that have them. Compiled with the game whose tools they are; an edition without it reads its own files elsewhere.
public partial class DeckBuilderScreen
{
    private const int ExportArena = 0, ExportXMage = 1, ExportYdk = 2, ExportSites = 4;

    /// <summary>
    /// The deck of a text the workshop's own reader refused, where the text is another tool's list.
    /// </summary>
    /// <param name="fileName">The file the text was read from, or empty for the clipboard.</param>
    /// <param name="note">What the list held that the deck does not.</param>
    /// <param name="refusal">Why the list could not be loaded although it was read; null when it is no list at all.</param>
    partial void ReadOtherToolsList(string text, string fileName, ref DeckBuilder? deck, ref string? note, ref string? refusal)
    {
        var said = DeckDialects.Translate(_source, text, fileName.Length > 0 ? Path.GetFileNameWithoutExtension(fileName) : null);
        if (said is null) return;
        try
        {
            var read = DeckFileLoadPolicy.Read(_source, said.Text);
            note = DialectNote(said, read.FinishesNotKept.Count);
            deck = read;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or OverflowException)
        {
            refusal = ex.Message;
        }
    }

    // XMage and Forge, Magic Online, Cockatrice, and the simulators of other games.
    partial void AddOtherToolFilters(List<string> filters) =>
        filters.AddRange(new[] { "*.dck;XMage, Forge", "*.dek;Magic Online", "*.cod;Cockatrice", "*.ydk;YDK" });

    private static string DialectNote(DeckDialects.Translation said, int finishesNotKept)
    {
        var parts = new List<string>
        {
            said.Kind switch
            {
                DeckDialects.Kind.XMage => UiLocalization.Text("deck_dialect.read_as", "XMage"),
                DeckDialects.Kind.Forge => UiLocalization.Text("deck_dialect.read_as", "Forge"),
                DeckDialects.Kind.MagicOnline => UiLocalization.Text("deck_dialect.read_as", "Magic Online"),
                DeckDialects.Kind.Cockatrice => UiLocalization.Text("deck_dialect.read_as", "Cockatrice"),
                DeckDialects.Kind.Ydk => UiLocalization.Text("deck_dialect.read_as", "YDK"),
                DeckDialects.Kind.Ydke => UiLocalization.Text("deck_dialect.read_as", "ydke://"),
                _ => UiLocalization.Text("deck_dialect.read_as_text"),
            },
        };
        if (said.Aside > 0) parts.Add(UiLocalization.Text("deck_dialect.aside", said.Aside));
        if (said.OtherPrintings > 0) parts.Add(UiLocalization.Text("deck_dialect.other_printings", said.OtherPrintings));
        if (finishesNotKept > 0) parts.Add(UiLocalization.Text("deck_dialect.finishes", finishesNotKept));
        if (said.SecondCommanders.Count > 0) parts.Add(UiLocalization.Text("deck_dialect.second_commander", string.Join(", ", said.SecondCommanders)));
        if (said.Unread.Count > 0) parts.Add(UiLocalization.Text("deck_dialect.unread", said.Unread.Count, Shortened(said.Unread[0])));
        if (said.FirstOfTwo.Count > 0) parts.Add(UiLocalization.Text("deck_dialect.first_of_two", said.FirstOfTwo.Count, Shortened(said.FirstOfTwo[0])));
        return string.Join(" ", parts);
    }

    private static string Shortened(string line) => line.Length <= 40 ? line : line[..40] + "…";

    partial void AddOtherToolExports(PopupMenu menu)
    {
        if (_source is MagicDeckSource)
        {
            menu.AddItem("deck_export.arena", ExportArena);
            // Moxfield's notation, with the foil and etched marks Arena and XMage have no word for.
            menu.AddItem("deck_export.sites", ExportSites);
            menu.AddItem("deck_export.xmage", ExportXMage);
        }
    }

    partial void ExportForOtherTool(int kind)
    {
        if (kind is ExportArena or ExportSites)
        {
            try { ClipboardTextWriter(kind == ExportSites ? DeckExports.SiteText(_source, _builder) : DeckExports.ArenaText(_source, _builder)); }
            catch (Exception)
            {
                // A clipboard provider's message can hold what was on the clipboard.
                SetzeStatus(UiLocalization.Text("deck_export.clipboard_failed"), true);
                return;
            }
            SetzeStatus(kind == ExportSites ? UiLocalization.Text("deck_export.copied_sites", _builder.Size)
                : UiLocalization.Text("deck_export.copied", _builder.Size) + FinishesUnmarked("Arena"));
            return;
        }

        var original = _builder;
        var completed = false;
        var extension = kind == ExportYdk ? "ydk" : "dck";
        var chooser = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.SaveFile,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
            Title = "deck_export.title",
            Filters = new[] { kind == ExportYdk ? "*.ydk;YDK" : "*.dck;XMage" },
            CurrentFile = $"{SanitizeFuerDatei(_builder.Name)}.{extension}",
        };
        AddChild(chooser);
        chooser.FileSelected += path =>
        {
            // QueueFree is deferred: consume the callback before disk access or user events.
            if (completed) return;
            completed = true;
            try
            {
                ExportChosenFile(kind, path, original);
            }
            finally { if (GodotObject.IsInstanceValid(chooser)) chooser.QueueFree(); }
        };
        chooser.Canceled += () =>
        {
            if (completed) return;
            completed = true;
            if (GodotObject.IsInstanceValid(chooser)) chooser.QueueFree();
        };
        chooser.PopupCentered(new Vector2I(900, 620));
    }

    /// <summary>The answer of the export dialog: the file is written when the deck is still the one the player asked to export.</summary>
    private void ExportChosenFile(int kind, string path, DeckBuilder asked)
    {
        if (!CanAcceptDeckFileCallback()) return;
        if (!ReferenceEquals(_builder, asked))
        {
            // Another deck was loaded meanwhile. Writing it under the name chosen for the first would be a file
            // the player did not ask for; writing nothing without a word would leave him looking for one.
            SetzeStatus(UiLocalization.Text("deck_export.changed"), true);
            return;
        }
        ExportFile(kind, path);
    }

    /// <summary>Writes the deck for another tool to the file the player chose. Never a file of the deck folder.</summary>
    private void ExportFile(int kind, string path)
    {
        int leftOut;
        string text;
        text = DeckExports.XMage(_source, _builder, out leftOut);
        try { File.WriteAllText(path, text); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            SetzeStatus(UiLocalization.Text("deck_export.failed", ex.GetType().Name), true);
            return;
        }
        var tool = kind == ExportYdk ? "YDK" : "XMage";
        var status = leftOut == 0 ? UiLocalization.Text("deck_export.saved", tool, Path.GetFileName(path))
            // XMage leaves out a card it cannot be told the set and number of, a .ydk one whose id is no card number.
            : UiLocalization.Text(kind == ExportYdk ? "deck_export.saved_left_out_ydk" : "deck_export.saved_left_out", tool, Path.GetFileName(path), leftOut);
        SetzeStatus(kind == ExportXMage ? status + FinishesUnmarked("XMage") : status, leftOut > 0);
    }

    /// <summary>
    /// What the status adds after a text for a tool without foil: how many foil or etched copies it names as ordinary
    /// ones, and that the text for the deck sites keeps them. Empty for a deck without such copies.
    /// </summary>
    private string FinishesUnmarked(string tool) =>
        DeckExports.CopiesWithAFinish(_builder) is var copies and > 0
            ? " " + UiLocalization.Text("deck_export.finishes_unmarked", tool, copies) : string.Empty;
}
