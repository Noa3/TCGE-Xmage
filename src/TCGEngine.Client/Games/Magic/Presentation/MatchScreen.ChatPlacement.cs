// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Where the floating duel chat goes while the Planechase plaque holds the left column of a table-mode duel.
/// </summary>
/// <remarks>
/// The duel chat normally fills the left column between the two seat crests. In table mode that is exactly where the
/// Planechase plaque stands, and the open chat lay over the plane's text and its die button; the column is also so
/// narrow that the chat's placeholder was cut to "(/rol". While the plaque is shown the chat therefore moves to the
/// right column, above the prompt card and below the corner buttons, at a width that holds its placeholder; when the
/// prompt leaves too little room there, it opens beside the plaque instead. Every other table keeps its placement.
/// </remarks>
public partial class MatchScreen
{
    /// <summary>The width the chat gets beside the plaque: its placeholder fits in every language of the catalogue.</summary>
    internal const float PlaqueChatWidth = 330;

    /// <summary>The chat's rectangle while the plaque holds the left column; null when the plaque is not shown there.</summary>
    internal Rect2? DuelChatAvoidingPlaque(float maxHeight)
    {
        if (_planePlaque is null || !IsInstanceValid(_planePlaque) || !_planePlaque.IsVisibleInTree() || !_tableMode
            || _view is null || TableLayout.IsShared(_view) || Size.X <= 0)
            return null;
        var width = PlaqueChatWidth;
        var top = _tableBar is { Visible: true } bar ? bar.GetGlobalRect().End.Y - GlobalPosition.Y + 12 : 72;
        var rail = GetNode<Control>("Rail");
        var bottom = rail.Visible ? rail.GetRect().Position.Y - 12 : Size.Y - 24;
        var height = Math.Min(maxHeight, bottom - top);
        if (height >= 150)
            return new Rect2(Size.X - 16 - width, bottom - height, width, height);
        var plaque = _planePlaque.GetRect();
        return new Rect2(plaque.End.X + 12, plaque.Position.Y, width, Math.Min(maxHeight, Math.Max(150, plaque.Size.Y)));
    }

    /// <summary>The plaque's rectangle while it is shown; for checks.</summary>
    internal Rect2? PlanechasePlaqueRect => _planePlaque is not null && IsInstanceValid(_planePlaque) && _planePlaque.IsVisibleInTree()
        ? _planePlaque.GetRect() : null;
}
