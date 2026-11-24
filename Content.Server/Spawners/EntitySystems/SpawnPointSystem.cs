using Content.Server.GameTicking;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server.Spawners.EntitySystems;

public sealed class SpawnPointSystem : EntitySystem
{
    [Dependency] private readonly GameTicker _gameTicker = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly StationSystem _stationSystem = default!;
    [Dependency] private readonly StationSpawningSystem _stationSpawning = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<PlayerSpawningEvent>(OnPlayerSpawning);
    }

    private void OnPlayerSpawning(PlayerSpawningEvent args)
    {
        if (args.SpawnResult != null)
            return;

        // TODO: Cache all this if it ends up important.
        var points = EntityQueryEnumerator<SpawnPointComponent, TransformComponent, MetaDataComponent>();
        var jobSpecificPositions = new List<EntityCoordinates>();
        var factionLateJoinPositions = new List<EntityCoordinates>();
        var factionPositions = new List<EntityCoordinates>();
        var genericLateJoinPositions = new List<EntityCoordinates>();
        var possiblePositions = new List<EntityCoordinates>();

        var jobId = args.Job?.Id ?? string.Empty;
        var isRfJob = jobId.StartsWith("ChechnyaRF", StringComparison.OrdinalIgnoreCase);
        var isCriJob = jobId.StartsWith("ChechnyaCRI", StringComparison.OrdinalIgnoreCase);

        while (points.MoveNext(out var uid, out var spawnPoint, out var xform, out var meta))
        {
            if (args.Station != null && _stationSystem.GetOwningStation(uid, xform) is { } owning && owning != args.Station)
                continue;

            var protoId = meta.EntityPrototype?.ID ?? string.Empty;
            var isRfSpawner = protoId.Contains("ChechnyaRF", StringComparison.OrdinalIgnoreCase);
            var isCriSpawner = protoId.Contains("ChechnyaCRI", StringComparison.OrdinalIgnoreCase);

            // Strict faction separation: RF roles only on RF spawners, CRI roles only on CRI spawners
            if (isRfJob && isCriSpawner)
                continue;
            if (isCriJob && isRfSpawner)
                continue;

            if (args.Job != null && spawnPoint.Job == args.Job)
            {
                jobSpecificPositions.Add(xform.Coordinates);
            }

            if (spawnPoint.SpawnType == SpawnPointType.LateJoin)
            {
                if (isRfJob && isRfSpawner)
                    factionLateJoinPositions.Add(xform.Coordinates);
                else if (isCriJob && isCriSpawner)
                    factionLateJoinPositions.Add(xform.Coordinates);
                else if (!isRfJob && !isCriJob)
                    genericLateJoinPositions.Add(xform.Coordinates);
            }

            if ((isRfJob && isRfSpawner) || (isCriJob && isCriSpawner))
            {
                factionPositions.Add(xform.Coordinates);
            }

            if (_gameTicker.RunLevel != GameRunLevel.InRound &&
                spawnPoint.SpawnType == SpawnPointType.Job &&
                (args.Job == null || spawnPoint.Job == null || spawnPoint.Job == args.Job))
            {
                possiblePositions.Add(xform.Coordinates);
            }
        }

        if (isRfJob || isCriJob)
        {
            if (_gameTicker.RunLevel == GameRunLevel.InRound)
            {
                // On latejoin, spawn on the faction's latejoin spawners or job-specific spawner
                if (factionLateJoinPositions.Count > 0)
                {
                    possiblePositions.AddRange(factionLateJoinPositions);
                }

                if (jobSpecificPositions.Count > 0)
                {
                    possiblePositions.AddRange(jobSpecificPositions);
                }

                if (possiblePositions.Count == 0 && factionPositions.Count > 0)
                {
                    possiblePositions.AddRange(factionPositions);
                }
            }
            else
            {
                // Round start
                if (jobSpecificPositions.Count > 0)
                {
                    possiblePositions.AddRange(jobSpecificPositions);
                }
                else if (factionLateJoinPositions.Count > 0)
                {
                    possiblePositions.AddRange(factionLateJoinPositions);
                }
                else if (factionPositions.Count > 0)
                {
                    possiblePositions.AddRange(factionPositions);
                }
            }
        }
        else
        {
            // Job-specific spawners always take absolute priority
            if (jobSpecificPositions.Count > 0)
            {
                possiblePositions = jobSpecificPositions;
            }
            else if (_gameTicker.RunLevel == GameRunLevel.InRound && genericLateJoinPositions.Count > 0)
            {
                possiblePositions = genericLateJoinPositions;
            }
        }

        if (possiblePositions.Count == 0)
        {
            // Fallback 1: check if there are any spawn points on the station
            var stationPoints = EntityQueryEnumerator<SpawnPointComponent, TransformComponent, MetaDataComponent>();
            while (stationPoints.MoveNext(out var uid, out _, out var xform, out var meta))
            {
                if (args.Station != null && _stationSystem.GetOwningStation(uid, xform) is { } owning && owning != args.Station)
                    continue;

                var protoId = meta.EntityPrototype?.ID ?? string.Empty;
                var isRfSpawner = protoId.Contains("ChechnyaRF", StringComparison.OrdinalIgnoreCase);
                var isCriSpawner = protoId.Contains("ChechnyaCRI", StringComparison.OrdinalIgnoreCase);

                if (isRfJob && isCriSpawner)
                    continue;
                if (isCriJob && isRfSpawner)
                    continue;

                possiblePositions.Add(xform.Coordinates);
            }
        }

        if (possiblePositions.Count == 0)
        {
            // Fallback 2: pick random spawner as a backup
            var points2 = EntityQueryEnumerator<SpawnPointComponent, TransformComponent, MetaDataComponent>();

            while (points2.MoveNext(out _, out _, out var xform, out var meta))
            {
                var protoId = meta.EntityPrototype?.ID ?? string.Empty;
                var isRfSpawner = protoId.Contains("ChechnyaRF", StringComparison.OrdinalIgnoreCase);
                var isCriSpawner = protoId.Contains("ChechnyaCRI", StringComparison.OrdinalIgnoreCase);

                if (isRfJob && isCriSpawner)
                    continue;
                if (isCriJob && isRfSpawner)
                    continue;

                possiblePositions.Add(xform.Coordinates);
                break;
            }

            if (possiblePositions.Count > 0)
            {
                Log.Warning($"Unable to pick a valid spawn point on station, picking random spawner as a backup.\nRunLevel: {_gameTicker.RunLevel} Station: {ToPrettyString(args.Station)} Job: {args.Job}");
            }
            else
            {
                Log.Error($"No spawn points were available!\nRunLevel: {_gameTicker.RunLevel} Station: {ToPrettyString(args.Station)} Job: {args.Job}");
                return;
            }
        }

        var spawnLoc = _random.Pick(possiblePositions);

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            spawnLoc,
            args.Job,
            args.HumanoidCharacterProfile,
            args.Station);
    }
}
