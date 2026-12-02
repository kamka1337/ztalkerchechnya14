using Content.Shared._Chechnya.TacticalMap;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._Chechnya.TacticalMap;

public sealed class TacticalMapClientSystem : EntitySystem
{
    [Dependency] private readonly IUserInterfaceManager _uiManager = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<ToggleTacticalMapEvent>(OnToggleTacticalMap);
        SubscribeNetworkEvent<TacticalMapDataEvent>(OnMapDataReceived);
    }

    private void OnToggleTacticalMap(ToggleTacticalMapEvent ev)
    {
        var controller = _uiManager.GetUIController<TacticalMapUIController>();
        controller.ToggleWindow(ev.Data);
    }

    private void OnMapDataReceived(TacticalMapDataEvent ev)
    {
        _uiManager.GetUIController<TacticalMapUIController>().UpdateData(ev);
    }

    public void RequestMapData()
    {
        RaiseNetworkEvent(new RequestTacticalMapDataEvent());
    }

    public void PlaceMarker(System.Numerics.Vector2 worldPos, TacticalMarkerType markerType)
    {
        RaiseNetworkEvent(new PlaceTacticalMarkerEvent
        {
            WorldPosition = worldPos,
            MarkerType = markerType
        });
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _uiManager.GetUIController<TacticalMapUIController>().FrameUpdate(new FrameEventArgs(frameTime));
    }
}
