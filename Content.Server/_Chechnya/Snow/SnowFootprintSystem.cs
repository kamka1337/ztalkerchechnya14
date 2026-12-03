using System.Numerics;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server._Chechnya.Snow;

public sealed class SnowFootprintSystem : EntitySystem
{
    private const float CheckIntervalSeconds = 0.18f;
    private const float StepDistance = 0.72f;
    private const float SideOffset = 0.13f;

    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly TurfSystem _turf = default!;

    private readonly Dictionary<EntityUid, Vector2> _lastPositions = new();
    private readonly Dictionary<EntityUid, bool> _leftStep = new();
    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _lastPositions.Clear();
        _leftStep.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < CheckIntervalSeconds)
            return;

        _accumulator = 0f;
        var stepDistSq = StepDistance * StepDistance;

        var query = EntityQueryEnumerator<HumanoidAppearanceComponent, MobStateComponent, TransformComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out _, out var mobState, out var xform, out var physics))
        {
            if (mobState.CurrentState != MobState.Alive)
                continue;

            var vel = physics.LinearVelocity;
            if (vel.LengthSquared() < 1.0f)
                continue;

            if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
                continue;

            var mapCoords = _transform.GetMapCoordinates(uid, xform);
            if (_lastPositions.TryGetValue(uid, out var lastPos) &&
                (mapCoords.Position - lastPos).LengthSquared() < stepDistSq)
            {
                continue;
            }

            if (!_map.TryGetTileRef(gridUid, grid, xform.Coordinates, out var tileRef))
                continue;

            var tileDef = _turf.GetContentTileDefinition(tileRef);
            if (!tileDef.ID.Contains("Snow", StringComparison.OrdinalIgnoreCase))
                continue;

            _lastPositions[uid] = mapCoords.Position;
            var isLeft = !_leftStep.GetValueOrDefault(uid);
            _leftStep[uid] = isLeft;

            var dir = vel.Normalized();
            var perp = new Vector2(-dir.Y, dir.X) * (isLeft ? SideOffset : -SideOffset);
            var spawnCoords = new MapCoordinates(mapCoords.Position + perp, mapCoords.MapId);

            var footprint = Spawn("ChechnyaSnowFootprint", spawnCoords);
            _transform.SetLocalRotation(footprint, vel.ToAngle());
        }
    }
}
