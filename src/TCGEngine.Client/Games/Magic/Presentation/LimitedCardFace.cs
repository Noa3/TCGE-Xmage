// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// A dealt card as its printed face. A server that brings its own cards names them by set and number only, so a tile with
/// name and cost would tell a player next to nothing; the picture of the print says everything.
/// </summary>
public partial class LimitedCardFace : Button
{
    private readonly CardFace _face = new() { Name = "Face", AsPrinted = true, MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _badge = MatchStyle.Label("", 17, MatchStyle.Ink);

    public LimitedCardView Card { get; }
    public CardDefinition Definition { get; }
    /// <summary>Raised by the right mouse button, which takes a copy back.</summary>
    public event Action? Returned;
    /// <summary>Raised by a double click, before the release that ends it.</summary>
    public event Action? DoublePressed;

    /// <summary>The definition a face is drawn from when the client's own list has no such card.</summary>
    /// <remarks>It states no cost: an empty one would be drawn as a zero.</remarks>
    internal static CardDefinition Plain(LimitedCardView card) => new()
    {
        PrintedManaCost = string.Empty,
        Id = card.DefinitionId.Length > 0 ? card.DefinitionId : card.CardId, Name = card.Name,
        SetCode = card.SetCode, CollectorNumber = card.CollectorNumber, Rarity = card.Rarity,
    };

    public LimitedCardFace(LimitedCardView card, CardDefinition definition, float scale)
    {
        Card = card; Definition = definition;
        CustomMinimumSize = CardFace.FaceSize * scale;
        SizeFlagsVertical = SizeFlags.ShrinkBegin;
        MouseDefaultCursorShape = CursorShape.PointingHand; MouseFilter = MouseFilterEnum.Pass;
        AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        AccessibilityName = UiLocalization.Text("limited.card.tooltip", card.Name, UiLocalization.Text(LimitedEventLabels.RarityKey(card.Rarity)),
            card.SetCode, card.CollectorNumber);
        using (var none = new StyleBoxEmpty())
            foreach (var state in new[] { "normal", "disabled" }) AddThemeStyleboxOverride(state, none);
        Ring("hover", Colors.White with { A = .9f }, 3); Ring("focus", Colors.White with { A = .9f }, 3);
        Ring("pressed", MatchStyle.Gold, 5); Ring("hover_pressed", MatchStyle.Gold, 5);
        AddChild(_face); _face.Scale = Vector2.One * scale;
        _face.SetImageSource("magic", new CardImageKey(definition.Name, card.SetCode, card.CollectorNumber));
        _face.SetCard(DeckBuilderScreen.CatalogueCardView(definition));
        _badge.AutoTranslateMode = AutoTranslateModeEnum.Disabled; _badge.Visible = false;
        using (var plate = new StyleBoxFlat { BgColor = MatchStyle.Gold, ContentMarginLeft = 9, ContentMarginRight = 9, ContentMarginTop = 1, ContentMarginBottom = 2 })
        { plate.SetCornerRadiusAll(11); _badge.AddThemeStyleboxOverride("normal", plate); }
        AddChild(_badge);
    }

    private void Ring(string state, Color colour, int width)
    {
        using var ring = new StyleBoxFlat { DrawCenter = false, BorderColor = colour };
        ring.SetBorderWidthAll(width); ring.SetCornerRadiusAll(8); ring.SetExpandMarginAll(4);
        AddThemeStyleboxOverride(state, ring);
    }

    /// <summary>The words in the lower left corner, where a print has only its number; empty for none. A face without a copy left is drawn back.</summary>
    public void SetBadge(string text, bool spent = false)
    {
        _badge.Text = text; _badge.Visible = text.Length > 0;
        _badge.Size = _badge.GetCombinedMinimumSize();
        _badge.Position = new Vector2(6, CustomMinimumSize.Y - _badge.Size.Y - 6);
        _face.Modulate = spent ? new Color(.6f, .6f, .66f) : Colors.White;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (Disabled || @event is not InputEventMouseButton { Pressed: true } button) return;
        if (button.ButtonIndex == MouseButton.Right) { Returned?.Invoke(); AcceptEvent(); }
        else if (button is { ButtonIndex: MouseButton.Left, DoubleClick: true }) DoublePressed?.Invoke();
    }
}

/// <summary>The card under the pointer or the focus, large enough to read, beside the list it lies in.</summary>
public partial class LimitedCardReader : Control
{
    private const double Delay = .22;
    private readonly CardFace _face = new() { Name = "Reading", Detailed = true, AsPrinted = true, MouseFilter = MouseFilterEnum.Ignore };
    private LimitedCardFace? _wanted;
    private double _waited;

    public LimitedCardReader()
    {
        Name = "LimitedCardReader"; MouseFilter = MouseFilterEnum.Ignore; ZIndex = 60; Visible = false;
        AddChild(_face); SetProcess(false);
    }

    /// <summary>Shows a face large while the pointer or the keyboard is on it.</summary>
    public void Watch(LimitedCardFace face)
    {
        face.MouseEntered += () => Want(face); face.FocusEntered += () => { if (face.HasFocus(true)) Want(face); };
        face.MouseExited += () => Leave(face); face.FocusExited += () => Leave(face); face.TreeExiting += () => Leave(face);
    }

    private void Want(LimitedCardFace face)
    {
        _wanted = face; _waited = Visible ? Delay : 0; SetProcess(true);
    }

    private void Leave(LimitedCardFace face)
    {
        if (_wanted != face) return;
        _wanted = null; Visible = false; SetProcess(false);
    }

    public override void _Process(double delta)
    {
        if ((_waited += delta) < Delay) return;
        SetProcess(false);
        if (_wanted is not { } face || !IsInstanceValid(face) || !face.IsVisibleInTree() || GetParent() is not Control host) return;
        var scale = Math.Clamp((host.Size.Y - 60) / CardFace.FaceSize.Y, 1, 1.7f);
        // A list that shows its cards nearly as large needs no second one.
        if (face.CustomMinimumSize.X * 1.15f >= CardFace.FaceSize.X * scale) return;
        _face.Scale = Vector2.One * scale;
        _face.SetImageSource("magic", new CardImageKey(face.Definition.Name, face.Card.SetCode, face.Card.CollectorNumber));
        _face.SetCard(DeckBuilderScreen.CatalogueCardView(face.Definition));
        var size = CardFace.FaceSize * scale; Size = size;
        var at = face.GetGlobalRect(); var area = host.GetGlobalRect();
        var right = at.End.X + 24; var left = at.Position.X - 24 - size.X;
        var x = right + size.X <= area.End.X - 12 ? right : left >= area.Position.X + 12 ? left : area.End.X - 12 - size.X;
        GlobalPosition = new Vector2(x, Math.Clamp(at.GetCenter().Y - size.Y / 2, area.Position.Y + 20, Math.Max(area.Position.Y + 20, area.End.Y - 20 - size.Y)));
        Visible = true;
    }
}
