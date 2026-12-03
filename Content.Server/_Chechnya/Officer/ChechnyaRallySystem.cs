using Content.Server._Stalker.Chechnya;
using Content.Server.Chat.Managers;
using Content.Server.DoAfter;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Shared._Chechnya.Officer;
using Content.Shared._Stalker.Chechnya;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Chechnya.Officer;

public sealed class ChechnyaRallySystem : EntitySystem
{
    private const float EnemyBlockRadius = 3.0f;
    private const float DestroyDurationSeconds = 8.0f;
    private const float ThreatCheckIntervalSeconds = 2.0f;
    private const float ThreatNotifyCooldownSeconds = 25.0f;

    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly DoAfterSystem _doAfter = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly ChechnyaTeamSystem _teamSystem = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IChatManager _chat = default!;

    private readonly Dictionary<ChechnyaTeam, int> _rallyCounters = new();
    private readonly Dictionary<NetUserId, NetEntity?> _selectedSpawnRallies = new();
    private readonly Dictionary<EntityUid, TimeSpan> _lastThreatNotify = new();
    private readonly Dictionary<EntityUid, bool> _wasThreatened = new();
    private float _threatCheckAccumulator;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RallyRadioComponent, UseInHandEvent>(OnRadioUseInHand);
        SubscribeLocalEvent<RallyRadioComponent, GetVerbsEvent<ActivationVerb>>(OnRadioVerb);
        SubscribeLocalEvent<DeployedRallyPointComponent, GetVerbsEvent<InteractionVerb>>(OnDeployedVerb);
        SubscribeLocalEvent<DeployedRallyPointComponent, RallyPointDestroyDoAfterEvent>(OnDestroyDoAfter);
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnPlayerJoinedLobby);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        SubscribeNetworkEvent<RequestChechnyaRallyPointsMessage>(OnRequestRallyPoints);
        SubscribeNetworkEvent<SelectSpawnRallyMessage>(OnSelectSpawnRally);
    }

    private void OnRadioUseInHand(Entity<RallyRadioComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryDeployRally(ent.Owner, args.User);
    }

    private void OnRadioVerb(Entity<RallyRadioComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new ActivationVerb
        {
            Text = "Установить ралли (Р-159)",
            Act = () => TryDeployRally(ent.Owner, user)
        });
    }

    private bool TryDeployRally(EntityUid radioUid, EntityUid user)
    {
        if (!TryComp<ActorComponent>(user, out var actor) ||
            !TryComp<RallyRadioComponent>(radioUid, out var radioComp))
            return false;

        var team = radioComp.Team != ChechnyaTeam.None
            ? radioComp.Team
            : _teamSystem.GetPlayerTeam(actor.PlayerSession.UserId);
        if (team == ChechnyaTeam.None)
            return false;

        var coords = _transform.GetMapCoordinates(user);
        var deployed = Spawn(radioComp.DeployedProto, coords);
        var comp = EnsureComp<DeployedRallyPointComponent>(deployed);

        var nextIndex = _rallyCounters.GetValueOrDefault(team) + 1;
        _rallyCounters[team] = nextIndex;

        comp.Team = team;
        comp.Index = nextIndex;
        comp.Label = $"Ралли {nextIndex}";

        QueueDel(radioUid);
        _popup.PopupEntity("Ралли-поинт Р-159 установлен!", deployed, user);
        BroadcastRalliesForTeam(team);
        return true;
    }

    private void OnDeployedVerb(Entity<DeployedRallyPointComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        if (!TryComp<ActorComponent>(args.User, out var actor))
            return;

        var userTeam = _teamSystem.GetPlayerTeam(actor.PlayerSession.UserId);
        if (userTeam == ChechnyaTeam.None || userTeam == ent.Comp.Team)
            return;

        var user = args.User;
        var rallyTeam = ent.Comp.Team;
        var rallyLabel = ent.Comp.Label;
        args.Verbs.Add(new InteractionVerb
        {
            Text = "Уничтожить ралли (8 сек)",
            Act = () =>
            {
                var doAfter = new DoAfterArgs(
                    EntityManager,
                    user,
                    TimeSpan.FromSeconds(DestroyDurationSeconds),
                    new RallyPointDestroyDoAfterEvent(),
                    ent.Owner,
                    target: ent.Owner)
                {
                    BreakOnMove = true,
                    BreakOnDamage = true,
                    NeedHand = false,
                };

                if (_doAfter.TryStartDoAfter(doAfter))
                {
                    NotifyTeamOfficers(rallyTeam, $"[Р-159] Внимание: противник уничтожает {rallyLabel}!");
                }
            }
        });
    }

    private void OnDestroyDoAfter(Entity<DeployedRallyPointComponent> ent, ref RallyPointDestroyDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        var team = ent.Comp.Team;
        var label = ent.Comp.Label;
        _popup.PopupEntity("Рация Р-159 уничтожена!", args.User, args.User);
        _lastThreatNotify.Remove(ent.Owner);
        _wasThreatened.Remove(ent.Owner);
        QueueDel(ent.Owner);
        NotifyTeamOfficers(team, $"[Р-159] {label} уничтожен противником!");
        BroadcastRalliesForTeam(team);
    }

    private void OnPlayerJoinedLobby(PlayerJoinedLobbyEvent ev)
    {
        SendRalliesToSession(ev.PlayerSession);
    }

    private void OnRequestRallyPoints(RequestChechnyaRallyPointsMessage ev, EntitySessionEventArgs args)
    {
        SendRalliesToSession(args.SenderSession);
    }

    private void OnSelectSpawnRally(SelectSpawnRallyMessage ev, EntitySessionEventArgs args)
    {
        _selectedSpawnRallies[args.SenderSession.UserId] = ev.RallyEntity;
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _rallyCounters.Clear();
        _selectedSpawnRallies.Clear();
        _lastThreatNotify.Clear();
        _wasThreatened.Clear();
        _threatCheckAccumulator = 0f;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _threatCheckAccumulator += frameTime;
        if (_threatCheckAccumulator < ThreatCheckIntervalSeconds)
            return;

        _threatCheckAccumulator = 0f;
        var curTime = _timing.CurTime;

        var query = EntityQueryEnumerator<DeployedRallyPointComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (Deleted(uid))
                continue;

            var blocked = IsRallyBlockedByEnemy(uid, comp.Team);
            var wasBlocked = _wasThreatened.GetValueOrDefault(uid);
            _wasThreatened[uid] = blocked;

            if (!blocked)
                continue;

            var lastNotify = _lastThreatNotify.GetValueOrDefault(uid);
            if (!wasBlocked || (curTime - lastNotify).TotalSeconds >= ThreatNotifyCooldownSeconds)
            {
                _lastThreatNotify[uid] = curTime;
                NotifyTeamOfficers(comp.Team, $"[Р-159] Внимание: рядом с {comp.Label} замечен противник (спавн заблокирован)!");
            }
        }
    }

    private void NotifyTeamOfficers(ChechnyaTeam team, string message)
    {
        if (team == ChechnyaTeam.None)
            return;

        foreach (var session in _playerManager.Sessions)
        {
            if (_teamSystem.GetPlayerTeam(session.UserId) != team)
                continue;

            if (session.AttachedEntity is { } ent && HasComp<ChechnyaOfficerComponent>(ent))
            {
                _chat.DispatchServerMessage(session, message);
            }
        }
    }

    public void SetSelectedRallySpawn(NetUserId userId, NetEntity? rallyEntity)
    {
        _selectedSpawnRallies[userId] = rallyEntity;
    }

    public bool TryConsumeSelectedRallySpawn(NetUserId userId, out EntityCoordinates coords)
    {
        coords = default;
        if (!_selectedSpawnRallies.Remove(userId, out var rallyNet) || rallyNet == null)
            return false;

        var rallyUid = GetEntity(rallyNet.Value);
        if (!Exists(rallyUid) || Deleted(rallyUid) || !TryComp<DeployedRallyPointComponent>(rallyUid, out var comp))
            return false;

        var userTeam = _teamSystem.GetPlayerTeam(userId);
        if (userTeam == ChechnyaTeam.None || comp.Team != userTeam)
            return false;

        if (IsRallyBlockedByEnemy(rallyUid, comp.Team))
            return false;

        coords = Transform(rallyUid).Coordinates;
        return true;
    }

    public List<RallyPointInfo> GetRalliesForTeam(ChechnyaTeam team)
    {
        var list = new List<RallyPointInfo>();
        if (team == ChechnyaTeam.None)
            return list;

        var query = EntityQueryEnumerator<DeployedRallyPointComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Team != team || Deleted(uid))
                continue;

            var pos = _transform.GetWorldPosition(xform);
            var blocked = IsRallyBlockedByEnemy(uid, team);
            list.Add(new RallyPointInfo(GetNetEntity(uid), comp.Label, blocked, pos));
        }

        list.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.Ordinal));
        return list;
    }

    public bool IsRallyBlockedByEnemy(EntityUid rallyUid, ChechnyaTeam rallyTeam)
    {
        var rallyPos = _transform.GetMapCoordinates(rallyUid);
        var radiusSq = EnemyBlockRadius * EnemyBlockRadius;

        var query = EntityQueryEnumerator<HumanoidAppearanceComponent, MobStateComponent, TransformComponent, ActorComponent>();
        while (query.MoveNext(out _, out _, out var mobState, out var xform, out var actor))
        {
            if (mobState.CurrentState != MobState.Alive)
                continue;

            var playerTeam = _teamSystem.GetPlayerTeam(actor.PlayerSession.UserId);
            if (playerTeam == ChechnyaTeam.None || playerTeam == rallyTeam)
                continue;

            var playerPos = _transform.GetMapCoordinates(xform);
            if (playerPos.MapId != rallyPos.MapId)
                continue;

            if ((playerPos.Position - rallyPos.Position).LengthSquared() <= radiusSq)
                return true;
        }

        return false;
    }

    private void SendRalliesToSession(ICommonSession session)
    {
        var team = _teamSystem.GetPlayerTeam(session.UserId);
        RaiseNetworkEvent(new ChechnyaRallyPointsEvent(GetRalliesForTeam(team)), session.Channel);
    }

    private void BroadcastRalliesForTeam(ChechnyaTeam team)
    {
        if (team == ChechnyaTeam.None)
            return;

        var ev = new ChechnyaRallyPointsEvent(GetRalliesForTeam(team));
        foreach (var session in _playerManager.Sessions)
        {
            if (_teamSystem.GetPlayerTeam(session.UserId) == team)
                RaiseNetworkEvent(ev, session.Channel);
        }
    }
}
