using Content.Client._Chechnya.TacticalMap.UI;
using Content.Shared._Chechnya.TacticalMap;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client._Chechnya.TacticalMap;

public sealed class TacticalMapUIController : UIController
{
    [Dependency] private readonly INetManager _net = default!;

    private TacticalMapWindow? _window;
    private float _updateTimer;
    private const float UpdateInterval = 0.5f;

    public void ToggleWindow()
    {
        if (_window == null)
        {
            _window = UIManager.CreateWindow<TacticalMapWindow>();
            _window.OnClose += OnWindowClosed;
        }

        if (_window.IsOpen)
        {
            _window.Close();
        }
        else
        {
            _window.OpenCentered();
            RequestUpdate();
        }
    }

    public void UpdateData(TacticalMapDataMessage msg)
    {
        if (_window != null && _window.IsOpen)
        {
            _window.UpdateData(msg);
        }
    }

    public void FrameUpdate(FrameEventArgs args)
    {
        if (_window == null || !_window.IsOpen)
            return;

        _updateTimer += (float) args.DeltaSeconds;
        if (_updateTimer >= UpdateInterval)
        {
            _updateTimer = 0f;
            RequestUpdate();
        }
    }

    private void RequestUpdate()
    {
        if (_net.IsConnected)
        {
            _net.ClientSendMessage(new RequestTacticalMapDataMessage());
        }
    }

    private void OnWindowClosed()
    {
        _updateTimer = 0f;
    }
}
