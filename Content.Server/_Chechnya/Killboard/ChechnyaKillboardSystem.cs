using System.Linq;
using Content.Server._Stalker.Chechnya;
using Content.Server.GameTicking;
using Content.Shared._Stalker.Chechnya;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Chechnya.Killboard;

public sealed class ChechnyaKillboardSystem : EntitySystem
{
    private const float AttackerMemorySeconds = 30f;
    private const int MaxEntries = 10;

    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly ChechnyaTeamSystem _teamSystem = default!;

    private readonly Dictionary<EntityUid, (NetUserId AttackerId, string AttackerName, ChechnyaTeam Team, TimeSpan Time)> _lastAttackers = new();
    private readonly Dictionary<NetUserId, (string Name, ChechnyaTeam Team, int Kills)> _kills = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HumanoidAppearanceComponent, DamageChangedEvent>(OnHumanoidDamaged);
        SubscribeLocalEvent<HumanoidAppearanceComponent, MobStateChangedEvent>(OnHumanoidMobStateChanged);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEndTextAppend);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
    }

    private void OnHumanoidDamaged(Entity<HumanoidAppearanceComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.Origin is not { } origin || origin == ent.Owner)
            return;

        if (!TryComp<ActorComponent>(origin, out var actor))
            return;

        var attackerId = actor.PlayerSession.UserId;
        var team = _teamSystem.GetPlayerTeam(attackerId);
        var name = MetaData(origin).EntityName;

        _lastAttackers[ent.Owner] = (attackerId, name, team, _timing.CurTime);
    }

    private void OnHumanoidMobStateChanged(Entity<HumanoidAppearanceComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || args.OldMobState == MobState.Dead)
            return;

        if (!_lastAttackers.TryGetValue(ent.Owner, out var attacker))
            return;

        _lastAttackers.Remove(ent.Owner);

        if ((_timing.CurTime - attacker.Time).TotalSeconds > AttackerMemorySeconds)
            return;

        if (TryComp<ActorComponent>(ent.Owner, out var victimActor))
        {
            var victimId = victimActor.PlayerSession.UserId;
            if (victimId == attacker.AttackerId)
                return;

            var victimTeam = _teamSystem.GetPlayerTeam(victimId);
            if (victimTeam != ChechnyaTeam.None && victimTeam == attacker.Team)
                return;
        }

        if (_kills.TryGetValue(attacker.AttackerId, out var current))
        {
            _kills[attacker.AttackerId] = (attacker.AttackerName, attacker.Team, current.Kills + 1);
        }
        else
        {
            _kills[attacker.AttackerId] = (attacker.AttackerName, attacker.Team, 1);
        }
    }

    private void OnRoundEndTextAppend(RoundEndTextAppendEvent ev)
    {
        if (_kills.Count == 0)
            return;

        var entries = _kills.Values
            .OrderByDescending(x => x.Kills)
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .Take(MaxEntries)
            .ToList();

        ev.AddLine("\n[bold]ТОП БОЙЦОВ ПО УБИЙСТВАМ:[/bold]");
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var (teamTag, color) = entry.Team switch
            {
                ChechnyaTeam.RF => ("РФ", "#5B9BD5"),
                ChechnyaTeam.CRI => ("ЧРИ", "#70AD47"),
                _ => ("?", "#A0A8B4")
            };

            ev.AddLine($"[color=#F5B025]#{i + 1}[/color] [color={color}][{teamTag}][/color] {entry.Name} — [bold]{entry.Kills}[/bold]");
        }
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _lastAttackers.Clear();
        _kills.Clear();
    }
}
