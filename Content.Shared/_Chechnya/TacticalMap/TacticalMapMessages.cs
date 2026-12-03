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
public enum TacticalMarkerType : byte
{
    None = 0,
    Enemy = 1,
    Attack = 2,
    Move = 3,
    MortarStrike = 4,
    SmokeStrike = 5
}

[Serializable, NetSerializable]
public struct TacticalMarkerData
{
    public Vector2 Position;
    public TacticalMarkerType Type;
    public int RemainingSeconds;
}

[Serializable, NetSerializable]
public struct TacticalRallyData
{
    public Vector2 Position;
    public string Label;
    public bool BlockedByEnemy;
}

[Serializable, NetSerializable]
public sealed class PlaceTacticalMarkerEvent : EntityEventArgs
{
    public Vector2 WorldPosition;
    public TacticalMarkerType MarkerType;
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
    public bool IsOfficer;
    public int MortarCooldownSeconds;
    public int SmokeCooldownSeconds;
    public List<TacticalTeammateData> Teammates = new();
    public List<TacticalPointData> Points = new();
    public List<TacticalMarkerData> Markers = new();
    public List<TacticalRallyData> Rallies = new();
}

[Serializable, NetSerializable]
public sealed class ToggleTacticalMapEvent : EntityEventArgs
{
    public TacticalMapDataEvent Data = default!;
}
