using Content.Client._Chechnya.TacticalMap.UI;
using Content.Client.Gameplay;
using Content.Shared._Chechnya.TacticalMap;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client._Chechnya.TacticalMap;

public sealed class TacticalMapUIController : UIController, IOnStateExited<GameplayState>
{
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly IEntitySystemManager _entitySystems = default!;

    private TacticalMapWindow? _window;
    private float _updateTimer;
    private const float UpdateInterval = 0.5f;

    public void OnStateExited(GameplayState state)
    {
        if (_window != null)
        {
            _window.OnClose -= OnWindowClosed;
            _window.Close();
            _window.Dispose();
            _window = null;
        }

        _updateTimer = 0f;
    }

    public void ToggleWindow(TacticalMapDataEvent? initialData = null)
    {
        if (_window == null || _window.Disposed)
        {
            _window = UIManager.CreateWindow<TacticalMapWindow>();
            _window.OnClose += OnWindowClosed;
            _window.OnPlaceMarker += (pos, type) =>
            {
                if (_net.IsConnected)
                    _entitySystems.GetEntitySystem<TacticalMapClientSystem>().PlaceMarker(pos, type);
            };
        }

        if (_window.IsOpen)
        {
            _window.Close();
        }
        else
        {
            _window.OpenCentered();
            if (initialData != null)
                _window.UpdateData(initialData);
            else
                RequestUpdate();
        }
    }

    public void UpdateData(TacticalMapDataEvent msg)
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
            _entitySystems.GetEntitySystem<TacticalMapClientSystem>().RequestMapData();
        }
    }

    private void OnWindowClosed()
    {
        _updateTimer = 0f;
    }
}
