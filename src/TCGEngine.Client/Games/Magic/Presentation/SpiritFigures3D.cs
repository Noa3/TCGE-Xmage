// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>Bounded optional archetypes; authorization never comes from the model or a retained printed identity.</summary>
public partial class SpiritFigures3D : Node3D
{
    private const string ScenePath = "res://Scenes/Match/SpiritTopper.tscn";
    private const string GolemScenePath = "res://Scenes/Match/GolemTopper.tscn";
    private const string ThopterScenePath = "res://Scenes/Match/ThopterTopper.tscn";
    private const string SolarScenePath = "res://Scenes/Match/SolRingAlpha.tscn";
    private const int ProjectionLimit = 256;
    // Includes the contracted GLB envelope and the saved idle animation's full excursion.
    private static readonly Aabb Envelope = new(new(-.4f, -.001f, -.4f), new(.8f, 1.002f, .8f));
    private sealed class Figure(CardActor3D actor, Node3D root, AnimationPlayer? animation, string archetype, Aabb bounds, bool grounded)
    {
        public readonly string Archetype = archetype;
        // A printing-bound model stands on its own card's artwork instead of riding the card as a topper.
        public readonly bool Grounded = grounded;
        public readonly CardActor3D Actor = actor;
        public readonly Node3D Root = root;
        public readonly AnimationPlayer? Animation = animation;
        public readonly Aabb Bounds = bounds;
        public bool? Animated;
    }
    private sealed class Obstacle
    {
        public CardActor3D? Actor;
        public readonly Vector2[] Quad = new Vector2[4];
    }
    private readonly Dictionary<CardInstanceId, Figure> _figures = new();
    private readonly List<CardInstanceId> _retired = new(6);
    private readonly List<Obstacle> _obstacles = new();
    private IReadOnlyDictionary<CardInstanceId, CardActor3D>? _actors;
    private PackedScene? _scene;
    private PackedScene? _golemScene;
    private PackedScene? _thopterScene;
    // Printing-bound object models (the Alpha Sol Ring and CardMiniatureCatalog entries), by model key.
    private readonly Dictionary<string, PackedScene> _objectScenes = new();
    private readonly Dictionary<string, Aabb> _objectBounds = new();
    private bool _reducedMotion;
    private int _seatSides = 2;
    private int _obstacleCount;
    public int ActiveCount => _figures.Count;
    public int TotalInstantiated { get; private set; }

    public override void _Ready() => SetProcess(false);

    public void Apply(PlayerView? view, string? gameId, bool enabled, int quality, bool reducedMotion,
        IReadOnlyDictionary<CardInstanceId, CardActor3D> actors)
    {
        _reducedMotion = reducedMotion;
        _seatSides = Math.Clamp(view?.Players.Count ?? 2, 2, 6);
        var selected = view is null ? Array.Empty<CardInstanceId>() : SpiritFigurePolicy.Select(view, gameId, enabled, quality);
        var archetypes = view?.AllKnownCards.Where(card => selected.Contains(card.Id))
            .ToDictionary(card => card.Id, card => SpiritFigurePolicy.ModelKey(card)!) ?? new Dictionary<CardInstanceId, string>();
        _retired.Clear();
        foreach (var pair in _figures)
            if (!selected.Contains(pair.Key) || !actors.TryGetValue(pair.Key, out var actor)
                || !ReferenceEquals(actor, pair.Value.Actor) || pair.Value.Archetype != archetypes[pair.Key]
                || !CanPresent(actor, pair.Key, pair.Value.Archetype)) _retired.Add(pair.Key);
        foreach (var id in _retired) Retire(id);
        foreach (var id in selected)
        {
            var archetype = archetypes[id];
            if (_figures.ContainsKey(id) || !actors.TryGetValue(id, out var actor) || !CanPresent(actor, id, archetype)) continue;
            // Own the wrapper we dispose; another match/controller may still use the cached resource.
            // External GLB meshes remain shared by the normal dependency cache.
            var template = archetype switch {
                "golem" => _golemScene ??= ResourceLoader.Load<PackedScene>(GolemScenePath, cacheMode: ResourceLoader.CacheMode.Ignore),
                "thopter" => _thopterScene ??= ResourceLoader.Load<PackedScene>(ThopterScenePath, cacheMode: ResourceLoader.CacheMode.Ignore),
                "spirit" => _scene ??= ResourceLoader.Load<PackedScene>(ScenePath, cacheMode: ResourceLoader.CacheMode.Ignore),
                _ when SpiritFigurePolicy.IsPrintingBound(archetype) => ObjectScene(archetype),
                _ => throw new InvalidOperationException("Unsupported miniature archetype"),
            };
            var root = template.Instantiate<Node3D>(); root.Name = "Spirit" + id.Value; root.Visible = false;
            AddChild(root);
            var grounded = SpiritFigurePolicy.IsPrintingBound(archetype);
            var animation = grounded ? null : root.GetNode<AnimationPlayer>("AnimationPlayer");
            animation?.Play("idle"); animation?.Advance(0);
            // Rotating the studio pose upright requires two transforms. Rotating a mesh AABB
            // inflates its empty corners and can falsely cover text when the card taps. Measure
            // the actual saved surfaces (including the corona plane) once per loaded template.
            var measure = grounded && !_objectBounds.ContainsKey(archetype);
            Aabb? measured = null;
            foreach (var mesh in root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            {
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                if (!measure) continue;
                var transform = root.GlobalTransform.AffineInverse() * mesh.GlobalTransform;
                foreach (var vertex in mesh.Mesh.GetFaces())
                {
                    var p = transform * vertex;
                    measured = measured?.Expand(p) ?? new Aabb(p, Vector3.Zero);
                }
            }
            if (measured is { } size) _objectBounds[archetype] = size;
            _figures.Add(id, new Figure(actor, root, animation, archetype,
                grounded ? _objectBounds.GetValueOrDefault(archetype) : Envelope, grounded));
            TotalInstantiated++;
        }
        _actors = ActiveCount > 0 ? actors : null;
        SetProcess(ActiveCount > 0);
        if (ActiveCount == 0) { ReleaseObstacles(0); ReleaseAsset(); }
        else _Process(0);
    }

    public override void _Process(double delta)
    {
        _retired.Clear();
        foreach (var pair in _figures)
        {
            var figure = pair.Value;
            if (!CanPresent(figure.Actor, pair.Key, figure.Archetype) || !IsInstanceValid(figure.Root) || figure.Root.IsQueuedForDeletion()
                || !figure.Root.IsInsideTree() || figure.Root.GetParent() != this || (figure.Animation is not null && !OwnsAnimation(figure))
                || _actors is null || !_actors.TryGetValue(pair.Key, out var actor) || !ReferenceEquals(actor, figure.Actor))
            { _retired.Add(pair.Key); continue; }
            if (figure.Grounded) continue; // Registered to the current printing below.
            figure.Root.GlobalTransform = actor.GlobalTransform * actor.CombatPose
                // Full cards have a shorter illustration window, not a taller model allowance.
                // Preserve the compact silhouette and lift its full-card anchor into the artwork.
                * new Transform3D(Basis.Identity.Scaled(Vector3.One * .3f),
                    new Vector3(0, .18f, actor.DisplayMode == CardDisplayMode.Compact ? .04f : -.14f));
        }
        foreach (var id in _retired) Retire(id);
        if (ActiveCount == 0)
        {
            _actors = null; ReleaseObstacles(0); ReleaseAsset(); SetProcess(false); return;
        }
        var camera = GetViewport().GetCamera3D();
        var usable = camera is not null && IsInstanceValid(camera) && !camera.IsQueuedForDeletion()
            && _actors is not null && _actors.Count <= ProjectionLimit && BuildObstacles(camera);
        if (!usable) ReleaseObstacles(0);
        foreach (var figure in _figures.Values)
        {
            figure.Root.Visible = usable && ClearProjection(figure, camera!);
            if (figure.Animation is null) continue;
            var animate = figure.Root.Visible && !_reducedMotion;
            if (figure.Animated == animate) continue;
            figure.Animated = animate;
            if (animate) figure.Animation.Play("idle");
            else { figure.Animation.Pause(); figure.Animation.Seek(0, true); }
        }
    }

    private static bool LiveGeometry(CardActor3D actor) => IsInstanceValid(actor) && !actor.IsQueuedForDeletion()
        && actor.IsInsideTree() && actor.IsVisibleInTree();
    private static bool CanPresent(CardActor3D actor, CardInstanceId id, string archetype) => LiveGeometry(actor) && actor.CardId == id
        && actor.IsRevealed && actor.PresentedCard?.Id == id && SpiritFigurePolicy.ModelKey(actor.PresentedCard) == archetype;

    private static bool OwnsAnimation(Figure figure) => figure.Animation is not null && IsInstanceValid(figure.Animation)
        && !figure.Animation.IsQueuedForDeletion() && figure.Animation.IsInsideTree()
        && figure.Animation.GetParent() == figure.Root;

    private bool BuildObstacles(Camera3D camera)
    {
        var used = 0;
        Span<Vector3> corners = stackalloc Vector3[4];
        foreach (var actor in _actors!.Values)
        {
            // Protect face-down neighbours identically, without looking up their identities.
            if (!LiveGeometry(actor)) continue;
            actor.CopyHitCorners(corners); var transform = actor.GlobalTransform;
            if (_obstacles.Count == used) _obstacles.Add(new Obstacle());
            var obstacle = _obstacles[used++]; obstacle.Actor = actor;
            for (var i = 0; i < 4; i++)
            {
                var point = transform * corners[i];
                if (camera.IsPositionBehind(point)) { ReleaseObstacles(0); return false; }
                var projected = camera.UnprojectPosition(point);
                if (!float.IsFinite(projected.X) || !float.IsFinite(projected.Y)) { ReleaseObstacles(0); return false; }
                obstacle.Quad[i] = projected;
            }
        }
        ReleaseObstacles(used); return true;
    }

    private bool ClearProjection(Figure figure, Camera3D camera)
    {
        if (figure.Grounded) return FitOnArtwork(figure, camera);
        if (ClearProjectionAtCurrentPose(figure, camera)) return true;
        // Keep the centered composition when it clears current gameplay information.
        // A Full keyword strip spans the artwork, so its two fallback positions sit
        // just outside the card edges instead. Every candidate retains all clearance checks.
        if (!figure.Actor.FaceSurface.LiveBadgeProtectionBounds.HasArea()) return false;
        var centered = figure.Root.GlobalTransform;
        var source = figure.Actor.GlobalTransform * figure.Actor.CombatPose;
        var lateral = figure.Actor.DisplayMode == CardDisplayMode.Full && figure.Actor.PresentedCard?.Keywords.Count > 0
            ? figure.Actor.Footprint.X / 2 + .15f : .24f;
        for (var candidate = 0; candidate < 2; candidate++)
        {
            var offset = source.Basis * new Vector3(candidate == 0 ? -lateral : lateral, 0, 0);
            figure.Root.GlobalPosition = centered.Origin + offset;
            if (ClearProjectionAtCurrentPose(figure, camera)) return true;
        }
        figure.Root.GlobalTransform = centered;
        return false;
    }

    // Place the *projected volume*, not just the toes, inside an unoccupied part of the art.
    // Work in the actual face plane so tap, hover, combat pose and seat scale all compose.
    private bool FitOnArtwork(Figure figure, Camera3D camera)
    {
        var actor = figure.Actor;
        var face = actor.FaceSurface;
        // A printed illustration can extend below the lower band reserved by the live card.
        var art = face.MiniatureArtwork.Intersection(new Rect2(0, 0, face.RenderSize.X, LowerDetailsStart(actor)));
        if (!art.HasArea() || !figure.Bounds.HasVolume()) return false;
        var faceTransform = actor.FaceGeometry.GlobalTransform;
        var units = ((PlaneMesh)actor.FaceGeometry.Mesh).Size / face.RenderSize;
        var eye = faceTransform.AffineInverse() * camera.GetCameraTransform();
        var ortho = camera.Projection == Camera3D.ProjectionType.Orthogonal;
        var model = figure.Bounds;
        if (figure.Archetype == SpiritFigurePolicy.SolarPrint && face.SolarRegistration(out var anchor, out var diameter))
        {
            // Centre the raised emitter on the camera ray through the painted sun. Never move a
            // registered model to a different part of the print just to get around a badge.
            var scale = diameter * units.X / 2f;
            var floor = (anchor - face.RenderSize * .5f) * units;
            var ray = ortho ? eye.Basis.Z : eye.Origin - new Vector3(floor.X, 0, floor.Y);
            if (ray.Y <= .001f || scale <= 0) return false;
            var origin = new Vector3(floor.X, 0, floor.Y) + new Vector3(ray.X, 0, ray.Z) * (.26f * scale / ray.Y);
            var mount = faceTransform * new Transform3D(Basis.Identity.Scaled(Vector3.One * scale), origin);
            if (!TryProjectedBounds(mount, model, camera, out var bounds) || !ClearsOwnDetails(actor, camera, bounds)
                || !ClearsNeighbours(actor, bounds)) return false;
            figure.Root.GlobalTransform = mount; return true;
        }
        // Object models look across the table from their own seat; fit the turned footprint.
        var yaw = Facing(faceTransform);
        model = Turned(model, yaw);
        var extent = new Vector2(model.Size.X, model.Size.Z);
        float best = 0;
        var pose = Transform3D.Identity;

        void TryWindow(Rect2 pixels)
        {
            pixels = pixels.Grow(-3); // Leave a face-pixel gutter even with antialiasing.
            if (!pixels.HasArea()) return;
            var size = pixels.Size * units;
            var center = (pixels.GetCenter() - face.RenderSize * .5f) * units;
            var towardEye = ortho ? eye.Basis.Z : eye.Origin - new Vector3(center.X, 0, center.Y);
            if (towardEye.Y <= .001f) return;
            var slope = new Vector2(towardEye.X, towardEye.Z) / towardEye.Y;
            // A raised corner projects farther across the face than its footprint. In perspective
            // its magnification is eyeHeight / (eyeHeight - scaledHeight); solve for scale.
            var span = extent + model.Size.Y * (slope.Abs() + (ortho ? Vector2.Zero : size / towardEye.Y));
            var scale = Math.Min(.52f, Math.Min(size.X / span.X, size.Y / span.Y));
            for (int attempt = 0; attempt < 2 && scale > best && scale >= .065f; attempt++, scale *= .72f)
            {
                var mid = model.GetCenter();
                var foot = center + scale * (slope * (.5f * model.Size.Y) - new Vector2(mid.X, mid.Z));
                var mount = faceTransform * new Transform3D(yaw.Scaled(Vector3.One * scale),
                    new Vector3(foot.X, -model.Position.Y * scale, foot.Y));
                if (!TryProjectedBounds(mount, figure.Bounds, camera, out var bounds)
                    || !ClearsOwnDetails(actor, camera, bounds) || !ClearsNeighbours(actor, bounds)) continue;
                best = scale; pose = mount; break;
            }
        }

        var badge = art.Intersection(face.LiveBadgeProtectionBounds);
        if (!badge.HasArea()) TryWindow(art);
        else
        {
            // Try the largest viable complete on-art window. Never park beside the card.
            TryWindow(new Rect2(art.Position.X, badge.End.Y, art.Size.X, art.End.Y - badge.End.Y));
            TryWindow(new Rect2(art.Position.X, art.Position.Y, art.Size.X, badge.Position.Y - art.Position.Y));
            TryWindow(new Rect2(art.Position.X, art.Position.Y, badge.Position.X - art.Position.X, art.Size.Y));
            TryWindow(new Rect2(badge.End.X, art.Position.Y, art.End.X - badge.End.X, art.Size.Y));
        }
        if (best == 0) return false;
        figure.Root.GlobalTransform = pose;
        return true;
    }

    // Seats sit on a regular polygon around the table centre with the viewer's at +Z (TableGeometry); a duel
    // is the two-sided case. Snapping the card's bearing to its seat's axis keeps a row of models parallel,
    // looking straight at the opponent, however a face is drawn for the viewer.
    private Basis Facing(Transform3D face)
    {
        var p = ToLocal(face.Origin);
        if (p.X * p.X + p.Z * p.Z < 1e-6f) return Basis.Identity;
        var step = Mathf.Tau / _seatSides;
        var bearing = Mathf.Round(Mathf.Atan2(-p.X, p.Z) / step) * step;
        var across = face.Basis.Inverse() * (GlobalBasis * new Vector3(Mathf.Sin(bearing), 0, -Mathf.Cos(bearing)));
        return new Basis(Vector3.Up, Mathf.Atan2(-across.X, -across.Z));
    }

    private static Aabb Turned(Aabb box, Basis yaw)
    {
        var turned = new Aabb(yaw * box.Position, Vector3.Zero);
        for (var i = 1; i < 8; i++) turned = turned.Expand(yaw * (box.Position + box.Size * new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1)));
        return turned;
    }

    private bool ClearProjectionAtCurrentPose(Figure figure, Camera3D camera)
    {
        if (!TryProjectedBounds(figure.Root.GlobalTransform, figure.Bounds, camera, out var bounds)) return false;
        return ClearsOwnDetails(figure.Actor, camera, bounds) && ClearsNeighbours(figure.Actor, bounds);
    }

    private static bool TryProjectedBounds(Transform3D transform, Aabb envelope, Camera3D camera, out Rect2 bounds)
    {
        bounds = default;
        var low = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var high = new Vector2(float.NegativeInfinity, float.NegativeInfinity);

        for (var i = 0; i < 8; i++)
        {
            var point = transform * (envelope.Position + envelope.Size * new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1));
            if (camera.IsPositionBehind(point)) return false;
            var projected = camera.UnprojectPosition(point);
            if (!float.IsFinite(projected.X) || !float.IsFinite(projected.Y)) return false;
            low = low.Min(projected); high = high.Max(projected);
        }
        bounds = new Rect2(low, high - low).Grow(2);
        return true;
    }

    private bool ClearsNeighbours(CardActor3D actor, Rect2 bounds)
    {
        for (var i = 0; i < _obstacleCount; i++)
            if (!ReferenceEquals(_obstacles[i].Actor, actor) && ZoneBadgeGeometry.Intersects(_obstacles[i].Quad, bounds)) return false;
        return true;
    }

    private static float LowerDetailsStart(CardActor3D actor) => actor.DisplayMode == CardDisplayMode.Compact ? 164f : 167f;

    private static bool ClearsOwnDetails(CardActor3D actor, Camera3D camera, Rect2 bounds)
    {
        // An opposing seat or an interpolating camera can project the model onto its own
        // type/rules/stat block even when the title and every neighbouring card are clear.
        // Cull only the optional miniature; never move or redraw the authoritative card.
        var face = actor.FaceGeometry;
        var size = ((PlaneMesh)face.Mesh).Size;
        var top = -size.Y / 2 + size.Y * LowerDetailsStart(actor) / actor.FaceSurface.RenderSize.Y;
        Span<Vector3> corners = stackalloc Vector3[] {
            new(-size.X / 2, 0, top), new(size.X / 2, 0, top),
            new(size.X / 2, 0, size.Y / 2), new(-size.X / 2, 0, size.Y / 2),
        };
        Span<Vector2> projected = stackalloc Vector2[4];
        for (var i = 0; i < corners.Length; i++)
        {
            var point = face.ToGlobal(corners[i]);
            if (camera.IsPositionBehind(point)) return false;
            projected[i] = camera.UnprojectPosition(point);
        }
        if (ZoneBadgeGeometry.Intersects(projected, bounds)) return false;
        var surface = actor.FaceSurface;
        var badge = surface.LiveBadgeProtectionBounds;
        if (!badge.HasArea()) return true;
        Span<Vector2> pixels = stackalloc Vector2[] {
            badge.Position, badge.Position + new Vector2(badge.Size.X, 0),
            badge.End, badge.Position + new Vector2(0, badge.Size.Y),
        };
        for (var i = 0; i < pixels.Length; i++)
        {
            var point = face.ToGlobal(new Vector3((pixels[i].X / surface.RenderSize.X - .5f) * size.X, 0,
                (pixels[i].Y / surface.RenderSize.Y - .5f) * size.Y));
            if (camera.IsPositionBehind(point)) return false;
            projected[i] = camera.UnprojectPosition(point);
        }
        return !ZoneBadgeGeometry.Intersects(projected, bounds);
    }

    private void Retire(CardInstanceId id)
    {
        var figure = _figures[id]; _figures.Remove(id);
        if (!IsInstanceValid(figure.Root)) return;
        figure.Root.Hide();
        // A withdrawn player must not be called, nor may we stop a new owner's animation.
        if (OwnsAnimation(figure)) figure.Animation!.Stop();
        // A same-ID subtype replacement needs the stable child name in this very frame.
        if (figure.Root.GetParent() == this) RemoveChild(figure.Root);
        figure.Root.QueueFree();
    }
    private void ReleaseObstacles(int used)
    {
        for (var i = used; i < _obstacles.Count; i++) _obstacles[i].Actor = null;
        _obstacleCount = used;
    }
    private void ReleaseAsset()
    {
        _scene?.Dispose(); _scene = null; _golemScene?.Dispose(); _golemScene = null;
        _thopterScene?.Dispose(); _thopterScene = null;
        foreach (var scene in _objectScenes.Values) scene.Dispose();
        _objectScenes.Clear(); _objectBounds.Clear();
    }

    private PackedScene ObjectScene(string key)
    {
        if (_objectScenes.TryGetValue(key, out var scene)) return scene;
        var path = key == SpiritFigurePolicy.SolarPrint ? SolarScenePath : CardMiniatureCatalog.ScenePath(key)!;
        scene = ResourceLoader.Load<PackedScene>(path, cacheMode: ResourceLoader.CacheMode.Ignore);
        _objectScenes[key] = scene;
        return scene;
    }
    public void Clear()
    {
        foreach (var figure in _figures.Values)
            if (IsInstanceValid(figure.Root))
            {
                figure.Root.Hide();
                // Same-frame off/on or context replacement must not collide with a retiring stable child name.
                if (figure.Root.GetParent() == this) RemoveChild(figure.Root);
                figure.Root.QueueFree();
            }
        _figures.Clear(); _retired.Clear(); _actors = null; ReleaseObstacles(0); ReleaseAsset(); SetProcess(false);
    }
    public override void _ExitTree() => Clear();
}

public partial class CardFace
{
    internal bool SolarRegistration(out Vector2 anchor, out float diameter)
    {
        anchor = default; diameter = 0;
        if (CachedImage is not { } image || _artworkEntry?.ArtLayout != "normal") return false;
        // Mark Tedin's LEA 269: measured centre and outer white limb in the full portrait scan.
        var centre = new Vector2(.4913f, .2702f);
        if (DisplayMode == CardDisplayMode.Compact)
        {
            var target = new Rect2(12, 37, 216, 153);
            var size = image.GetSize(); var src = IllustrationSource(size, "normal", target);
            anchor = target.Position + (size * centre - src.Position) * target.Size / src.Size;
            diameter = target.Size.X * size.X * .361f / src.Size.X;
        }
        else
        {
            if (!PreservesPrintedLayout) return false;
            var bitmap = PrintedBitmapBounds; anchor = bitmap.Position + bitmap.Size * centre;
            diameter = bitmap.Size.X * .361f;
        }
        return true;
    }
    // The face owns the cache entry and the bitmap's letterboxing. Never query a printing store
    // by name from the miniature, or use a previous _Draw result during an artwork transition.
    internal Rect2 MiniatureArtwork
    {
        get
        {
            if (!Revealed || Card is null) return default;
            bool compact = DisplayMode == CardDisplayMode.Compact;
            if (HasCachedImage && _artworkEntry?.ArtLayout == "special") return default;
            if (compact)
            {
                // DrawCompact's illustration, cropped above the keyword strip or fallback status.
                var top = Card.IsToken ? 68 : 37;
                var bottom = HasCachedImage ? (Card.Keywords.Count > 0 ? 164 : 190)
                    : (Card.Keywords.Count > 0 ? 136 : 160);
                return new Rect2(12, top, 216, bottom - top);
            }
            if (!HasCachedImage)
            {
                var top = Card.IsToken ? 65 : 44;
                return new Rect2(15, top, 210, 128 - top); // stop before the local artwork-status label
            }
            if (!PreservesPrintedLayout) return default; // Unclassified bitmap: text position is unknown.
            var bitmap = PrintedBitmapBounds;
            // Conservative interior of the normal and full-art creature crops used by DrawIllustration;
            // inset the sides to also clear early printed frames (including the Alpha illustration).
            return new Rect2(bitmap.Position + bitmap.Size * new Vector2(.125f, .125f),
                bitmap.Size * new Vector2(.75f, .41f));
        }
    }
}
