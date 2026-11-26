using System;
using Content.Shared._Stalker.Chechnya;
using Robust.Shared.GameObjects;

namespace Content.Client._Stalker.Chechnya;

public sealed class ChechnyaTeamClientSystem : EntitySystem
{
    public ChechnyaTeam CurrentTeam { get; private set; } = ChechnyaTeam.None;
    public int RfCount { get; private set; }
    public int CriCount { get; private set; }

    public event Action<ChechnyaTeam>? TeamChanged;
    public event Action<int, int>? CountsChanged;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<ChechnyaTeamSelectedEvent>(OnTeamSelected);
        SubscribeNetworkEvent<ChechnyaTeamResetEvent>(OnTeamReset);
        SubscribeNetworkEvent<ChechnyaTeamCountsEvent>(OnTeamCounts);
    }

    private void OnTeamSelected(ChechnyaTeamSelectedEvent ev)
    {
        CurrentTeam = ev.Team;
        TeamChanged?.Invoke(CurrentTeam);
    }

    private void OnTeamReset(ChechnyaTeamResetEvent ev)
    {
        CurrentTeam = ChechnyaTeam.None;
        RfCount = 0;
        CriCount = 0;
        TeamChanged?.Invoke(CurrentTeam);
        CountsChanged?.Invoke(RfCount, CriCount);
    }

    private void OnTeamCounts(ChechnyaTeamCountsEvent ev)
    {
        RfCount = ev.RfCount;
        CriCount = ev.CriCount;
        CountsChanged?.Invoke(RfCount, CriCount);
    }

    public bool IsTeamBlocked(ChechnyaTeam team)
    {
        return ChechnyaTeamBalance.IsTeamBlocked(team, RfCount, CriCount);
    }

    public void SelectTeam(ChechnyaTeam team)
    {
        if (CurrentTeam != ChechnyaTeam.None || team == ChechnyaTeam.None || IsTeamBlocked(team))
            return;

        RaiseNetworkEvent(new SelectChechnyaTeamMessage(team));
    }
}
