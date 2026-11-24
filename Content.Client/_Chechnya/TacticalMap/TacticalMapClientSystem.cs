using Content.Shared._Chechnya.TacticalMap;
using Robust.Client.UserInterface;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client._Chechnya.TacticalMap;

public sealed class TacticalMapClientSystem : EntitySystem
{
    [Dependency] private readonly INetManager _netManager = default!;
    [Dependency] private readonly IUserInterfaceManager _uiManager = default!;

    public override void Initialize()
    {
        base.Initialize();

        _netManager.RegisterNetMessage<RequestTacticalMapDataMessage>();
        _netManager.RegisterNetMessage<TacticalMapDataMessage>(OnMapDataReceived);

        SubscribeLocalEvent<OpenTacticalMapActionEvent>(OnOpenTacticalMapAction);
    }

    private void OnOpenTacticalMapAction(OpenTacticalMapActionEvent args)
    {
        args.Handled = true;
        _uiManager.GetUIController<TacticalMapUIController>().ToggleWindow();
    }

    private void OnMapDataReceived(TacticalMapDataMessage message)
    {
        _uiManager.GetUIController<TacticalMapUIController>().UpdateData(message);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _uiManager.GetUIController<TacticalMapUIController>().FrameUpdate(new FrameEventArgs(frameTime));
    }
}
