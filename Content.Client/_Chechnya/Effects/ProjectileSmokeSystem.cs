using System.Numerics;
using Content.Shared.Projectiles;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;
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
    private const float BulletPuffLifetime = 0.13f;
    private const float VogPuffLifetime = 0.30f;
    private const float BulletStepDist = 0.26f;
    private const float VogStepDist = 0.22f;
    private const int MaxPuffs = 180;

    private readonly IEntityManager _entMan;
    private readonly SharedTransformSystem _transform;
    private readonly IGameTiming _timing;
    private readonly IRobustRandom _random;
    private readonly Texture _wispTexture;

    private readonly Dictionary<EntityUid, Vector2> _lastPos = new();
    private readonly List<WakePuff> _puffs = new(MaxPuffs);
    private readonly HashSet<EntityUid> _activeProjectiles = new();
    private readonly List<EntityUid> _staleProjectiles = new();

    private struct WakePuff
    {
        public MapId MapId;
        public Vector2 Position;
        public Vector2 Drift;
        public float Angle;
        public float CreatedAt;
        public float Lifetime;
        public float StartSize;
        public float EndSize;
        public float BaseAlpha;
    }

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public ProjectileSmokeOverlay(IEntityManager entMan)
    {
        _entMan = entMan;
        _transform = entMan.System<SharedTransformSystem>();
        _timing = IoCManager.Resolve<IGameTiming>();
        _random = IoCManager.Resolve<IRobustRandom>();
        var cache = IoCManager.Resolve<IResourceCache>();
        _wispTexture = cache.GetResource<TextureResource>("/Textures/_Chechnya/Effects/air_wisp.png").Texture;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var now = (float) _timing.CurTime.TotalSeconds;
        var dt = args.DeltaSeconds;

        for (var i = _puffs.Count - 1; i >= 0; i--)
        {
            var puff = _puffs[i];
            if (now - puff.CreatedAt >= puff.Lifetime)
            {
                _puffs.RemoveAt(i);
                continue;
            }

            puff.Position += puff.Drift * dt;
            puff.Drift *= MathF.Max(0f, 1f - dt * 5f);
            _puffs[i] = puff;
        }

        _activeProjectiles.Clear();
        var query = _entMan.EntityQueryEnumerator<ProjectileComponent, TransformComponent, PhysicsComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out var physics, out var meta))
        {
            var vel = physics.LinearVelocity;
            if (vel.LengthSquared() < 16f)
                continue;

            _activeProjectiles.Add(uid);
            var mapCoords = _transform.GetMapCoordinates(uid, xform);
            if (!_lastPos.TryGetValue(uid, out var prevPos))
            {
                _lastPos[uid] = mapCoords.Position;
                continue;
            }

            var delta = mapCoords.Position - prevPos;
            var dist = delta.Length();
            var protoId = meta.EntityPrototype?.ID ?? string.Empty;
            var isVog = protoId.Contains("VOG", StringComparison.OrdinalIgnoreCase) ||
                        protoId.Contains("VDG", StringComparison.OrdinalIgnoreCase);

            var stepDist = isVog ? VogStepDist : BulletStepDist;
            if (dist < stepDist)
                continue;

            var dir = delta / dist;
            var perp = new Vector2(-dir.Y, dir.X);
            var angle = MathF.Atan2(dir.Y, dir.X);
            var steps = Math.Min(3, (int) (dist / stepDist));

            for (var s = 1; s <= steps; s++)
            {
                if (_puffs.Count >= MaxPuffs)
                    _puffs.RemoveAt(0);

                var frac = s / (float) steps;
                var pos = prevPos + delta * frac;
                var forwardSpd = isVog ? 0.9f : 1.5f;
                var sideJitter = _random.NextFloat(-0.35f, 0.35f);

                _puffs.Add(new WakePuff
                {
                    MapId = mapCoords.MapId,
                    Position = pos,
                    Drift = dir * forwardSpd + perp * sideJitter,
                    Angle = angle + _random.NextFloat(-0.25f, 0.25f),
                    CreatedAt = now,
                    Lifetime = isVog ? VogPuffLifetime : BulletPuffLifetime,
                    StartSize = isVog ? 0.14f : 0.06f,
                    EndSize = isVog ? 0.46f : 0.22f,
                    BaseAlpha = isVog ? 0.22f : 0.085f
                });
            }

            _lastPos[uid] = mapCoords.Position;
        }

        if (_lastPos.Count > _activeProjectiles.Count)
        {
            _staleProjectiles.Clear();
            foreach (var key in _lastPos.Keys)
            {
                if (!_activeProjectiles.Contains(key))
                    _staleProjectiles.Add(key);
            }

            foreach (var key in _staleProjectiles)
                _lastPos.Remove(key);
        }
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_puffs.Count == 0)
            return;

        var handle = args.WorldHandle;
        var now = (float) _timing.CurTime.TotalSeconds;
        var bounds = args.WorldBounds.Enlarged(1f);
        var drewAny = false;

        foreach (var puff in _puffs)
        {
            if (puff.MapId != args.MapId || !bounds.Contains(puff.Position))
                continue;

            var t = (now - puff.CreatedAt) / puff.Lifetime;
            if (t >= 1f || t < 0f)
                continue;

            var ease = 1f - (1f - t) * (1f - t);
            var size = MathHelper.Lerp(puff.StartSize, puff.EndSize, ease);
            var alpha = puff.BaseAlpha * (1f - t) * (1f - t * 0.5f);
            var col = new Color(0.90f, 0.93f, 0.96f, alpha);

            var rot = Matrix3x2.CreateRotation(puff.Angle);
            var trans = Matrix3x2.CreateTranslation(puff.Position);
            handle.SetTransform(rot * trans);
            handle.DrawTextureRect(_wispTexture, new Box2(-size * 0.7f, -size * 0.42f, size * 0.7f, size * 0.42f), col);
            drewAny = true;
        }

        if (drewAny)
            handle.SetTransform(Matrix3x2.Identity);
    }
}
