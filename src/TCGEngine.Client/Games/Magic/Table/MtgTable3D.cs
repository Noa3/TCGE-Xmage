// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The table body of the TCGE MTG look ("the dawn atlas"): a slate plate under the engraved surface, a copper rim with its
/// profile, slate corner blocks with upright stone lamps, the basin in the middle and dark rock ground round it.
/// Contains no game objects and no rules: cards, zones and every answer of the surface stay where the shared table has them.
/// </summary>
/// <remarks>
/// <b>Finished assets.</b> The pieces are models (<c>Assets/MtgTable</c>, made by <c>tools/Art/MtgEdition/table.py</c>); this class
/// only lays them along the outline of the table that is shown: the 22 x 14 two-seat plate, or the polygon of a shared table
/// (<see cref="TableGeometry.Outline"/>). Nothing here moves, so reduced motion has nothing to stop.
/// </remarks>
public partial class MtgTable3D : Node3D
{
    private const string Folder = "res://Assets/MtgTable/";
    private static readonly Color LampLight = new("ffc08a");
    private int? _sides;
    private int _quality = -1;
    private readonly List<OmniLight3D> _lamps = [];
    private readonly List<GeometryInstance3D> _casters = [];

    /// <summary>Lays the table out for <paramref name="sides"/> seats round a polygon, or the two-seat plate when 0.</summary>
    public void Configure(int sides, int quality)
    {
        if (_sides != sides)
        {
            _sides = sides;
            foreach (var child in GetChildren()) { RemoveChild(child); child.QueueFree(); }
            _lamps.Clear(); _casters.Clear();
            Build(sides);
            _quality = -1;
        }
        if (_quality == quality) return;
        _quality = quality;
        // Lamps light the rim and the corners only; their shadows are left out at every quality to keep the table's cost.
        foreach (var lamp in _lamps) { lamp.LightEnergy = quality == 0 ? 1.1f : 1.8f; lamp.OmniRange = quality == 0 ? 3.2f : 4.4f; }
        var shadows = quality == 0 ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
        foreach (var caster in _casters) caster.CastShadow = shadows;
    }

    private void Build(int sides)
    {
        Add("ground", Vector3.Zero, 0, Vector3.One, false);
        Vector2[] outline;
        if (sides == 0)
        {
            Add("body2", Vector3.Zero, 0, Vector3.One, true);
            outline = [new(11, 7), new(-11, 7), new(-11, -7), new(11, -7)];
        }
        else outline = TableGeometry.Outline(sides).Select(p => new Vector2(p.X, p.Y)).ToArray();
        var centre = outline.Aggregate(Vector2.Zero, (sum, p) => sum + p) / outline.Length;
        for (var i = 0; i < outline.Length; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Length]);
            var middle = (a + b) * .5f;
            var along = b - a;
            var outward = new Vector2(along.Y, -along.X).Normalized();
            if (outward.Dot(middle - centre) < 0) outward = -outward;
            // The moulding's inner face lies on the plate's edge, its profile turned outward.
            Add("rim", new Vector3(middle.X, 0, middle.Y), Mathf.Atan2(outward.X, outward.Y), new Vector3(along.Length() + .3f, 1, 1), true);
        }
        foreach (var corner in outline)
        {
            var away = (corner - centre).Normalized();
            var at = corner + away * .42f;
            var yaw = Mathf.Atan2(away.X, away.Y);
            Add("corner", new Vector3(at.X, 0, at.Y), yaw, Vector3.One, true);
            var light = Add("lamp", new Vector3(at.X, .44f, at.Y), yaw, Vector3.One * 1.05f, true);
            // The glass glows in the lamp's own warm light; the glTF's emission arrives without its strength.
            if (light.FindChild("Glass*", true, false) is MeshInstance3D glass) glass.MaterialOverride = Glow;
            var lamp = new OmniLight3D { Name = "Lamp", Position = new Vector3(at.X, 1.5f, at.Y), LightColor = LampLight,
                ShadowEnabled = false, LightSpecular = .5f, OmniAttenuation = 1.4f };
            AddChild(lamp); _lamps.Add(lamp);
        }
        Add("basin", new Vector3(0, .002f, 0), 0, Vector3.One, false);
    }

    private static readonly StandardMaterial3D Glow = new()
    {
        AlbedoColor = new Color("ffd2a6"), EmissionEnabled = true, Emission = LampLight, EmissionEnergyMultiplier = 2.6f, Roughness = .2f,
    };

    private Node3D Add(string model, Vector3 position, float yaw, Vector3 scale, bool casts)
    {
        var piece = GD.Load<PackedScene>(Folder + model + ".glb").Instantiate<Node3D>();
        piece.Name = model; piece.Position = position; piece.Rotation = new Vector3(0, yaw, 0); piece.Scale = scale;
        AddChild(piece);
        foreach (var mesh in piece.FindChildren("*", "GeometryInstance3D", true, false).OfType<GeometryInstance3D>())
        {
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            if (casts) _casters.Add(mesh);
        }
        return piece;
    }
}
