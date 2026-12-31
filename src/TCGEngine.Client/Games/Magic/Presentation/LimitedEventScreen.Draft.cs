// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>The draft table: the pack in front of the seat, the marks, the pick, the timer and the picks so far.</summary>
public partial class LimitedEventScreen
{
    private readonly List<GridContainer> _grids = new();
    private readonly List<DeckCardTile> _packTiles = new();
    private Button? _take;
    private Label? _timerLabel;
    private double _pickSecondsLeft = -1;

    /// <summary>The tiles of the pack shown; for checks.</summary>
    public IReadOnlyList<DeckCardTile> PackTiles => _packTiles;

    private CardDefinition Definition(LimitedCardView card) =>
        CardLookup?.Invoke(card) ?? LimitedCardFace.Plain(card);

    private GridContainer Grid(string name)
    {
        var grid = new GridContainer { Name = name, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        _grids.Add(grid);
        return grid;
    }

    private void ReflowGrids()
    {
        _grids.RemoveAll(grid => !IsInstanceValid(grid) || grid.IsQueuedForDeletion());
        foreach (var grid in _grids)
        {
            var width = grid.GetMeta("area_width", 0f).AsSingle();
            var area = width > 0 ? width : _eventWidth - 380;
            grid.Columns = Math.Max(1, (int)(area / 250));
        }
    }

    private DeckCardTile Tile(LimitedCardView card, string name)
    {
        var tile = new DeckCardTile { Name = name };
        tile.SetCard("magic", Definition(card));
        tile.TooltipText = UiLocalization.Text("limited.card.tooltip", card.Name, UiLocalization.Text(LimitedEventLabels.RarityKey(card.Rarity)),
            card.SetCode, card.CollectorNumber);
        tile.SetMeta("card_id", card.CardId);
        tile.SetMeta("rarity", card.Rarity);
        tile.Draw += () => tile.DrawRect(new Rect2(tile.Size.X - 4, 0, 4, tile.Size.Y), new Color(LimitedEventLabels.RarityColour(card.Rarity)));
        return tile;
    }

    private void BuildDraftArea(VBoxContainer area, LimitedEventView view, LimitedSeatPrivateView you)
    {
        _packTiles.Clear();
        var top = FrontendStyle.Row(14); area.AddChild(top);
        var heading = FrontendStyle.Column(2); heading.SizeFlagsHorizontal = SizeFlags.ExpandFill; top.AddChild(heading);
        var direction = view.PassDirection == "right" ? "limited.draft.round_right" : "limited.draft.round_left";
        // With a pack in front: "Pack 1 · Pick 2 · 14 cards" (the server's pick number, the cards left in this pack) and
        // the passing direction below it; while the seat waits, the round line as before.
        var status = LimitedEventLabels.PickStatus(view, you);
        var round = Plain(status is { } pick ? UiLocalization.Text(pick.Key, pick.Args) : UiLocalization.Text(direction, view.DraftRound),
            22, MatchStyle.Text);
        round.Name = "LimitedDraftRound";
        heading.AddChild(round);
        var passing = Plain(UiLocalization.Text(view.PassDirection == "right" ? "limited.draft.passing_right" : "limited.draft.passing_left"),
            15, MatchStyle.Muted);
        passing.Name = "LimitedDraftDirection"; passing.Visible = you.PickNumber > 0 && you.Pack.Count > 0;
        heading.AddChild(passing);
        var instruction = you.PicksRequired switch
        {
            <= 0 => UiLocalization.Text("limited.draft.waiting"),
            1 => UiLocalization.Text("limited.draft.pick_one"),
            var n => UiLocalization.Text("limited.draft.pick_many", n),
        };
        var hint = Plain(instruction, 16, you.PicksRequired > 0 ? FrontendStyle.Sage : MatchStyle.Muted); hint.Name = "LimitedDraftHint";
        heading.AddChild(hint);
        _timerLabel = Plain("", 20, FrontendStyle.Brass); _timerLabel.Name = "LimitedPickTimer";
        _timerLabel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        top.AddChild(_timerLabel);
        _pickSecondsLeft = you.PicksRequired > 0 ? you.PickSecondsLeft : -1;
        UpdateTimerLabel();
        _take = FrontendStyle.Action(TakeCaption(you.PicksRequired), true); _take.Name = "LimitedTakePick";
        _take.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _take.CustomMinimumSize = new Vector2(200, 46); _take.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _take.Pressed += TakePick;
        top.AddChild(_take);

        var scroll = FrontendStyle.Scroll("LimitedDraftScroll"); area.AddChild(scroll);
        var column = FrontendStyle.Column(12); column.SizeFlagsHorizontal = SizeFlags.ExpandFill; scroll.AddChild(column);
        _packFaces.Clear();
        if (ShowsFaces) BuildPackFaces(column, you);
        var pack = Grid("LimitedPack"); column.AddChild(pack); pack.Visible = !ShowsFaces;
        var index = 0;
        foreach (var card in ShowsFaces ? [] : LimitedEventLabels.Ordered(you.Pack))
        {
            var tile = Tile(card, "LimitedPackCard_" + index++);
            tile.Plus.Visible = false; tile.Minus.Visible = false;
            tile.SetPressedNoSignal(_picks.IsMarked(card.CardId));
            var id = card.CardId;
            tile.Pressed += () => { _picks.Toggle(id); SyncPackMarks(); };
            tile.Disabled = you.PicksRequired <= 0;
            pack.AddChild(tile);
            _packTiles.Add(tile);
        }
        if (you.Pack.Count == 0)
            column.AddChild(Plain(UiLocalization.Text("limited.draft.no_pack"), 16, MatchStyle.Muted, true));
        column.AddChild(FrontendStyle.Section(UiLocalization.Text("limited.draft.picks", you.Pool.Count)));
        if (ShowsFaces) BuildPickedFaces(column, you);
        var picks = Grid("LimitedPicks"); column.AddChild(picks); picks.Visible = !ShowsFaces;
        foreach (var group in ShowsFaces ? [] : LimitedEventLabels.Ordered(you.Pool).GroupBy(card => card.Name))
        {
            var tile = Tile(group.First(), "LimitedPickedCard");
            tile.Plus.Visible = false;
            tile.SetCount(group.Count(), 0, null, false, "");
            tile.ToggleMode = false;
            tile.FocusMode = FocusModeEnum.None;
            picks.AddChild(tile);
        }
        SyncPackMarks();
        ReflowGrids();
    }

    private static string TakeCaption(int required) =>
        UiLocalization.Text(required > 1 ? "limited.draft.take_many" : "limited.draft.take", required);

    private void SyncPackMarks()
    {
        foreach (var tile in _packTiles)
            if (IsInstanceValid(tile)) tile.SetPressedNoSignal(_picks.IsMarked(tile.GetMeta("card_id").AsString()));
        foreach (var face in _packFaces)
            if (IsInstanceValid(face)) face.SetPressedNoSignal(_picks.IsMarked(face.Card.CardId));
        if (_take is not null && IsInstanceValid(_take))
            _take.Disabled = !_picks.Complete || _pending is not null;
    }

    private void TakePick()
    {
        if (_picks.Command(_session.EventId, NewId()) is { } pick) Request(pick);
    }

    /// <summary>The seconds the server gave for this pick, counted down here; at zero the server picks for the seat.</summary>
    private void TickPickTimer(double delta)
    {
        if (_pickSecondsLeft < 0) return;
        _pickSecondsLeft = Math.Max(0, _pickSecondsLeft - delta);
        UpdateTimerLabel();
    }

    private void UpdateTimerLabel()
    {
        if (_timerLabel is null || !IsInstanceValid(_timerLabel)) return;
        _timerLabel.Visible = _pickSecondsLeft >= 0;
        if (_pickSecondsLeft >= 0)
        {
            var seconds = (int)Math.Ceiling(_pickSecondsLeft);
            _timerLabel.Text = UiLocalization.Text("limited.draft.timer", seconds);
            _timerLabel.AddThemeColorOverride("font_color", seconds <= 10 ? MatchStyle.Danger : FrontendStyle.Brass);
        }
    }

    /// <summary>Marks a pack card as a click does; for checks.</summary>
    public bool MarkPackCardForCheck(int index)
    {
        if (index < 0 || index >= _packTiles.Count) return false;
        _packTiles[index].EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }
}
