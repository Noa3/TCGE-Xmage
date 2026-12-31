// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Deck building from the pool: every name of the pool as a tile with its copies in the deck, the deck on the right
/// with the basic lands, and the submission. The module validates the deck; the screen counts and sends.
/// </summary>
public partial class LimitedEventScreen
{
    private readonly List<DeckCardTile> _poolTiles = new();
    private Label? _deckCount;
    private Button? _submit;
    private VBoxContainer? _deckList;

    /// <summary>The pool tiles shown while building; for checks and tours.</summary>
    public IReadOnlyList<DeckCardTile> PoolTiles => _poolTiles;

    /// <summary>The deck being built; for checks and tours.</summary>
    public LimitedDeckDraft DeckDraft => _deck;

    private void BuildDeckArea(VBoxContainer area, LimitedEventView view, LimitedSeatPrivateView you)
    {
        _poolTiles.Clear();
        var row = FrontendStyle.Row(16); row.SizeFlagsVertical = SizeFlags.ExpandFill; area.AddChild(row);

        // The pool: what can go in.
        var poolColumn = FrontendStyle.Column(8); poolColumn.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(poolColumn);
        poolColumn.AddChild(Plain(UiLocalization.Text("limited.deck.pool", you.Pool.Count), 20, MatchStyle.Text));
        poolColumn.AddChild(Plain(UiLocalization.Text(ShowsFaces ? "limited.deck.pool_help_faces" : "limited.deck.pool_help"), 14, MatchStyle.Muted, true));
        var scroll = FrontendStyle.Scroll("LimitedPoolScroll"); poolColumn.AddChild(scroll);
        var grid = Grid("LimitedPoolGrid"); scroll.AddChild(grid);
        grid.SetMeta("area_width", Math.Max(300f, _eventWidth - 380 - 360));
        var index = 0;
        if (ShowsFaces) { grid.Visible = false; BuildPoolFaces(scroll); }
        foreach (var group in ShowsFaces ? [] : _deck.Groups())
        {
            var tile = Tile(group.Card, "LimitedPoolCard_" + index++);
            var name = group.Card.Name;
            tile.ToggleMode = false;
            tile.AddRequested += _ => { if (_deck.AddCopy(name)) RefreshDeck(); };
            tile.RemoveRequested += _ => { if (_deck.RemoveCopy(name)) RefreshDeck(); };
            tile.Pressed += () => { if (_deck.AddCopy(name)) RefreshDeck(); };
            tile.SetMeta("card_name", name);
            grid.AddChild(tile);
            _poolTiles.Add(tile);
        }

        // The deck: what is in, the basics, the count and the submission.
        var deckPanel = FrontendStyle.Surface(14, featured: true); deckPanel.Name = "LimitedDeckPanel";
        deckPanel.CustomMinimumSize = new Vector2(340, 0); row.AddChild(deckPanel);
        var deckColumn = FrontendStyle.Column(8); deckPanel.AddChild(deckColumn);
        deckColumn.AddChild(FrontendStyle.Heading(UiLocalization.Text("limited.deck.title"), 22));
        _deckCount = Plain("", 16, FrontendStyle.Brass); _deckCount.Name = "LimitedDeckCount"; deckColumn.AddChild(_deckCount);
        var deckScroll = FrontendStyle.Scroll("LimitedDeckScroll"); deckColumn.AddChild(deckScroll);
        // The bar lies over the list's right edge; the step buttons keep clear of it.
        var deckInset = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; deckInset.AddThemeConstantOverride("margin_right", 14); deckScroll.AddChild(deckInset);
        _deckList = FrontendStyle.Column(4); _deckList.SizeFlagsHorizontal = SizeFlags.ExpandFill; deckInset.AddChild(_deckList);
        deckColumn.AddChild(FrontendStyle.Section(UiLocalization.Text("limited.deck.basics")));
        var basics = new GridContainer { Columns = 1, Name = "LimitedBasics" }; deckColumn.AddChild(basics);
        foreach (var land in LimitedDeckDraft.BasicLandNames)
        {
            var line = FrontendStyle.Row(6); line.Name = "LimitedBasic_" + land; basics.AddChild(line);
            var label = Plain(UiLocalization.Text("limited.basic." + land.ToLowerInvariant()), 15, MatchStyle.Text);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill; line.AddChild(label);
            var minus = DeckCardTile.StepButton("−", 30); minus.Name = "Minus";
            var count = Plain(_deck.Basics[land].ToString(System.Globalization.CultureInfo.InvariantCulture), 16, FrontendStyle.Brass);
            count.Name = "Count"; count.CustomMinimumSize = new Vector2(34, 0); count.HorizontalAlignment = HorizontalAlignment.Center;
            var plus = DeckCardTile.StepButton("+", 30); plus.Name = "Plus";
            minus.Pressed += () => { if (_deck.Step(land, -1)) RefreshDeck(); };
            plus.Pressed += () => { if (_deck.Step(land, 1)) RefreshDeck(); };
            line.AddChild(minus); line.AddChild(count); line.AddChild(plus);
        }
        var status = Plain(UiLocalization.Text(you.MainDeck is null ? "limited.deck.not_submitted"
            : view.Seats.All(seat => seat.DeckSubmitted) ? "limited.deck.all_in" : "limited.deck.accepted"), 14,
            you.MainDeck is null ? MatchStyle.Muted : MatchStyle.Mint, true);
        status.Name = "LimitedDeckStatus"; deckColumn.AddChild(status);
        _submit = FrontendStyle.Action("limited.deck.submit", true); _submit.Name = "LimitedSubmitDeck";
        UiActionGlyphs.Apply(_submit, UiActionGlyph.Upload);
        _submit.Pressed += () => { if (_pending is null) Request(_deck.Command(_session.EventId, NewId())); };
        deckColumn.AddChild(_submit);
        RefreshDeck();
        ReflowGrids();
    }

    /// <summary>Counts and lists the deck after an edit; tiles keep their place and focus.</summary>
    private void RefreshDeck()
    {
        foreach (var tile in _poolTiles)
        {
            if (!IsInstanceValid(tile)) continue;
            var name = tile.GetMeta("card_name").AsString();
            var available = _deck.CopiesAvailable(name);
            var inMain = _deck.CopiesInMain(name);
            tile.SetCount(inMain, inMain, available, false, UiLocalization.Text("limited.deck.teammate"));
            tile.Plus.Disabled = inMain >= available;
            tile.Disabled = available == 0;
        }
        RefreshPoolFaces();
        foreach (var line in _basicLines())
        {
            var land = line.Name.ToString()["LimitedBasic_".Length..];
            line.GetNode<Label>("Count").Text = _deck.Basics[land].ToString(System.Globalization.CultureInfo.InvariantCulture);
            line.GetNode<Button>("Minus").Disabled = _deck.Basics[land] == 0;
        }
        if (_deckCount is not null && IsInstanceValid(_deckCount))
        {
            _deckCount.Text = UiLocalization.Text("limited.deck.count", _deck.Count, _deck.MinimumDeckSize, _deck.Main.Count, _deck.BasicCount);
            _deckCount.AddThemeColorOverride("font_color", _deck.ReachesMinimum ? MatchStyle.Mint : FrontendStyle.Brass);
        }
        if (_deckList is not null && IsInstanceValid(_deckList))
        {
            Clear(_deckList);
            var main = _deck.Groups().Where(group => group.InMain > 0).ToArray();
            if (main.Length == 0)
                _deckList.AddChild(Plain(UiLocalization.Text("limited.deck.empty"), 14, MatchStyle.Muted, true));
            foreach (var group in main)
            {
                var line = FrontendStyle.Row(6); line.Name = "LimitedDeckLine";
                var label = Plain(UiLocalization.Text("limited.deck.line", group.InMain, group.Card.Name), 14, MatchStyle.Text);
                label.SizeFlagsHorizontal = SizeFlags.ExpandFill; label.ClipText = true; label.TooltipText = group.Card.Name;
                label.MouseFilter = MouseFilterEnum.Pass;
                line.AddChild(label);
                var minus = DeckCardTile.StepButton("−", 24); minus.Name = "Minus";
                var name = group.Card.Name;
                minus.Pressed += () => { if (_deck.RemoveCopy(name)) RefreshDeck(); };
                line.AddChild(minus);
                _deckList.AddChild(line);
            }
        }
        if (_submit is not null && IsInstanceValid(_submit))
        {
            _submit.Text = UiLocalization.Text(_session.You?.MainDeck is null ? "limited.deck.submit" : "limited.deck.resubmit");
            _submit.Disabled = _pending is not null || _deck.Count == 0;
        }
    }

    private IEnumerable<HBoxContainer> _basicLines() =>
        FindChild("LimitedBasics", true, false) is GridContainer grid ? grid.GetChildren().OfType<HBoxContainer>() : Array.Empty<HBoxContainer>();
}
