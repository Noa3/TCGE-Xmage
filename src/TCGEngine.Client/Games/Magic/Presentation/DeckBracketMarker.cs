// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The small Commander Brackets marker a tile or a deck row paints beside a card's cost: the lowest bracket in a
/// box coloured by the reason that sets it.
/// </summary>
/// <remarks>
/// Drawn, like the rest of a tile, so a hundred tiles redrawn per keystroke get no extra controls. What the marker
/// says comes from <see cref="DeckBracketPresentation"/>; this class only paints and keeps the words for the tooltip.
/// </remarks>
public sealed record DeckBracketMarker(DeckBracketMark Mark, string Tag, string Reasons)
{
    private const float PadX = 5, Height = 18;
    private const int FontSize = 12;

    /// <summary>The colour of a reason: mass land denial red, Game Changer gold, extra turn blue.</summary>
    public static Color ColorOf(DeckBracketReason reason) => reason switch
    {
        DeckBracketReason.MassLandDenial => MatchStyle.Danger,
        DeckBracketReason.GameChanger => MatchStyle.Gold,
        _ => new Color("8fb6ea"),
    };

    public Color Color => ColorOf(Mark.Deciding);

    /// <summary>The width the marker takes, so the name beside it is fitted short of it.</summary>
    public float Width(Font font) => font.GetStringSize(Tag, HorizontalAlignment.Left, -1, FontSize).X + 2 * PadX;

    /// <summary>Paints the marker with its right edge at <paramref name="right"/>, centred on <paramref name="middle"/>.</summary>
    public void Draw(CanvasItem canvas, Font font, float right, float middle)
    {
        var width = Width(font);
        var box = new Rect2(right - width, middle - Height / 2, width, Height);
        canvas.DrawRect(box, new Color(Color, .16f));
        canvas.DrawRect(box, new Color(Color, .85f), filled: false, width: 1);
        canvas.DrawString(font, new Vector2(box.Position.X + PadX, middle + FontSize / 2 - 2), Tag, HorizontalAlignment.Left, -1, FontSize, Color);
    }

    /// <summary>The tooltip of a marked card: what it showed before, then why it is marked.</summary>
    public string Tooltip(string before) => before.Length == 0 ? Reasons : before + "\n" + Reasons;
}
