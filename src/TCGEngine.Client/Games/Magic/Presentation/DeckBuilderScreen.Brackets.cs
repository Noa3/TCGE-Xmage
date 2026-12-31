// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Commander Brackets in the players' arrangement: a switch in the folded second row of the footer, a marker on every
/// Magic card the workshop shows, and the lowest bracket the deck's list allows.
/// </summary>
/// <remarks>
/// <para>
/// <b>Off by default, and off looks as before.</b> The switch stands in the folded row with the file actions, so the
/// workshop a player opens is unchanged until the switch is turned on; the choice is kept in the workshop's memory
/// file (<see cref="DeckWorkshopMemory"/>), which scripted runs keep apart from a player's. The display is offered for
/// the Commander family only (<see cref="DeckBracketPresentation.AppliesTo"/>); the earlier three-column arrangement,
/// which the check scenes drive, has no switch.
/// </para>
/// <para>
/// <b>The module decides.</b> Markers and estimate are <c>MagicBrackets</c> answers for card names, the names the deck
/// source gave the cards. A marker is looked up for a card that is drawn (a visible tile, a deck row, the shown card),
/// never for the pool, and remembered per name.
/// </para>
/// </remarks>
public partial class DeckBuilderScreen
{
    private CheckButton? _bracketsToggle;
    private const float BracketDetailsHeight = 72;
    private VBoxContainer? _bracketBox;
    private Label? _bracketSummary, _bracketDetails, _bracketCaveat, _inspectorBracket;
    private Button? _bracketDetailsToggle;
    private ScrollContainer? _bracketDetailsScroll;
    private bool? _showBrackets;
    private readonly Dictionary<string, DeckBracketMark?> _bracketMarks = new(StringComparer.Ordinal);

    /// <summary>Whether the player turned the display on; read once from the workshop's memory.</summary>
    private bool BracketsChosen => _showBrackets ??= Memory?.ShowCommanderBrackets ?? false;

    /// <summary>Whether the display is on for the draft that is open.</summary>
    private bool BracketsShown => Modern && BracketsChosen && DeckBracketPresentation.AppliesTo(ArtworkGameId, _source.FormatName);

    private Control BuildBracketsToggle()
    {
        var toggle = _bracketsToggle = new CheckButton
        {
            Name = "CommanderBracketsToggle", Text = "deck_brackets.toggle", TooltipText = "deck_brackets.toggle_help",
            ButtonPressed = BracketsChosen, FocusMode = FocusModeEnum.All,
        };
        toggle.AddThemeFontSizeOverride("font_size", 15);
        toggle.AddThemeColorOverride("font_color", MatchStyle.Text);
        toggle.Toggled += on =>
        {
            if (!CanAcceptDeckFileCallback() || on == BracketsChosen) return;
            _showBrackets = on;
            Memory?.SetShowCommanderBrackets(on);
            RefreshDeckRows(_builder.CardNames());
            RefreshModern();
        };
        return toggle;
    }

    /// <summary>
    /// The deck's estimate, between the commander and the rows: the bracket on one line, and behind a fold the deciding
    /// cards and what the estimate cannot see.
    /// </summary>
    /// <remarks>
    /// The deck column has no height to spare at 1280x720: the rows keep their minimum and everything else stands
    /// above and below them. The fold starts closed, and opened it is a scrolled box of a bounded height, so the
    /// footer stays where it is in both states. The summary's tooltip carries every line as well.
    /// </remarks>
    private Control BuildBracketSummary()
    {
        var box = _bracketBox = FrontendStyle.Column(2);
        box.Name = "DeckBrackets"; box.Visible = false;
        var head = FrontendStyle.Row(6); box.AddChild(head);
        _bracketSummary = FrontendStyle.Text("", 15, MatchStyle.Gold, true); _bracketSummary.Name = "DeckBracketSummary";
        _bracketSummary.SizeFlagsHorizontal = SizeFlags.ExpandFill; _bracketSummary.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _bracketSummary.MouseFilter = MouseFilterEnum.Stop;
        head.AddChild(_bracketSummary);
        var fold = _bracketDetailsToggle = FrontendStyle.Chip("deck_brackets.details");
        fold.Name = "DeckBracketDetailsToggle"; fold.CustomMinimumSize = new Vector2(0, 26);
        fold.AddThemeFontSizeOverride("font_size", 13);
        fold.TooltipText = "deck_brackets.details_help";
        fold.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        fold.Toggled += _ => { if (CanAcceptDeckFileCallback()) RefreshBrackets(); };
        head.AddChild(fold);
        var scroll = _bracketDetailsScroll = FrontendStyle.Scroll("DeckBracketDetailsScroll");
        scroll.SizeFlagsVertical = SizeFlags.Fill; scroll.Visible = false;
        var lines = FrontendStyle.Column(2); lines.SizeFlagsHorizontal = SizeFlags.ExpandFill; scroll.AddChild(lines);
        box.AddChild(scroll);
        _bracketDetails = FrontendStyle.Text("", 13, MatchStyle.Text, true); _bracketDetails.Name = "DeckBracketDetails";
        _bracketCaveat = FrontendStyle.Text("", 12, MatchStyle.Muted, true); _bracketCaveat.Name = "DeckBracketCaveat";
        foreach (var label in new[] { _bracketDetails, _bracketCaveat }) lines.AddChild(label);
        // The open fold is as high as its lines, up to the bound; longer lists scroll inside it.
        lines.MinimumSizeChanged += () =>
        {
            if (!GodotObject.IsInstanceValid(scroll) || scroll.IsQueuedForDeletion()) return;
            var height = Math.Min(lines.GetCombinedMinimumSize().Y, BracketDetailsHeight);
            if (scroll.CustomMinimumSize.Y != height) scroll.CustomMinimumSize = new Vector2(0, height);
        };
        // Card names and numbers; the words are translated before they are set.
        foreach (var label in new[] { _bracketSummary, _bracketDetails, _bracketCaveat }) label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        return box;
    }

    /// <summary>The caption under the shown card: why it carries a marker.</summary>
    private Label BuildInspectorBracket()
    {
        _inspectorBracket = FrontendStyle.Text("", 13, MatchStyle.Gold, true);
        _inspectorBracket.Name = "InspectorBracket"; _inspectorBracket.Visible = false;
        _inspectorBracket.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        return _inspectorBracket;
    }

    /// <summary>The marker of a card as drawn now; <c>null</c> while the display is off or the card says nothing.</summary>
    private DeckBracketMarker? BracketMarkerFor(CardDefinition card)
    {
        if (!BracketsShown) return null;
        if (!_bracketMarks.TryGetValue(card.Name, out var mark))
            _bracketMarks[card.Name] = mark = DeckBracketPresentation.MarkFor(card.Name);
        return mark is null ? null : new DeckBracketMarker(mark, UiLocalization.Text("deck_brackets.mark", mark.MinimumBracket),
            DeckBracketPresentation.MarkText(mark, UiLocalization.Text));
    }

    /// <summary>The switch, the deck's estimate and the shown card's caption, after the deck, the draft or the language changed.</summary>
    private void RefreshBrackets()
    {
        if (_bracketsToggle is { } toggle)
        {
            toggle.Visible = DeckBracketPresentation.AppliesTo(ArtworkGameId, _source.FormatName);
            toggle.SetPressedNoSignal(BracketsChosen);
        }
        RefreshInspectorBracket();
        if (_bracketBox is null || _bracketSummary is null || _bracketDetails is null || _bracketCaveat is null
            || _bracketDetailsToggle is null || _bracketDetailsScroll is null) return;
        _bracketBox.Visible = BracketsShown;
        if (!BracketsShown) return;
        // Every card of the deck by the name its definition gives, the commander included; copies count once.
        var estimate = DeckBracketPresentation.Estimate(_deckEntries.Select(entry => entry.Card.Name));
        var lines = DeckBracketPresentation.Summary(estimate, UiLocalization.Text);
        _bracketSummary.Text = lines[0];
        _bracketDetails.Text = string.Join("\n", lines.Skip(1));
        _bracketCaveat.Text = UiLocalization.Text(DeckBracketPresentation.CaveatKey);
        _bracketSummary.TooltipText = string.Join("\n", lines) + "\n\n" + _bracketCaveat.Text;
        _bracketSummary.AddThemeColorOverride("font_color", estimate.MinimumBracket >= 4 ? MatchStyle.Danger : MatchStyle.Gold);
        _bracketDetailsScroll.Visible = _bracketDetailsToggle.ButtonPressed;
    }

    private void RefreshInspectorBracket()
    {
        if (_inspectorBracket is null) return;
        var marker = _catalogueInspectedDefinition is { } card ? BracketMarkerFor(card) : null;
        _inspectorBracket.Visible = marker is not null;
        _inspectorBracket.Text = marker?.Reasons ?? "";
        if (marker is not null) _inspectorBracket.AddThemeColorOverride("font_color", marker.Color);
    }
}
