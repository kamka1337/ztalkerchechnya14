using System.Numerics;
using Content.Shared.Projectiles;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Client._Chechnya.Effects;

public sealed class ProjectileSmokeSystem : EntitySystem
{
    [Dependency] private readonly IOverlayManager _overlayManager = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlayManager.AddOverlay(new ProjectileSmokeOverlay(EntityManager));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlayManager.RemoveOverlay<ProjectileSmokeOverlay>();
    }
}

public sealed class ProjectileSmokeOverlay : Overlay
{
    private const float BulletTrailLifetime = 0.28f;
    private const float VogTrailLifetime = 0.65f;
    private const float MinSampleDistanceSq = 0.25f * 0.25f;
    private const int MaxTrailSegments = 350;

    private readonly IEntityManager _entMan;
    private readonly SharedTransformSystem _transform;
    private readonly IGameTiming _timing;

    private readonly Dictionary<EntityUid, Vector2> _lastPos = new();
    private readonly List<TrailSegment> _segments = new();

    private struct TrailSegment
    {
        public MapId MapId;
        public Vector2 Start;
        public Vector2 End;
        public float CreatedAt;
        public float Lifetime;
        public bool IsVog;
    }

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public ProjectileSmokeOverlay(IEntityManager entMan)
    {
        _entMan = entMan;
        _transform = entMan.System<SharedTransformSystem>();
        _timing = IoCManager.Resolve<IGameTiming>();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var now = (float) _timing.CurTime.TotalSeconds;

        for (var i = _segments.Count - 1; i >= 0; i--)
        {
            if (now - _segments[i].CreatedAt >= _segments[i].Lifetime)
                _segments.RemoveAt(i);
        }

        var active = new HashSet<EntityUid>();
        var query = _entMan.EntityQueryEnumerator<ProjectileComponent, TransformComponent, PhysicsComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out var physics, out var meta))
        {
            if (physics.LinearVelocity.LengthSquared() < 16f)
                continue;

            active.Add(uid);
            var mapCoords = _transform.GetMapCoordinates(uid, xform);
            if (!_lastPos.TryGetValue(uid, out var prevPos))
            {
                _lastPos[uid] = mapCoords.Position;
                continue;
            }

            if ((mapCoords.Position - prevPos).LengthSquared() < MinSampleDistanceSq)
                continue;

            _lastPos[uid] = mapCoords.Position;
            var protoId = meta.EntityPrototype?.ID ?? string.Empty;
            var isVog = protoId.Contains("VOG", StringComparison.OrdinalIgnoreCase) ||
                        protoId.Contains("VDG", StringComparison.OrdinalIgnoreCase);

            if (_segments.Count >= MaxTrailSegments)
                _segments.RemoveAt(0);

            _segments.Add(new TrailSegment
            {
                MapId = mapCoords.MapId,
                Start = prevPos,
                End = mapCoords.Position,
                CreatedAt = now,
                Lifetime = isVog ? VogTrailLifetime : BulletTrailLifetime,
                IsVog = isVog
            });
        }

        if (_lastPos.Count > active.Count)
        {
            var toRemove = new List<EntityUid>();
            foreach (var key in _lastPos.Keys)
            {
                if (!active.Contains(key))
                    toRemove.Add(key);
            }

            foreach (var key in toRemove)
                _lastPos.Remove(key);
        }
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_segments.Count == 0)
            return;

        var handle = args.WorldHandle;
        var now = (float) _timing.CurTime.TotalSeconds;

        foreach (var seg in _segments)
        {
            if (seg.MapId != args.MapId)
                continue;

            var t = (now - seg.CreatedAt) / seg.Lifetime;
            if (t >= 1f || t < 0f)
                continue;

            var alpha = (1f - t) * (seg.IsVog ? 0.36f : 0.16f);
            var col = seg.IsVog
                ? new Color(0.88f, 0.90f, 0.92f, alpha)
                : new Color(0.82f, 0.84f, 0.86f, alpha);

            handle.DrawLine(seg.Start, seg.End, col);

            if (seg.IsVog)
            {
                var mid = (seg.Start + seg.End) * 0.5f;
                handle.DrawCircle(mid, 0.09f + t * 0.14f, col.WithAlpha(alpha * 0.45f));
            }
        }
    }
}
