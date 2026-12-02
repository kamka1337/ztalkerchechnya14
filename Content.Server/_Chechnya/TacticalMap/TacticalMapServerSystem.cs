using System.Numerics;
using Content.Server._Chechnya.Officer;
using Content.Server._Stalker.WarZone;
using Content.Shared._Chechnya.Officer;
using Content.Shared._Chechnya.TacticalMap;
using Content.Shared._Stalker.Bands;
using Content.Shared._Stalker.Chechnya;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Chechnya.TacticalMap;

public sealed class TacticalMapServerSystem : EntitySystem
{
    private const double MarkerLifetimeSeconds = 30.0;

    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly TransformSystem _transform = default!;
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly NpcFactionSystem _factions = default!;
    [Dependency] private readonly ChechnyaRallySystem _rallySystem = default!;

    private static readonly EntProtoId ActionOpenTacticalMap = "ActionOpenTacticalMap";
    private static readonly ProtoId<NpcFactionPrototype> FactionDuty = "Duty";
    private static readonly ProtoId<NpcFactionPrototype> FactionFreedom = "Freedom";
    private static readonly ProtoId<NpcFactionPrototype> FactionBandsUnion = "BandsUnion";

    private readonly List<(byte Team, Vector2 Position, TacticalMarkerType Type, TimeSpan ExpiresAt)> _markers = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<RequestTacticalMapDataEvent>(OnRequestMapData);
        SubscribeNetworkEvent<PlaceTacticalMarkerEvent>(OnPlaceMarker);
        SubscribeLocalEvent<HumanoidAppearanceComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<OpenTacticalMapActionEvent>(OnOpenTacticalMapAction);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _markers.Clear();
    }

    private void OnPlaceMarker(PlaceTacticalMarkerEvent ev, EntitySessionEventArgs args)
    {
        if (ev.MarkerType == TacticalMarkerType.None)
            return;

        if (args.SenderSession.AttachedEntity is not { } playerUid || !Exists(playerUid))
            return;

        if (!HasComp<ChechnyaOfficerComponent>(playerUid))
            return;

        var team = GetPlayerTeam(playerUid);
        if (team == 0)
            return;

        PruneExpiredMarkers();
        _markers.Add((team, ev.WorldPosition, ev.MarkerType, _timing.CurTime + TimeSpan.FromSeconds(MarkerLifetimeSeconds)));

        var response = BuildMapData(playerUid);
        RaiseNetworkEvent(response, args.SenderSession.Channel);
    }

    private void PruneExpiredMarkers()
    {
        var now = _timing.CurTime;
        for (var i = _markers.Count - 1; i >= 0; i--)
        {
            if (_markers[i].ExpiresAt <= now)
                _markers.RemoveAt(i);
        }
    }

    private void OnPlayerAttached(EntityUid uid, HumanoidAppearanceComponent component, PlayerAttachedEvent args)
    {
        if (TryComp<ActionsContainerComponent>(uid, out var actionContainer))
        {
            foreach (var act in actionContainer.Container.ContainedEntities)
            {
                if (MetaData(act).EntityPrototype?.ID == ActionOpenTacticalMap.Id)
                    return;
            }
        }

        _actions.AddAction(uid, ActionOpenTacticalMap);
    }

    private void OnOpenTacticalMapAction(OpenTacticalMapActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (!_playerManager.TryGetSessionByEntity(args.Performer, out var session))
            return;

        var data = BuildMapData(args.Performer);
        RaiseNetworkEvent(new ToggleTacticalMapEvent { Data = data }, session.Channel);
    }

    private void OnRequestMapData(RequestTacticalMapDataEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (session.AttachedEntity is not { } playerUid || !Exists(playerUid))
            return;

        var response = BuildMapData(playerUid);
        RaiseNetworkEvent(response, session.Channel);
    }

    private TacticalMapDataEvent BuildMapData(EntityUid playerUid)
    {
        var playerTeam = GetPlayerTeam(playerUid);
        var playerPos = _transform.GetWorldPosition(playerUid);

        var response = new TacticalMapDataEvent
        {
            PlayerPosition = playerPos,
            PlayerTeam = playerTeam,
            IsOfficer = HasComp<ChechnyaOfficerComponent>(playerUid)
        };

        PruneExpiredMarkers();
        var now = _timing.CurTime;
        foreach (var marker in _markers)
        {
            if (marker.Team != playerTeam)
                continue;

            var rem = (int) Math.Ceiling((marker.ExpiresAt - now).TotalSeconds);
            if (rem <= 0)
                continue;

            response.Markers.Add(new TacticalMarkerData
            {
                Position = marker.Position,
                Type = marker.Type,
                RemainingSeconds = rem
            });
        }

        var rallyTeam = playerTeam switch
        {
            1 => ChechnyaTeam.RF,
            2 => ChechnyaTeam.CRI,
            _ => ChechnyaTeam.None
        };
        foreach (var rally in _rallySystem.GetRalliesForTeam(rallyTeam))
        {
            response.Rallies.Add(new TacticalRallyData
            {
                Position = rally.Position,
                Label = rally.Label,
                BlockedByEnemy = rally.BlockedByEnemy
            });
        }

        // Teammates: living humanoids of the same team
        var query = EntityQueryEnumerator<HumanoidAppearanceComponent, MobStateComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var mobState, out var xform, out var meta))
        {
            if (uid == playerUid)
                continue;

            // Only living teammates!
            if (mobState.CurrentState != MobState.Alive)
                continue;

            var targetTeam = GetPlayerTeam(uid);
            if (playerTeam != 0 && targetTeam == playerTeam)
            {
                response.Teammates.Add(new TacticalTeammateData
                {
                    Position = _transform.GetWorldPosition(xform),
                    Name = meta.EntityName
                });
            }
        }

        // Control Points & Bases
        var wzQuery = EntityQueryEnumerator<WarZoneComponent, TransformComponent, MetaDataComponent>();
        var foundA = false;
        var foundB = false;
        var foundC = false;
        var foundRF = false;
        var foundCRI = false;

        while (wzQuery.MoveNext(out var uid, out var wz, out var xform, out var meta))
        {
            var protoId = meta.EntityPrototype?.ID ?? string.Empty;
            var pos = _transform.GetWorldPosition(xform);

            if (protoId.Equals("WarZoneEntity_DutyBase", StringComparison.OrdinalIgnoreCase) ||
                wz.ZoneProto.Id.Equals("RFBASE", StringComparison.OrdinalIgnoreCase))
            {
                foundRF = true;
                response.Points.Add(new TacticalPointData
                {
                    Id = "BaseRF",
                    Name = "База ВС РФ",
                    Position = pos,
                    Owner = 1,
                    Progress = wz.CaptureProgress
                });
            }
            else if (protoId.Equals("WarZoneEntity_FreedomBase", StringComparison.OrdinalIgnoreCase) ||
                     wz.ZoneProto.Id.Equals("CRIBASE", StringComparison.OrdinalIgnoreCase))
            {
                foundCRI = true;
                response.Points.Add(new TacticalPointData
                {
                    Id = "BaseCRI",
                    Name = "База ВС ЧРИ",
                    Position = pos,
                    Owner = 2,
                    Progress = wz.CaptureProgress
                });
            }
            else if (protoId.Equals("WarZoneEntity_PointA", StringComparison.OrdinalIgnoreCase) ||
                     wz.ZoneProto.Id.Equals("PointA", StringComparison.OrdinalIgnoreCase))
            {
                foundA = true;
                response.Points.Add(new TacticalPointData
                {
                    Id = "PointA",
                    Name = "Точка A",
                    Position = pos,
                    Owner = GetZoneOwner(wz),
                    Progress = wz.CaptureProgress
                });
            }
            else if (protoId.Equals("WarZoneEntity_PointB", StringComparison.OrdinalIgnoreCase) ||
                     wz.ZoneProto.Id.Equals("PointB", StringComparison.OrdinalIgnoreCase))
            {
                foundB = true;
                response.Points.Add(new TacticalPointData
                {
                    Id = "PointB",
                    Name = "Точка B",
                    Position = pos,
                    Owner = GetZoneOwner(wz),
                    Progress = wz.CaptureProgress
                });
            }
            else if (protoId.Equals("WarZoneEntity_PointC", StringComparison.OrdinalIgnoreCase) ||
                     wz.ZoneProto.Id.Equals("PointC", StringComparison.OrdinalIgnoreCase))
            {
                foundC = true;
                response.Points.Add(new TacticalPointData
                {
                    Id = "PointC",
                    Name = "Точка C",
                    Position = pos,
                    Owner = GetZoneOwner(wz),
                    Progress = wz.CaptureProgress
                });
            }
        }

        // Coordinates fallbacks if entities haven't ticked
        if (!foundRF) response.Points.Add(new TacticalPointData { Id = "BaseRF", Name = "База ВС РФ", Position = new Vector2(56.5f, -55.5f), Owner = 1 });
        if (!foundCRI) response.Points.Add(new TacticalPointData { Id = "BaseCRI", Name = "База ВС ЧРИ", Position = new Vector2(-57.5f, 26.5f), Owner = 2 });
        if (!foundA) response.Points.Add(new TacticalPointData { Id = "PointA", Name = "Точка A", Position = new Vector2(-27.5f, -6.5f), Owner = 0 });
        if (!foundB) response.Points.Add(new TacticalPointData { Id = "PointB", Name = "Точка B", Position = new Vector2(59.5f, 22.5f), Owner = 0 });
        if (!foundC) response.Points.Add(new TacticalPointData { Id = "PointC", Name = "Точка C", Position = new Vector2(27.5f, -24.5f), Owner = 0 });

        return response;
    }

    private byte GetPlayerTeam(EntityUid uid)
    {
        if (_factions.IsMember(uid, FactionDuty))
            return 1; // RF
        if (_factions.IsMember(uid, FactionFreedom) || _factions.IsMember(uid, FactionBandsUnion))
            return 2; // CRI

        if (TryComp<BandsComponent>(uid, out var bandsComp))
        {
            if (bandsComp.BandProto?.Id == "RFBand")
                return 1;
            if (bandsComp.BandProto?.Id == "CRIBand")
                return 2;
        }

        return 0;
    }

    private static byte GetZoneOwner(WarZoneComponent wz)
    {
        if (wz.DefendingBandProtoId == "RFBand" || wz.DefendingFactionProtoId == "Duty")
            return 1;
        if (wz.DefendingBandProtoId == "CRIBand" || wz.DefendingFactionProtoId == "Freedom")
            return 2;
        return 0;
    }
}
