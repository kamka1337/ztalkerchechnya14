using Content.Shared._Chechnya.Officer;
using Robust.Shared.Network;

namespace Content.Client._Chechnya.Officer;

public sealed class ChechnyaRallyClientSystem : EntitySystem
{
    public IReadOnlyList<RallyPointInfo> Rallies { get; private set; } = Array.Empty<RallyPointInfo>();

    public event Action<IReadOnlyList<RallyPointInfo>>? RalliesUpdated;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<ChechnyaRallyPointsEvent>(OnRalliesUpdated);
    }

    private void OnRalliesUpdated(ChechnyaRallyPointsEvent ev)
    {
        Rallies = ev.Rallies;
        RalliesUpdated?.Invoke(Rallies);
    }

    public void RequestRallies()
    {
        RaiseNetworkEvent(new RequestChechnyaRallyPointsMessage());
    }

    public void SelectSpawnRally(NetEntity? rallyEntity)
    {
        RaiseNetworkEvent(new SelectSpawnRallyMessage(rallyEntity));
    }
}
