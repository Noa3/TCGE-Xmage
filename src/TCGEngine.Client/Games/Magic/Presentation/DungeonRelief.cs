// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Games.Magic;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// A sunken stone relief of the dungeon a player is inside, laid on their office gallery: chambers joined
/// by passages, the current room raised and lit with a gold arrow above it, rooms behind dimmed.
/// Room layouts follow the printed dungeon cards (rows top to bottom, branches side by side).
/// </summary>
internal static class DungeonRelief
{
    private sealed record Layout(Vector2[] Chambers, (int, int)[] Passages);

    private static readonly Layout UndercityLayout = new(
        [new(0, -.34f), new(-.34f, -.16f), new(.34f, -.16f), new(-.62f, .04f), new(0, .04f), new(.62f, .04f), new(-.32f, .26f), new(.32f, .26f), new(0, .44f)],
        [(0, 1), (0, 2), (1, 3), (1, 4), (2, 4), (2, 5), (3, 6), (4, 6), (4, 7), (5, 7), (6, 8), (7, 8)]);

    private static readonly Layout MadMageLayout = new(
        [new(0, -.46f), new(0, -.30f), new(-.36f, -.14f), new(.36f, -.14f), new(0, .02f), new(-.36f, .18f), new(.36f, .18f), new(0, .34f), new(0, .50f)],
        [(0, 1), (1, 2), (1, 3), (2, 4), (3, 4), (4, 5), (4, 6), (5, 7), (6, 7), (7, 8)]);

    private static readonly Layout TombLayout = new(
        [new(0, -.36f), new(-.32f, -.14f), new(0, .10f), new(.32f, -.14f), new(0, .38f)],
        [(0, 1), (0, 3), (1, 2), (3, 4), (2, 4)]);

    private static readonly Layout LostMineLayout = new(
        [new(0, -.40f), new(-.34f, -.20f), new(.34f, -.20f), new(-.34f, .02f), new(0, .02f), new(.34f, .02f), new(0, .28f)],
        [(0, 1), (0, 2), (1, 3), (1, 4), (2, 4), (2, 5), (3, 6), (4, 6), (5, 6)]);

    private static Layout LayoutOf(DungeonRules.DungeonKind kind) => kind switch
    {
        DungeonRules.DungeonKind.MadMage => MadMageLayout,
        DungeonRules.DungeonKind.Tomb => TombLayout,
        DungeonRules.DungeonKind.LostMine => LostMineLayout,
        _ => UndercityLayout,
    };

    /// <summary>Rooms that lead into <paramref name="room"/> on some path (already walked past).</summary>
    private static HashSet<int> Ancestors(DungeonRules.DungeonKind kind, int room)
    {
        var layout = LayoutOf(kind);
        var seen = new HashSet<int>();
        var frontier = new Stack<int>([room - 1]);
        while (frontier.Count > 0)
        {
            var at = frontier.Pop();
            if (!seen.Add(at)) continue;
            foreach (var (from, to) in layout.Passages)
                if (to == at) frontier.Push(from);
        }
        seen.Remove(room - 1);
        return seen;
    }

    internal static Node3D Cast(DungeonRules.DungeonKind kind, int room)
    {
        var layout = LayoutOf(kind);
        var node = new Node3D { Name = "Dungeon" };
        // Flat-shaded face colours share one draw surface; raised rooms use a diamond silhouette.
        using var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        var stone = new Color("314449"); var brass = new Color("ac9059");
        var dark = new Color("586967"); var light = new Color("ffda85"); var visited = new Color("3d4a4a");
        void Tri(Vector3 a, Vector3 b, Vector3 c, Color tint) { var n = (c - a).Cross(b - a).Normalized(); foreach (var p in new[] { a, b, c }) { st.SetColor(tint); st.SetNormal(n); st.AddVertex(p); } }
        void Pad(Vector2 center, float y, float rx, float rz, float h, int sides, Color color, float phase = 0)
        {
            Vector3 Point(int i, float scale, float height) { float a = i * Mathf.Tau / sides + phase; return new(center.X + rx * scale * Mathf.Cos(a), height, center.Y + rz * scale * Mathf.Sin(a)); }
            for (int i = 0; i < sides; ++i)
            {
                var a = Point(i, 1, y); var b = Point(i + 1, 1, y); var c = Point(i, .88f, y + h); var d = Point(i + 1, .88f, y + h);
                Tri(new(center.X, y + h, center.Y), c, d, color); Tri(a, b, c, color.Darkened(.22f)); Tri(b, d, c, color.Darkened(.22f));
            }
        }
        Pad(new(0, .05f), 0, .91f, .64f, .12f, 8, stone);
        foreach (var (from, to) in layout.Passages)
        {
            var a = layout.Chambers[from]; var b = layout.Chambers[to]; var d = (b - a).Orthogonal().Normalized() * .016f;
            Vector3 P(Vector2 p) => new(p.X, .126f, p.Y); Tri(P(a + d), P(b + d), P(b - d), brass); Tri(P(a + d), P(b - d), P(a - d), brass);
        }
        var visitedRooms = room > 0 ? Ancestors(kind, room) : new HashSet<int>();
        for (int i = 0; i < layout.Chambers.Length; i++)
        {
            bool selected = i + 1 == room;
            bool done = visitedRooms.Contains(i);
            Pad(layout.Chambers[i], .13f, selected ? .115f : .079f, selected ? .095f : .067f, selected ? .16f : .037f, 4,
                selected ? light : done ? visited : dark);
        }
        var mesh = st.Commit(); mesh.SurfaceSetMaterial(0, new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .8f, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
        node.AddChild(new MeshInstance3D { Name = "Relief", Mesh = mesh });
        if (room >= 1 && room <= layout.Chambers.Length)
        {
            var at = layout.Chambers[room - 1];
            var arrow = new Node3D { Name = "DungeonArrow", Position = new(at.X, .55f, at.Y) };
            var gold = new StandardMaterial3D
            {
                AlbedoColor = new Color("ffda85"), EmissionEnabled = true,
                Emission = new Color("ff9528"), EmissionEnergyMultiplier = .9f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            };
            var shaft = new MeshInstance3D
            {
                Name = "Shaft", MaterialOverride = gold,
                Mesh = new CylinderMesh { TopRadius = .028f, BottomRadius = .028f, Height = .16f, RadialSegments = 8 },
                Position = new(0, .08f, 0),
            };
            var head = new MeshInstance3D
            {
                Name = "Head", MaterialOverride = gold,
                Mesh = new CylinderMesh { TopRadius = .085f, BottomRadius = 0f, Height = .13f, RadialSegments = 4 },
                Position = new(0, -.065f, 0),
            };
            arrow.AddChild(shaft);
            arrow.AddChild(head);
            node.AddChild(arrow);
        }
        return node;
    }
}
