// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>Pack, picks and pool as printed faces, for a server whose cards the client knows only by set and number.</summary>
public partial class LimitedEventScreen
{
    private readonly List<LimitedCardFace> _packFaces = new(), _poolFaces = new();
    private LimitedCardReader _reader = null!;

    /// <summary>Whether cards are shown as faces instead of the workshop's tiles.</summary>
    internal static bool ShowsFaces => UiLook.Edition?.CardsFromServer == true;

    /// <summary>The faces of the pack in front of the seat; for checks and tours.</summary>
    public IReadOnlyList<LimitedCardFace> PackFaces => _packFaces;

    internal static HFlowContainer FaceFlow(string name)
    {
        var flow = new HFlowContainer { Name = name, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", 12); flow.AddThemeConstantOverride("v_separation", 12);
        return flow;
    }

    private LimitedCardFace Face(LimitedCardView card, string name, float scale)
    {
        var face = new LimitedCardFace(card, Definition(card), scale) { Name = name };
        _reader.Watch(face);
        return face;
    }

    /// <summary>The largest size at which a whole pack is seen at once: no card may hide below the edge of a timed pick.</summary>
    internal static float PackScale(int cards, Vector2 area)
    {
        var best = 0f;
        for (var columns = 1; columns <= Math.Max(1, cards); columns++)
        {
            var rows = (cards + columns - 1) / columns;
            best = Math.Max(best, Math.Min((area.X - (columns - 1) * 12) / columns / CardFace.FaceSize.X, (area.Y - (rows - 1) * 12) / rows / CardFace.FaceSize.Y));
        }
        return Math.Clamp(best, .45f, 1);
    }

    private void BuildPackFaces(VBoxContainer column, LimitedSeatPrivateView you)
    {
        var flow = FaceFlow("LimitedPackFaces"); column.AddChild(flow);
        var scale = PackScale(you.Pack.Count, new Vector2(_eventWidth - 390, Size.Y - 310));
        var index = 0;
        foreach (var card in LimitedEventLabels.Ordered(you.Pack))
        {
            var face = Face(card, "LimitedPackFace_" + index++, scale);
            face.ToggleMode = true; face.Disabled = you.PicksRequired <= 0;
            face.SetPressedNoSignal(_picks.IsMarked(card.CardId));
            var id = card.CardId;
            face.Pressed += () => { if (_pending is null) _picks.Toggle(id); SyncPackMarks(); };
            // A double click takes the card at once, as players of XMage's own client do.
            face.DoublePressed += () =>
            {
                if (_pending is not null || _picks.Required != 1) return;
                if (!_picks.IsMarked(id)) _picks.Toggle(id);
                TakePick();
            };
            flow.AddChild(face); _packFaces.Add(face);
        }
    }

    private void BuildPickedFaces(VBoxContainer column, LimitedSeatPrivateView you)
    {
        var flow = FaceFlow("LimitedPickedFaces"); column.AddChild(flow);
        foreach (var group in LimitedEventLabels.Ordered(you.Pool).GroupBy(card => card.Name))
        {
            var face = Face(group.First(), "LimitedPickedFace", .42f);
            face.FocusMode = FocusModeEnum.None; face.MouseDefaultCursorShape = CursorShape.Arrow;
            if (group.Count() > 1) face.SetBadge(FormattableString.Invariant($"\u00d7{group.Count()}"));
            flow.AddChild(face);
        }
    }

    private void BuildPoolFaces(Container parent)
    {
        _poolFaces.Clear();
        var flow = FaceFlow("LimitedPoolFaces"); parent.AddChild(flow);
        var index = 0;
        foreach (var group in _deck.Groups())
        {
            var name = group.Card.Name;
            var face = Face(group.Card, "LimitedPoolFace_" + index++, .6f);
            face.Pressed += () => { if (_deck.AddCopy(name)) RefreshDeck(); };
            face.Returned += () => { if (_deck.RemoveCopy(name)) RefreshDeck(); };
            flow.AddChild(face); _poolFaces.Add(face);
        }
    }

    private void RefreshPoolFaces()
    {
        foreach (var face in _poolFaces)
        {
            if (!IsInstanceValid(face)) continue;
            int available = _deck.CopiesAvailable(face.Card.Name), held = _deck.CopiesInMain(face.Card.Name);
            face.SetBadge(held > 0 ? available > 1 ? FormattableString.Invariant($"\u2713 {held}/{available}") : "\u2713"
                : available > 1 ? FormattableString.Invariant($"\u00d7{available}") : "", spent: held >= available);
        }
    }
}
