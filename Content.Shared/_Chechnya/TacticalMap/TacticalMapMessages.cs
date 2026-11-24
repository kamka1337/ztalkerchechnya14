using System.Numerics;
using Lidgren.Network;
using Robust.Shared.Network;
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

public sealed class RequestTacticalMapDataMessage : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.Command;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
    }
}

public sealed class TacticalMapDataMessage : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.Command;

    public Vector2 PlayerPosition;
    public byte PlayerTeam;
    public List<TacticalTeammateData> Teammates = new();
    public List<TacticalPointData> Points = new();

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        PlayerPosition = new Vector2(buffer.ReadFloat(), buffer.ReadFloat());
        PlayerTeam = buffer.ReadByte();

        var teamCount = buffer.ReadVariableInt32();
        Teammates = new List<TacticalTeammateData>(teamCount);
        for (var i = 0; i < teamCount; i++)
        {
            var pos = new Vector2(buffer.ReadFloat(), buffer.ReadFloat());
            var name = buffer.ReadString();
            Teammates.Add(new TacticalTeammateData { Position = pos, Name = name });
        }

        var pointCount = buffer.ReadVariableInt32();
        Points = new List<TacticalPointData>(pointCount);
        for (var i = 0; i < pointCount; i++)
        {
            var id = buffer.ReadString();
            var name = buffer.ReadString();
            var pos = new Vector2(buffer.ReadFloat(), buffer.ReadFloat());
            var owner = buffer.ReadByte();
            var prog = buffer.ReadFloat();
            Points.Add(new TacticalPointData
            {
                Id = id,
                Name = name,
                Position = pos,
                Owner = owner,
                Progress = prog
            });
        }
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(PlayerPosition.X);
        buffer.Write(PlayerPosition.Y);
        buffer.Write(PlayerTeam);

        buffer.WriteVariableInt32(Teammates.Count);
        foreach (var t in Teammates)
        {
            buffer.Write(t.Position.X);
            buffer.Write(t.Position.Y);
            buffer.Write(t.Name);
        }

        buffer.WriteVariableInt32(Points.Count);
        foreach (var p in Points)
        {
            buffer.Write(p.Id);
            buffer.Write(p.Name);
            buffer.Write(p.Position.X);
            buffer.Write(p.Position.Y);
            buffer.Write(p.Owner);
            buffer.Write(p.Progress);
        }
    }
}
