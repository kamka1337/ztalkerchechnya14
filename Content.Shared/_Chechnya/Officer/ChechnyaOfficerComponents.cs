using System.Numerics;
using Content.Shared._Stalker.Chechnya;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Chechnya.Officer;

[RegisterComponent, NetworkedComponent]
public sealed partial class ChechnyaOfficerComponent : Component;

[RegisterComponent]
public sealed partial class RallyRadioComponent : Component
{
    [DataField]
    public ChechnyaTeam Team = ChechnyaTeam.None;

    [DataField]
    public EntProtoId DeployedProto = "DeployedRallyR159RF";
}

[RegisterComponent]
public sealed partial class DeployedRallyPointComponent : Component
{
    [DataField]
    public ChechnyaTeam Team = ChechnyaTeam.None;

    [DataField]
    public int Index = 1;

    [DataField]
    public string Label = "Ралли";
}

[Serializable, NetSerializable]
public sealed partial class RallyPointDestroyDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed class RallyPointInfo
{
    public NetEntity Entity { get; set; }
    public string Label { get; set; } = string.Empty;
    public bool BlockedByEnemy { get; set; }
    public Vector2 Position { get; set; }

    public RallyPointInfo() { }

    public RallyPointInfo(NetEntity entity, string label, bool blockedByEnemy, Vector2 position)
    {
        Entity = entity;
        Label = label;
        BlockedByEnemy = blockedByEnemy;
        Position = position;
    }
}

[Serializable, NetSerializable]
public sealed class ChechnyaRallyPointsEvent : EntityEventArgs
{
    public List<RallyPointInfo> Rallies { get; }

    public ChechnyaRallyPointsEvent(List<RallyPointInfo> rallies)
    {
        Rallies = rallies;
    }
}

[Serializable, NetSerializable]
public sealed class RequestChechnyaRallyPointsMessage : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class SelectSpawnRallyMessage : EntityEventArgs
{
    public NetEntity? RallyEntity { get; }

    public SelectSpawnRallyMessage(NetEntity? rallyEntity)
    {
        RallyEntity = rallyEntity;
    }
}
