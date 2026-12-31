// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The entry menu when the application is TCGE Xmage: the way to an XMage server, the deck workshop and the replays.
/// It hosts no match of its own (no quick match, no lessons, no own server): the XMage server decides every game.
/// </summary>
public partial class LoginScreen
{
    /// <summary>The player asked for the window about the card pictures at the table.</summary>
    public event Action? TablePicturesRequested;

    private void BuildXmageMenu()
    {
        _menu = FrontendStyle.Column(12); _menu.MouseFilter = MouseFilterEnum.Ignore; AddChild(_menu);
        _menu.AddChild(NamePlate("TCGE Xmage", 104));
        _menu.AddChild(EditionFiller());
        // The shared code disables these entries together with the others; this edition does not offer them.
        _quickVCard = new Button { Name = "QuickVCardMatch", Visible = false }; _menu.AddChild(_quickVCard);
        _lesson = new Button { Name = "OpenLesson", Visible = false }; _menu.AddChild(_lesson);
        _host = new Button { Name = "StartLocalServer", Visible = false }; _menu.AddChild(_host);
        _openOnline = EditionTile("OpenOnline", "xmage/tile-online", "xmage.menu.connect", "xmage.menu.connect_help", 34, 170);
        _openOnline.ToggleMode = true; _menu.AddChild(_openOnline);
        _openOnline.Pressed += () => { if (_online.Visible) CloseOnline(); else OpenOnline(); };
        var own = FrontendStyle.Row(12); _menu.AddChild(own);
        var workshop = EditionTile("OpenDeckWorkshop", "xmage/tile-decks", "frontend.menu.decks", "", 22, 110);
        workshop.TooltipText = "frontend.menu.decks_help"; own.AddChild(workshop);
        workshop.Pressed += () => DeckBuilderRequested?.Invoke();
        var replays = EditionTile("OpenReplays", "xmage/tile-replays", "frontend.menu.replays", "", 22, 110);
        replays.TooltipText = "frontend.menu.replays_help"; own.AddChild(replays);
        replays.Pressed += () => { if (Ready(replays)) ReplaysRequested?.Invoke(); };
        _menu.AddChild(EditionFiller());

        // Two short rows: one row of all of them is wider than the menu and would pull the pictures above along with it.
        var settings = FrontendStyle.Row(12); _menu.AddChild(settings);
        var language = Localization.UiLocalization.LanguageChoice();
        FrontendStyle.StyleField(language);
        language.CustomMinimumSize = new Vector2(200, 42); language.TooltipText = "settings.language";
        settings.AddChild(language);
        var options = QuietEntry("OpenOptions", "frontend.menu.options", UiActionGlyph.Menu); settings.AddChild(options);
        options.TooltipText = "xmage.menu.options_help";
        options.Pressed += () => { if (Ready(options)) OptionsRequested?.Invoke(); };
        var pictures = QuietEntry("OpenTablePictures", "pictures.ask.title", UiActionGlyph.Artwork); settings.AddChild(pictures);
        pictures.TooltipText = "xmage.pictures.heading";
        pictures.Pressed += () => { if (Ready(pictures)) TablePicturesRequested?.Invoke(); };
        settings = FrontendStyle.Row(12); _menu.AddChild(settings);
        var donate = DonateButton(); FrontendStyle.OnPicture(donate); settings.AddChild(donate);
        settings.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        // Which release this is: a report about a fault needs it.
        var release = ProjectSettings.GetSetting("application/config/version", "").AsString();
        if (release.Length > 0 && Updates.AppUpdates.Service is { } updates)
        {
            var version = new UpdateButton(updates); settings.AddChild(version);
            version.Pressed += () => { if (Ready(version)) UpdatesRequested?.Invoke(); };
        }
        else if (release.Length > 0)
        {
            var version = FrontendStyle.Text(release, 14, MatchStyle.Muted); version.Name = "Version";
            version.AutoTranslateMode = AutoTranslateModeEnum.Disabled; version.VerticalAlignment = VerticalAlignment.Center;
            FrontendStyle.OnPicture(version, framed: false);
            settings.AddChild(version);
        }
        var quit = QuietEntry("QuitClient", "frontend.menu.quit", UiActionGlyph.Quit); settings.AddChild(quit);
        quit.Pressed += () => { if (IsInsideTree() && !IsQueuedForDeletion() && quit.IsVisibleInTree()) QuitRequested?.Invoke(); };
    }

    private static Button QuietEntry(string name, string text, UiActionGlyph glyph)
    {
        var button = FrontendStyle.Action(text); button.Name = name;
        FrontendStyle.StyleQuiet(button); FrontendStyle.OnPicture(button); UiActionGlyphs.Apply(button, glyph);
        return button;
    }
}
