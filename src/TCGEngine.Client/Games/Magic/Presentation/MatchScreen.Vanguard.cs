// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Vanguard in a match (CR 902): a plaque for the avatars, the face-up vanguard cards in their owners' command zones,
/// and readable rows for an avatar's activations.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read, never decided.</b> The plaque shows the revealed vanguard cards the received view holds
/// (<see cref="VanguardPresentation.FaceUpAvatars"/>): whose avatar it is, its English name, its printed hand and life
/// modifiers and its printed text. A click or Enter on a name opens the large card display. An avatar has no body on the
/// table, so its activations stay rows of the side list in both modes; each row names the avatar it comes from.
/// </para>
/// <para>
/// <b>Where.</b> The left column, like the Planechase plaque: in a duel between the two seat crests, on a shared table in
/// the bottom-left corner beside the hand. Where the full plaque does not fit, the printed texts fold away (the name still
/// opens the whole card); where even that does not fit between the crests (a duel that also shows the Planechase plaque),
/// the plaque moves to the bottom edge beside the lower crest. It never covers a seat crest or a card body.
/// </para>
/// </remarks>
public partial class MatchScreen
{
    /// <summary>Narrower than the Planechase plaque: an avatar's text is short, and the column beside a full board is not wide.</summary>
    private const float AvatarPlaqueWidth = 220;
    private PanelContainer _avatarPlaque = null!;
    private VBoxContainer _avatarEntries = null!;
    private PlayerView? _avatarPlaqueView;
    private bool _avatarCompact;
    private readonly List<(Button Name, Label Eyebrow, Label Modifiers, Label Text, FaceUpAvatar Avatar)> _avatarButtons = new();

    /// <summary>Whether the plaque folded the printed texts away to fit; for checks.</summary>
    internal bool AvatarPlaqueCompact => _avatarCompact;

    private void InitializeVanguard()
    {
        _avatarPlaque = new PanelContainer { Name = "VanguardPlaque", Visible = false, MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(AvatarPlaqueWidth, 0) };
        MatchStyle.AddCard(_avatarPlaque, FrontendStyle.Brass, 14, 12);
        AddChild(_avatarPlaque);
        // Above the table and the seat crests, below the hand, the reading preview and the side rail.
        MoveChild(_avatarPlaque, GetNode<Control>("Seats").GetIndex() + 1);
        _avatarEntries = new VBoxContainer { Name = "Avatars", MouseFilter = MouseFilterEnum.Ignore };
        _avatarEntries.AddThemeConstantOverride("separation", 10);
        _avatarPlaque.AddChild(_avatarEntries);
        // A new window size may give the full texts room again; the layout folds them away once more if it does not.
        Resized += () => { SetAvatarCompact(false); LayoutVanguardPlaque(); };
        _avatarPlaque.MinimumSizeChanged += () => Callable.From(LayoutVanguardPlaque).CallDeferred();
    }

    /// <summary>"Avatar Urza · deal 1 damage …": an avatar's activation row says which avatar it comes from.</summary>
    private string? AvatarActionLabel(LegalAction offer, string label)
    {
        if (_view is not { } view || offer.Action is not ActivateAbilityAction activation) return null;
        if (VanguardPresentation.FaceUpAvatars(view).FirstOrDefault(avatar => avatar.Id == activation.Card) is not { } avatar) return null;
        var symbol = ActionSelection.Symbol(offer.Action) + "  ";
        var plain = label.StartsWith(symbol, StringComparison.Ordinal) ? label[symbol.Length..] : label;
        return symbol + UiLocalization.Text("match.vanguard.activation", avatar.Card.Name, plain);
    }

    private void RefreshVanguardPlaque()
    {
        if (_avatarPlaque is null || !IsInstanceValid(_avatarPlaque)) return;
        var view = _view;
        var avatars = view is null ? Array.Empty<FaceUpAvatar>() : VanguardPresentation.FaceUpAvatars(view);
        _avatarPlaque.Visible = avatars.Count > 0;
        _avatarPlaqueView = view;
        if (!_avatarButtons.Select(entry => entry.Avatar).SequenceEqual(avatars))
        {
            // Entries are rebuilt only when the avatars change (in practice once a match): a rebuild on every view would
            // take the keyboard focus and fold the texts in and out again.
            var focused = _avatarButtons.FirstOrDefault(entry => IsInstanceValid(entry.Name) && entry.Name.HasFocus()).Avatar?.Id;
            foreach (var child in _avatarEntries.GetChildren()) { _avatarEntries.RemoveChild(child); child.QueueFree(); }
            _avatarButtons.Clear();
            _avatarCompact = false;
            foreach (var avatar in avatars) AddAvatarEntry(avatar);
            if (focused is { } id && _avatarButtons.FirstOrDefault(entry => entry.Avatar.Id == id).Name is { } again) again.GrabFocus();
        }
        RefreshVanguardLanguage();
        LayoutVanguardPlaque();
        // After both plaques are refreshed (the Planechase plaque comes first): a plaque that was hidden lays nothing out,
        // so the hand is given its strip back here.
        ReserveHandBesidePlaques();
    }

    private void AddAvatarEntry(FaceUpAvatar avatar)
    {
        var entry = new VBoxContainer { Name = "VanguardEntry" + avatar.Id.Value, MouseFilter = MouseFilterEnum.Ignore };
        entry.AddThemeConstantOverride("separation", 2);
        _avatarEntries.AddChild(entry);
        var eyebrow = MatchStyle.Label("", 12, FrontendStyle.Brass);
        eyebrow.AutoTranslateMode = AutoTranslateModeEnum.Disabled; // holds the owner's name
        entry.AddChild(eyebrow);
        var name = new Button
        {
            Name = "VanguardAvatar" + avatar.Id.Value, Text = avatar.Card.Name, Flat = true, Alignment = HorizontalAlignment.Left,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled, FocusMode = FocusModeEnum.All,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            // Avatar names run long ("Momir Vig, Simic Visionary Avatar"): wrapped onto a second line, never cut.
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        name.AddThemeFontSizeOverride("font_size", 18);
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
        name.Pressed += () => OpenAvatar(name, avatar.Id);
        entry.AddChild(name);
        var modifiers = MatchStyle.Label("", 13, MatchStyle.Muted);
        modifiers.Name = "VanguardModifiers" + avatar.Id.Value; modifiers.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        entry.AddChild(modifiers);
        // Printed card text stays English, like every card text on the table.
        var text = MatchStyle.Label(avatar.Card.OracleText, 13, MatchStyle.Text);
        text.Name = "VanguardText" + avatar.Id.Value; text.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart; text.CustomMinimumSize = new Vector2(AvatarPlaqueWidth - 28, 0);
        text.Visible = !_avatarCompact;
        entry.AddChild(text);
        entry.MouseFilter = MouseFilterEnum.Pass;
        entry.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) OpenAvatar(name, avatar.Id);
        };
        _avatarButtons.Add((name, eyebrow, modifiers, text, avatar));
    }

    /// <summary>Opens the large card display for an avatar the current view still shows face up.</summary>
    private void OpenAvatar(Button source, CardInstanceId id)
    {
        if (!IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion() || !IsVisibleInTree() || AltZoomActive
            || _view is not { } view || !IsInstanceValid(source) || !source.IsVisibleInTree()) return;
        var avatar = VanguardPresentation.FaceUpAvatars(view).FirstOrDefault(candidate => candidate.Id == id);
        if (avatar is null) { Preview(null); return; }
        var shown = view.AllKnownCards.Where(card => card.Id == id).Take(2).ToArray();
        // The server's card when it sent one; otherwise the printed card (a vanguard card has no mana cost).
        Preview(shown is [{ } card] && card.Name == avatar.Card.Name ? card
            : new CardView(id, avatar.Card.Name, avatar.Card.OracleText, [avatar.Card.TypeLine], Array.Empty<string>(),
                Array.Empty<(string, int)>(), 0, 0, 0, false, null, Array.Empty<CardInstanceId>()) { Controller = avatar.Owner, PrintedManaCost = "" });
        if (_previewPanel.Visible)
        {
            var size = _previewPanel.Size;
            var x = _avatarPlaque.Position.X + _avatarPlaque.Size.X + 12;
            var y = Math.Clamp(_avatarPlaque.Position.Y, 8, Math.Max(8, Size.Y - size.Y - 8));
            _previewPanel.Position = new Vector2(Math.Min(x, Math.Max(0, Size.X - size.X)), y);
        }
    }

    private void RefreshVanguardLanguage()
    {
        if (_avatarPlaque is null || !IsInstanceValid(_avatarPlaque) || _view is not { } view) return;
        foreach (var (name, eyebrow, modifiers, _, avatar) in _avatarButtons)
        {
            if (!IsInstanceValid(name) || !IsInstanceValid(eyebrow)) continue;
            var owner = view.Players.FirstOrDefault(player => player.Id == avatar.Owner)?.DisplayName
                ?? UiLocalization.Text("match.stack.player", avatar.Owner.Value + 1);
            eyebrow.Text = UiLocalization.Text("match.vanguard.avatar", owner);
            modifiers.Text = UiLocalization.Text("match.vanguard.modifiers", VanguardPresentation.Signed(avatar.Card.HandModifier),
                VanguardPresentation.Signed(avatar.Card.LifeModifier));
            name.TooltipText = UiLocalization.Text("match.vanguard.owner", owner) + (_avatarCompact ? "\n\n" + avatar.Card.OracleText : "");
        }
    }

    private void LayoutVanguardPlaque()
    {
        if (_avatarPlaque is null || !IsInstanceValid(_avatarPlaque) || !_avatarPlaque.Visible || Size.X <= 0) return;
        var shared = _view is not null && TableLayout.IsShared(_view);
        var planes = _planePlaque is { } plane && IsInstanceValid(plane) && plane.Visible ? plane.GetRect() : (Rect2?)null;
        // The room the plaque may take: between the crests of a duel, or above the hand corner of a shared table, and
        // above a Planechase plaque that is already there.
        var top = !shared && GetNode<Control>("Opponent") is { Visible: true } opponent ? opponent.GetRect().End.Y + 12 : 80;
        var bottom = !shared && GetNode<Control>("Player") is { Visible: true } player ? player.GetRect().Position.Y - 12 : Size.Y - 24;
        if (planes is { } above) bottom = Math.Min(bottom, above.Position.Y - 10);
        var minimum = _avatarPlaque.GetCombinedMinimumSize();
        // One way only (until the avatars or the window change): folding changes the minimum size, which lays out again.
        if (!_avatarCompact && minimum.Y > bottom - top) { SetAvatarCompact(true); minimum = _avatarPlaque.GetCombinedMinimumSize(); }
        var size = new Vector2(Math.Max(AvatarPlaqueWidth, minimum.X), minimum.Y);
        var x = 24f;
        float y;
        if (shared || bottom - top >= size.Y) y = shared ? bottom - size.Y : top + (bottom - top - size.Y) / 2;
        else
        {
            // A duel whose column holds the Planechase plaque between the crests: the avatars move to the bottom edge,
            // right of the lower crest and below the board, left of the hand.
            x = GetNode<Control>("Player") is { Visible: true } crest ? crest.GetRect().End.X + 12 : 24;
            y = Size.Y - size.Y - 24;
        }
        _avatarPlaque.Size = size;
        _avatarPlaque.Position = new Vector2(x, Math.Max(8, Math.Min(y, Size.Y - size.Y - 8)));
        ReserveHandBesidePlaques();
    }

    private void SetAvatarCompact(bool compact)
    {
        if (_avatarCompact == compact) return;
        _avatarCompact = compact;
        foreach (var (_, _, _, text, _) in _avatarButtons)
            if (IsInstanceValid(text)) text.Visible = !compact;
        RefreshVanguardLanguage();
    }

    /// <summary>How many card bodies on the table the avatar plaque covers on screen (rendered geometry only).</summary>
    internal int AvatarPlaqueCoveredCards()
    {
        if (_avatarPlaque is null || !_avatarPlaque.IsVisibleInTree()) return 0;
        var area = PlaySurfaceRect();
        var rect = _avatarPlaque.GetRect();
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
