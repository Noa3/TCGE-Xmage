// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Planechase in a match (CR 901): a plaque for the face-up plane or phenomenon, the planar-deck counts, and in
/// table mode the planar-die button.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read, never decided.</b> The plaque shows what the received view holds: a revealed planar card in its
/// owner's command zone (<see cref="PlanechasePresentation"/>) and the public counts of the hidden planar decks.
/// The die button sends the one received roll offer unchanged, exactly as its row in the side list would.
/// </para>
/// <para>
/// <b>Where.</b> A plane is printed sideways, so the plaque is a landscape card. In a duel it sits in the left
/// column between the two seat crests; on a shared table, where that column is free of crests, it sits in the
/// bottom-left corner beside the hand. Neither covers the battlefield. Card name, type line and printed text
/// stay English like every card text on the table; a click or Enter opens the large card display.
/// </para>
/// <para>
/// <b>The die.</b> In table mode the roll offer moves from the side list onto the plaque, because the list
/// there holds only what no card speaks for and the plane now does. The classic list keeps it as a row.
/// </para>
/// </remarks>
public partial class MatchScreen
{
    private const float PlaqueWidth = 340;
    private PanelContainer _planePlaque = null!;
    private VBoxContainer _planeEntries = null!;
    private Label _planeDecks = null!;
    private Button _planeRoll = null!;
    private LegalAction? _planeRollOffer;
    private PlayerView? _planePlaqueView;
    private readonly List<(Button Name, Label Eyebrow, FaceUpPlane Plane)> _planeButtons = new();

    /// <summary>The roll offer the plaque's button would send now, or null when it shows none.</summary>
    internal LegalAction? PlanechaseRollOffer => _planeRoll is { } roll && IsInstanceValid(roll) && roll.Visible ? _planeRollOffer : null;

    private void InitializePlanechase()
    {
        _planePlaque = new PanelContainer { Name = "PlanechasePlaque", Visible = false, MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(PlaqueWidth, 0) };
        MatchStyle.AddCard(_planePlaque, MatchStyle.Gold, 14, 12);
        AddChild(_planePlaque);
        // Above the table and the seat crests, below the hand, the reading preview and the side rail.
        MoveChild(_planePlaque, GetNode<Control>("Seats").GetIndex() + 1);
        var column = new VBoxContainer { Name = "Content", MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 6);
        _planePlaque.AddChild(column);
        _planeEntries = new VBoxContainer { Name = "Planes", MouseFilter = MouseFilterEnum.Ignore };
        _planeEntries.AddThemeConstantOverride("separation", 10);
        column.AddChild(_planeEntries);
        _planeDecks = MatchStyle.Label("", 13, MatchStyle.Muted);
        _planeDecks.Name = "PlanechaseDecks"; _planeDecks.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _planeDecks.AutoTranslateMode = AutoTranslateModeEnum.Disabled; // holds players' names
        column.AddChild(_planeDecks);
        _planeRoll = MatchStyle.Button("", true);
        _planeRoll.Name = "PlanechaseRoll"; _planeRoll.Visible = false;
        _planeRoll.AutoTranslateMode = AutoTranslateModeEnum.Disabled; // already worded by ActionButtonLabel
        _planeRoll.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _planeRoll.Pressed += PressPlanechaseRoll;
        column.AddChild(_planeRoll);
        Resized += LayoutPlanechasePlaque;
        _planePlaque.MinimumSizeChanged += () => Callable.From(LayoutPlanechasePlaque).CallDeferred();
    }

    /// <summary>Whether the plaque's die button stands for this offer, so the table's side list leaves it out.</summary>
    private bool PlaqueOwnsRoll(PlayerView view, LegalAction offer) =>
        _tableMode && PlanechasePresentation.IsRoll(offer) && ReferenceEquals(PlanechasePresentation.RollOffer(view), offer)
        && PlanechasePresentation.FaceUpPlanes(view).Count > 0;

    /// <summary>Brings the plaque in line with the current view, the mode and the sending state.</summary>
    private void RefreshPlanechasePlaque()
    {
        if (_planePlaque is null || !IsInstanceValid(_planePlaque)) return;
        var view = _view;
        var planes = view is null ? Array.Empty<FaceUpPlane>() : PlanechasePresentation.FaceUpPlanes(view);
        var decks = view is null ? Array.Empty<PlanarDeckCount>() : PlanechasePresentation.PlanarDecks(view);
        _planePlaque.Visible = planes.Count > 0 || decks.Count > 0;
        if (!ReferenceEquals(_planePlaqueView, view) || _planeButtons.Count != planes.Count)
        {
            _planePlaqueView = view;
            // Entries are rebuilt only for a new view; a rebuild on every BuildActions would take the keyboard focus.
            var focused = _planeButtons.FirstOrDefault(entry => IsInstanceValid(entry.Name) && entry.Name.HasFocus()).Plane?.Id;
            foreach (var child in _planeEntries.GetChildren()) { _planeEntries.RemoveChild(child); child.QueueFree(); }
            _planeButtons.Clear();
            foreach (var plane in planes) AddPlaneEntry(plane);
            if (focused is { } id && _planeButtons.FirstOrDefault(entry => entry.Plane.Id == id).Name is { } again) again.GrabFocus();
        }
        _planeRollOffer = view is null || !_tableMode || planes.Count == 0 ? null : PlanechasePresentation.RollOffer(view);
        _planeRoll.Visible = _planeRollOffer is not null;
        _planeRoll.Disabled = _sending || GameplayBlocked;
        RefreshPlanechaseLanguage();
        LayoutPlanechasePlaque();
    }

    private void AddPlaneEntry(FaceUpPlane plane)
    {
        var entry = new VBoxContainer { Name = "PlanechaseEntry" + plane.Id.Value, MouseFilter = MouseFilterEnum.Ignore };
        entry.AddThemeConstantOverride("separation", 2);
        _planeEntries.AddChild(entry);
        var eyebrow = MatchStyle.Label("", 12, FrontendStyle.Brass);
        eyebrow.AutoTranslateMode = AutoTranslateModeEnum.Disabled; // holds the owner's name
        entry.AddChild(eyebrow);
        var name = new Button
        {
            Name = "PlanechasePlane" + plane.Id.Value, Text = plane.Name, Flat = true, Alignment = HorizontalAlignment.Left,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled, FocusMode = FocusModeEnum.All,
            MouseDefaultCursorShape = CursorShape.PointingHand, ClipText = true,
        };
        name.AddThemeFontSizeOverride("font_size", 21);
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
            name.AddThemeColorOverride(state, MatchStyle.Gold);
        using (var ring = MatchStyle.Box(Colors.Transparent, MatchStyle.Mint, 2))
        {
            ring.DrawCenter = false;
            name.AddThemeStyleboxOverride("focus", ring);
        }
        using (var plain = MatchStyle.Box(Colors.Transparent, Colors.Transparent, 2)) name.AddThemeStyleboxOverride("normal", plain);
        using (var hover = MatchStyle.Box(new Color(MatchStyle.Gold, .12f), Colors.Transparent, 2))
        {
            name.AddThemeStyleboxOverride("hover", hover); name.AddThemeStyleboxOverride("pressed", hover);
        }
        name.Pressed += () => OpenPlane(name, plane.Id);
        entry.AddChild(name);
        var type = MatchStyle.Label(plane.TypeLine, 13, MatchStyle.Muted);
        type.Name = "PlanechaseType" + plane.Id.Value; type.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        entry.AddChild(type);
        var text = MatchStyle.Label(plane.Text, 14, MatchStyle.Text);
        text.Name = "PlanechaseText" + plane.Id.Value; text.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart; text.CustomMinimumSize = new Vector2(PlaqueWidth - 28, 0);
        entry.AddChild(text);
        // A click anywhere on the plane opens it, not only on its name.
        entry.MouseFilter = MouseFilterEnum.Pass;
        entry.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) OpenPlane(name, plane.Id);
        };
        _planeButtons.Add((name, eyebrow, plane));
    }

    /// <summary>Opens the large card display for a plane the current view still shows face up.</summary>
    private void OpenPlane(Button source, CardInstanceId id)
    {
        if (!IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion() || !IsVisibleInTree() || AltZoomActive
            || _view is not { } view || !IsInstanceValid(source) || !source.IsVisibleInTree()) return;
        var plane = PlanechasePresentation.FaceUpPlanes(view).FirstOrDefault(candidate => candidate.Id == id);
        if (plane is null) { Preview(null); return; }
        var shown = view.AllKnownCards.Where(card => card.Id == id).Take(2).ToArray();
        // The server's card when it sent one; otherwise the printed card, which is all a plane is.
        Preview(shown is [{ } card] && card.Name == plane.Name ? card
            : new CardView(id, plane.Name, plane.Text, plane.TypeLine.Split(" — ", 2)[0].Split(' '),
                Array.Empty<string>(), Array.Empty<(string, int)>(), 0, 0, 0, false, null, Array.Empty<CardInstanceId>())
                { Controller = plane.Owner, PrintedManaCost = "" }); // a plane is printed without a mana cost
        PlacePreviewBesidePlaque();
    }

    /// <summary>The reading preview opens beside the plaque, so the plane it explains stays in view.</summary>
    private void PlacePreviewBesidePlaque()
    {
        if (!_previewPanel.Visible || !_planePlaque.Visible) return;
        var size = _previewPanel.Size;
        var x = _planePlaque.Position.X + _planePlaque.Size.X + 12;
        var y = Math.Clamp(_planePlaque.Position.Y, 8, Math.Max(8, Size.Y - size.Y - 8));
        _previewPanel.Position = new Vector2(Math.Min(x, Math.Max(0, Size.X - size.X)), y);
    }

    private void PressPlanechaseRoll()
    {
        if (_planeRollOffer is not { } offer || AltZoomActive || !CanUseActionButton(_planeRoll, offer)) return;
        Submit(offer);
    }

    private void RefreshPlanechaseLanguage()
    {
        if (_planePlaque is null || !IsInstanceValid(_planePlaque) || _view is not { } view) return;
        foreach (var (name, eyebrow, plane) in _planeButtons)
        {
            if (!IsInstanceValid(name) || !IsInstanceValid(eyebrow)) continue;
            var owner = view.Players.FirstOrDefault(player => player.Id == plane.Owner)?.DisplayName
                ?? UiLocalization.Text("match.stack.player", plane.Owner.Value + 1);
            eyebrow.Text = UiLocalization.Text(plane.IsPhenomenon ? "match.planechase.current_phenomenon" : "match.planechase.current_plane", owner);
            name.TooltipText = UiLocalization.Text("match.planechase.open_hint", plane.Name, owner);
        }
        var decks = PlanechasePresentation.PlanarDecks(view);
        _planeDecks.Visible = decks.Count > 0;
        _planeDecks.Text = decks.Count == 0 ? "" : UiLocalization.Text("match.planechase.decks",
            string.Join("  ·  ", decks.Select(deck => UiLocalization.Text("match.planechase.deck_entry", deck.DisplayName, deck.Count))));
        if (_planeRollOffer is { } offer && _view.LegalActions.Any(current => ReferenceEquals(current, offer)))
        {
            var label = ActionButtonLabel(offer);
            var symbol = ActionSelection.Symbol(offer.Action) + "  ";
            _planeRoll.Text = label.StartsWith(symbol, StringComparison.Ordinal) ? label[symbol.Length..] : label;
            _planeRoll.TooltipText = UiLocalization.Text("match.action.direct_hint", _planeRoll.Text);
        }
        RefreshPlanarLastRoll();
    }

    private void LayoutPlanechasePlaque()
    {
        if (_planePlaque is null || !IsInstanceValid(_planePlaque) || !_planePlaque.Visible || Size.X <= 0) return;
        var minimum = _planePlaque.GetCombinedMinimumSize();
        var size = new Vector2(Math.Max(PlaqueWidth, minimum.X), minimum.Y);
        var shared = _view is not null && TableLayout.IsShared(_view);
        float y;
        if (!shared)
        {
            // Between the two seat crests of a duel; when they leave too little room, below the upper one.
            var top = GetNode<Control>("Opponent") is { Visible: true } opponent ? opponent.GetRect().End.Y + 12 : 80;
            var bottom = GetNode<Control>("Player") is { Visible: true } player ? player.GetRect().Position.Y - 12 : Size.Y - 24;
            y = bottom - top >= size.Y ? top + (bottom - top - size.Y) / 2 : top;
        }
        else y = Size.Y - size.Y - 24;
        _planePlaque.Size = size;
        _planePlaque.Position = new Vector2(24, Math.Max(8, Math.Min(y, Size.Y - size.Y - 8)));
        ReserveHandBesidePlaques();
    }

    /// <summary>How many card bodies on the table the plaque covers on screen (rendered geometry only).</summary>
    internal int PlaqueCoveredCards()
    {
        if (_planePlaque is null || !_planePlaque.IsVisibleInTree()) return 0;
        var area = PlaySurfaceRect();
        var rect = _planePlaque.GetRect();
        Span<Vector3> corners = stackalloc Vector3[4];
        Span<Vector2> quad = stackalloc Vector2[4];
        var covered = 0;
        foreach (var actor in _cards.Values)
        {
            if (!actor.IsVisibleInTree()) continue;
            actor.CopyHitCorners(corners);
            for (var i = 0; i < corners.Length; i++) quad[i] = area.Position + _camera.UnprojectPosition(actor.ToGlobal(corners[i]));
            if (ZoneBadgeGeometry.Intersects(quad, rect)) covered++;
        }
        return covered;
    }
}
