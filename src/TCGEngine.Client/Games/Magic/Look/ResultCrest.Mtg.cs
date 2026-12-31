// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// How a match of the TCGE MTG and TCGE Xmage editions ended, told by the table's own basin: every river of the slate medallion
/// runs into a lit basin for the winner, half of them for a draw, none for the loser, whose stone is split. Finished pictures
/// (tools/Art/MtgEdition); the shared emblem when a file is missing.
/// </summary>
public partial class ResultCrest
{
    private static readonly Dictionary<ResultKind, Texture2D?> Medallions = new();

    partial void DrawEditionCrest(Vector2 center, float radius, Color color, float ease, ref bool drawn)
    {
        if (UiLook.Edition?.Id is not ("mtg" or "xmage") || _style.Motif != ResultMotif.Sigil) return;
        var kind = _kind == ResultKind.Finished ? ResultKind.Draw : _kind;
        if (!Medallions.TryGetValue(kind, out var picture))
        {
            var path = $"res://Assets/MtgEdition/crest-{kind.ToString().ToLowerInvariant()}.png";
            Medallions[kind] = picture = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        }
        if (picture is null) return;
        drawn = true;
        var size = radius * 2.3f * (.92f + .08f * ease);
        var tint = UiLook.Edition.Id == "xmage" ? new Color("d9d4ff") : Colors.White;
        DrawTextureRect(picture, new Rect2(center - Vector2.One * size / 2, Vector2.One * size), false, tint with { A = color.A });
        var faint = new Color(UiLook.Now.Lead) { A = .35f * color.A };
        DrawLine(center + new Vector2(-radius * 2.2f, 0), center + new Vector2(-size / 2 - 6, 0), faint, 1, true);
        DrawLine(center + new Vector2(size / 2 + 6, 0), center + new Vector2(radius * 2.2f, 0), faint, 1, true);
    }
}
