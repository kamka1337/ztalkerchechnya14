using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Chechnya.TacticalMap;

[Serializable, NetSerializable]
public struct TacticalTeammateData
{
    public Vector2 Position;
    public string Name;
}

[Serializable, NetSerializable]
public struct TacticalPointData
{
    public string Id;
    public string Name;
    public Vector2 Position;
    public byte Owner; // 0 = Neutral/Contested, 1 = RF, 2 = CRI
    public float Progress;
}

[Serializable, NetSerializable]
public sealed class RequestTacticalMapDataEvent : EntityEventArgs
{
}

[Serializable, NetSerializable]
public sealed class TacticalMapDataEvent : EntityEventArgs
{
    public Vector2 PlayerPosition;
    public byte PlayerTeam;
    public List<TacticalTeammateData> Teammates = new();
    public List<TacticalPointData> Points = new();
}

[Serializable, NetSerializable]
public sealed class ToggleTacticalMapEvent : EntityEventArgs
{
    public TacticalMapDataEvent Data = default!;
}
