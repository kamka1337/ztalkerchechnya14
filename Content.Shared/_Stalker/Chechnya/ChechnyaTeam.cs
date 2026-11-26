using System;
using Robust.Shared.Serialization;

namespace Content.Shared._Stalker.Chechnya;

[Serializable, NetSerializable]
public enum ChechnyaTeam : byte
{
    None = 0,
    RF = 1,
    CRI = 2
}

[Serializable, NetSerializable]
public sealed class SelectChechnyaTeamMessage : EntityEventArgs
{
    public ChechnyaTeam Team { get; }

    public SelectChechnyaTeamMessage(ChechnyaTeam team)
    {
        Team = team;
    }
}

[Serializable, NetSerializable]
public sealed class ChechnyaTeamSelectedEvent : EntityEventArgs
{
    public ChechnyaTeam Team { get; }

    public ChechnyaTeamSelectedEvent(ChechnyaTeam team)
    {
        Team = team;
    }
}

[Serializable, NetSerializable]
public sealed class ChechnyaTeamResetEvent : EntityEventArgs
{
}

[Serializable, NetSerializable]
public sealed class ChechnyaTeamCountsEvent : EntityEventArgs
{
    public int RfCount { get; }
    public int CriCount { get; }

    public ChechnyaTeamCountsEvent(int rfCount, int criCount)
    {
        RfCount = rfCount;
        CriCount = criCount;
    }
}

public static class ChechnyaTeamBalance
{
    public const int MaxDifference = 3;

    public static bool IsTeamBlocked(ChechnyaTeam team, int rfCount, int criCount)
    {
        return team switch
        {
            ChechnyaTeam.RF => rfCount - criCount >= MaxDifference,
            ChechnyaTeam.CRI => criCount - rfCount >= MaxDifference,
            _ => false
        };
    }
}
