// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

public partial class DeckBuilderScreen
{
    private Button? _exampleButton;
    private PopupMenu? _exampleMenu;
    private DeckBuilder? _exampleDraft;
    private IDeckSource? _exampleSource;

    private bool CanLoadExample() => _source is MagicDeckSource
        && (_source.FormatName == MagicFormat.Constructed.Name || _source.FormatName == MagicFormat.Commander.Name)
        && ArtworkGameId is null or "magic" && CanAcceptDeckFileCallback()
        && _closeConfirmation is null && _loadConfirmation is null;

    private Control BuildExampleDeckButton()
    {
        var button = MatchStyle.Button("deck_examples.open"); button.Name = "DeckLoadExample";
        button.TooltipText = "deck_examples.help"; _exampleButton = button;
        var menu = new PopupMenu { Name = "LocalMagicExamples" }; button.AddChild(menu); _exampleMenu = menu;
        PopulateExampleMenu(menu);
        button.Pressed += () =>
        {
            if (!CanLoadExample()) return;
            _exampleDraft = _builder; _exampleSource = _source;
            menu.PopupCentered(new Vector2I(380, 0));
        };
        menu.IdPressed += LoadExampleDeck;
        RefreshExampleAvailability(); return button;
    }

    private void PopulateExampleMenu(PopupMenu menu)
    {
        menu.Clear();
        if (_source is not MagicDeckSource) return;
        if (_source.FormatName != MagicFormat.Commander.Name && _source.FormatName != MagicFormat.Constructed.Name) return;
        foreach (var example in BundledMagicExampleDecks.For(_source.FormatName == MagicFormat.Commander.Name))
            menu.AddItem(example.Label, example.Id);
    }

    private void RefreshExampleAvailability()
    {
        if (_exampleButton is null) return;
        _exampleButton.Visible = _source is MagicDeckSource && ArtworkGameId is null or "magic";
        _exampleButton.Disabled = !CanLoadExample();
        if (_exampleMenu is not null && (!CanLoadExample() || !ReferenceEquals(_exampleSource, _source)
            || !ReferenceEquals(_exampleDraft, _builder)))
        { _exampleMenu.Hide(); _exampleDraft = null; _exampleSource = null; PopulateExampleMenu(_exampleMenu); }
    }

    private void LoadExampleDeck(long id)
    {
        var current = _exampleMenu?.Visible == true && ReferenceEquals(_exampleDraft, _builder)
            && ReferenceEquals(_exampleSource, _source);
        _exampleMenu?.Hide();
        _exampleDraft = null; _exampleSource = null;
        if (!current || !CanLoadExample() || id is < 0 or > 6
            || !BundledMagicExampleDecks.IsForFormat((int)id, _source.FormatName)) return;
        string text;
        try { text = BundledMagicExampleDecks.Read((int)id); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException)
        { SetzeStatus(UiLocalization.Text("deck_examples.invalid"), true); return; }
        // An explicit local example wins over an earlier background file request; no save or upload occurs.
        _deckFileLoad?.Cancel();
        LoadDeckCandidate(text, "", markAsSaved: false, draftStatusKey: "deck_examples.loaded", invalidStatusKey: "deck_examples.invalid");
    }
}
