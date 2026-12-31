// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

/// <summary>The entry menu when the application is the TCGE MTG edition: one game, every way into it.</summary>
/// <remarks>The controls keep the names, events and guards of the shared menu; only what they show is this edition's.</remarks>
public partial class LoginScreen
{
    /// <summary>Asks for the card pictures of the decks the game brings (App.MtgEdition).</summary>
    public event Action? CardPicturesRequested;

    /// <summary>True once the Commander tile asked for the quick match: the dialog then opens on Commander (read once).</summary>
    internal static bool CommanderFirst { get; set; }

    private void BuildMtgMenu()
    {
        _menu = FrontendStyle.Column(12); _menu.MouseFilter = MouseFilterEnum.Ignore; AddChild(_menu);
        _menu.AddChild(NamePlate("TCGE MTG", 96));
        _menu.AddChild(EditionFiller());
        // The shared code disables these entries together with the others; this edition does not show them.
        _quickVCard = new Button { Name = "QuickVCardMatch", Visible = false }; _menu.AddChild(_quickVCard);
        _quickMagic = EditionTile("QuickMagicMatch", "mtg/tile-quick", "quick_magic.title", "frontend.menu.magic_help", 34, 150);
        _quickMagic.TooltipText = "quick_magic.help"; _menu.AddChild(_quickMagic);
        _quickMagic.Pressed += () => { if (Ready(_quickMagic)) { CommanderFirst = false; QuickMagicRequested?.Invoke(); } };
        var ways = FrontendStyle.Row(12); _menu.AddChild(ways);
        var commander = EditionTile("QuickCommanderMatch", "mtg/tile-commander", "mtg.menu.commander", "", 21, 108);
        commander.TooltipText = "mtg.menu.commander_help";
        ways.AddChild(commander);
        commander.Pressed += () => { if (Ready(commander)) { CommanderFirst = true; QuickMagicRequested?.Invoke(); } };
        _host = EditionTile("StartLocalServer", "mtg/tile-host", "frontend.menu.host", "", 21, 108); ways.AddChild(_host);
        _host.TooltipText = "frontend.menu.host_help";
        _host.Pressed += () => HostRequested?.Invoke();
        _openOnline = EditionTile("OpenOnline", "mtg/tile-online", "frontend.menu.online", "", 21, 108);
        _openOnline.TooltipText = "frontend.menu.online_help_own";
        _openOnline.ToggleMode = true; ways.AddChild(_openOnline);
        _openOnline.Pressed += () => { if (_online.Visible) CloseOnline(); else OpenOnline(); };
        var own = FrontendStyle.Row(12); _menu.AddChild(own);
        var workshop = EditionTile("OpenDeckWorkshop", "mtg/tile-decks", "frontend.menu.decks", "", 16, 84);
        workshop.TooltipText = "frontend.menu.decks_help"; own.AddChild(workshop);
        workshop.Pressed += () => DeckBuilderRequested?.Invoke();
        _lesson = EditionTile("OpenLesson", "mtg/tile-lessons", "frontend.menu.learn", "", 16, 84);
        _lesson.TooltipText = "frontend.menu.learn_help"; own.AddChild(_lesson);
        _lesson.Pressed += () => LessonRequested?.Invoke();
        var replays = EditionTile("OpenReplays", "mtg/tile-replays", "frontend.menu.replays", "", 16, 84);
        replays.TooltipText = "frontend.menu.replays_help"; own.AddChild(replays);
        replays.Pressed += () => { if (Ready(replays)) ReplaysRequested?.Invoke(); };
        var pictures = EditionTile("OpenCardPictures", "mtg/tile-cards", "mtg.menu.cards", "", 16, 84);
        pictures.TooltipText = "mtg.menu.cards_help"; own.AddChild(pictures);
        pictures.Pressed += () => { if (Ready(pictures)) CardPicturesRequested?.Invoke(); };
        _menu.AddChild(EditionFiller());
        AddEditionSettings(200);
    }

    /// <summary>The edition's name plate, a finished picture in its art folder; the plain name when the file is missing.</summary>
    private static Control NamePlate(string name, int height)
    {
        var path = UiLook.Edition is { } edition ? edition.ArtFolder + "name-plate.png" : "";
        if (path.Length > 0 && ResourceLoader.Exists(path))
            return new TextureRect
            {
                Name = "NamePlate", Texture = GD.Load<Texture2D>(path), CustomMinimumSize = new Vector2(0, height),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspect,
                MouseFilter = MouseFilterEnum.Ignore, AccessibilityName = name,
            };
        var plain = FrontendStyle.Heading(name, 50, true); plain.Name = "NamePlate";
        plain.AutoTranslateMode = AutoTranslateModeEnum.Disabled; return plain;
    }

    private void AddEditionSettings(int width)
    {
        var settings = FrontendStyle.Row(12); _menu.AddChild(settings);
        var language = Localization.UiLocalization.LanguageChoice();
        FrontendStyle.StyleField(language);
        language.CustomMinimumSize = new Vector2(width, 42); language.TooltipText = "settings.language";
        settings.AddChild(language);
        settings.AddChild(DonateButton());
        settings.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        var quit = FrontendStyle.Action("frontend.menu.quit"); quit.Name = "QuitClient";
        FrontendStyle.StyleQuiet(quit); UiActionGlyphs.Apply(quit, UiActionGlyph.Quit); settings.AddChild(quit);
        quit.Pressed += () => { if (IsInsideTree() && !IsQueuedForDeletion() && quit.IsVisibleInTree()) QuitRequested?.Invoke(); };
    }

    private static Control EditionFiller() => new() { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };

    private static MenuTile EditionTile(string name, string picture, string title, string detail, int size, int height) =>
        new(name, picture, title, detail, size) { CustomMinimumSize = new Vector2(0, height) };
}
