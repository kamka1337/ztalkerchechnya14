using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared._Chechnya.TacticalMap;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client._Chechnya.TacticalMap.UI;

public sealed class TacticalMapControl : Control
{
    private const float MinX = -90.0f;
    private const float MaxX = 122.0f;
    private const float MinY = -80.0f;
    private const float MaxY = 88.0f;
    private const float MapWidthWorld = MaxX - MinX;   // 212.0
    private const float MapHeightWorld = MaxY - MinY; // 168.0

    private Texture _mapTexture;
    private Font _font;
    private Font _boldFont;

    public Vector2 PlayerPos;
    public byte PlayerTeam;
    public List<TacticalTeammateData> Teammates = new();
    public List<TacticalPointData> Points = new();
    public List<TacticalMarkerData> Markers = new();
    public List<TacticalRallyData> Rallies = new();

    public TacticalMarkerType ActiveMarkerType = TacticalMarkerType.None;
    public event Action<Vector2, TacticalMarkerType>? OnPlaceMarkerRequested;

    public float Zoom = 0.6f;
    public Vector2 Pan = Vector2.Zero;

    private bool _isDragging;
    private Vector2 _lastMousePos;
    private bool _initializedPan;

    public Vector2 BaseTextureSize => new(1696, 1344);

    public TacticalMapControl()
    {
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Stop;

        var cache = IoCManager.Resolve<IResourceCache>();
        _mapTexture = cache.GetResource<TextureResource>("/Textures/_Chechnya/chechwinter_tactical_map.png").Texture;
        _font = new VectorFont(cache.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf"), 11);
        _boldFont = new VectorFont(cache.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"), 12);
    }

    public void CenterOnPlayer()
    {
        var normX = (PlayerPos.X - MinX) / MapWidthWorld;
        var normY = (MaxY - PlayerPos.Y) / MapHeightWorld;
        var targetCenter = new Vector2(normX * BaseTextureSize.X * Zoom, normY * BaseTextureSize.Y * Zoom);
        Pan = (PixelSize / 2f) - targetCenter;
        _initializedPan = true;
    }

    public void SetZoom(float newZoom)
    {
        var centerScreen = PixelSize / 2f;
        var oldZoom = Zoom;
        Zoom = Math.Clamp(newZoom, 0.3f, 3.5f);
        Pan = centerScreen - (centerScreen - Pan) * (Zoom / oldZoom);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function == EngineKeyFunctions.Use)
        {
            if (ActiveMarkerType != TacticalMarkerType.None)
            {
                var worldPos = ScreenToWorld(args.RelativePixelPosition);
                OnPlaceMarkerRequested?.Invoke(worldPos, ActiveMarkerType);
                return;
            }

            _isDragging = true;
            _lastMousePos = args.PointerLocation.Position;
        }
    }

    private Vector2 ScreenToWorld(Vector2 screenPos)
    {
        var normX = (screenPos.X - Pan.X) / (BaseTextureSize.X * Zoom);
        var normY = (screenPos.Y - Pan.Y) / (BaseTextureSize.Y * Zoom);
        return new Vector2(
            MinX + normX * MapWidthWorld,
            MaxY - normY * MapHeightWorld
        );
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.Use)
        {
            _isDragging = false;
        }
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_isDragging)
        {
            Pan += args.Relative * UIScale;
        }
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        var oldZoom = Zoom;
        var factor = 1f + args.Delta.Y * 0.15f;
        Zoom = Math.Clamp(Zoom * factor, 0.3f, 3.5f);

        var mousePos = args.RelativePixelPosition;
        Pan = mousePos - (mousePos - Pan) * (Zoom / oldZoom);
    }

    private Vector2 WorldToScreen(Vector2 worldPos)
    {
        var normX = (worldPos.X - MinX) / MapWidthWorld;
        var normY = (MaxY - worldPos.Y) / MapHeightWorld;
        return new Vector2(
            Pan.X + normX * (BaseTextureSize.X * Zoom),
            Pan.Y + normY * (BaseTextureSize.Y * Zoom)
        );
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (!_initializedPan && PlayerPos != Vector2.Zero)
        {
            CenterOnPlayer();
        }

        // 1. Dark Background
        handle.DrawRect(PixelSizeBox, new Color(18, 22, 28));

        // 2. Map Texture
        var mapBox = new UIBox2(Pan.X, Pan.Y, Pan.X + BaseTextureSize.X * Zoom, Pan.Y + BaseTextureSize.Y * Zoom);
        handle.DrawTextureRect(_mapTexture, mapBox);

        // 3. Draw Points & Bases
        foreach (var pt in Points)
        {
            var sPos = WorldToScreen(pt.Position);
            DrawPointMarker(handle, pt, sPos);
        }

        // 3b. Draw Faction Rally Points (R-159)
        foreach (var rally in Rallies)
        {
            var sPos = WorldToScreen(rally.Position);
            var rallyColor = rally.BlockedByEnemy ? Color.FromHex("#EF4444") : Color.FromHex("#22C55E");
            handle.DrawCircle(sPos, 7f, rallyColor);
            handle.DrawCircle(sPos, 8f, Color.White, false);
            var label = rally.BlockedByEnemy ? $"{rally.Label} (враг!)" : rally.Label;
            handle.DrawString(_boldFont, sPos + new Vector2(10f, -6f), label, rallyColor);
        }

        // 3c. Draw Officer Markers (30s)
        foreach (var marker in Markers)
        {
            var sPos = WorldToScreen(marker.Position);
            var (mColor, mLabel) = marker.Type switch
            {
                TacticalMarkerType.Enemy => (Color.FromHex("#EF4444"), $"ВРАГ ({marker.RemainingSeconds}с)"),
                TacticalMarkerType.Attack => (Color.FromHex("#F97316"), $"АТАКА ({marker.RemainingSeconds}с)"),
                TacticalMarkerType.Move => (Color.FromHex("#06B6D4"), $"СЮДА ({marker.RemainingSeconds}с)"),
                TacticalMarkerType.MortarStrike => (Color.FromHex("#DC2626"), $"МИНОМЕТ ({marker.RemainingSeconds}с)"),
                _ => (Color.White, "")
            };
            DrawTacticalMarkerIcon(handle, marker.Type, sPos, mColor);
            handle.DrawString(_boldFont, sPos + new Vector2(13f, -6f), mLabel, mColor);
        }

        // 4. Draw Living Teammates
        var teamColor = PlayerTeam == 1 ? Color.FromHex("#3B82F6") : Color.FromHex("#10B981");
        foreach (var mate in Teammates)
        {
            var sPos = WorldToScreen(mate.Position);
            // Dot
            handle.DrawCircle(sPos, 5f, teamColor);
            handle.DrawCircle(sPos, 6f, Color.White, false);
            // Label
            var label = mate.Name;
            var textPos = sPos + new Vector2(8f, -6f);
            handle.DrawString(_font, textPos, label, Color.FromHex("#E2E8F0"));
        }

        // 5. Draw Player (Self)
        if (PlayerPos != Vector2.Zero)
        {
            var pPos = WorldToScreen(PlayerPos);
            // Outer pulsing ring
            handle.DrawCircle(pPos, 9f, Color.White, false);
            handle.DrawCircle(pPos, 7f, Color.FromHex("#F59E0B"));
            handle.DrawCircle(pPos, 4f, Color.White);

            handle.DrawString(_boldFont, pPos + new Vector2(10f, -8f), "ВЫ", Color.FromHex("#FBBF24"));
        }
    }

    private static void DrawTacticalMarkerIcon(DrawingHandleScreen handle, TacticalMarkerType type, Vector2 pos, Color color)
    {
        switch (type)
        {
            case TacticalMarkerType.Enemy:
                // Helmet / hostile crosshair
                handle.DrawCircle(pos, 8f, color, false);
                handle.DrawCircle(pos, 3f, color);
                handle.DrawLine(pos + new Vector2(-11f, 0f), pos + new Vector2(-5f, 0f), color);
                handle.DrawLine(pos + new Vector2(5f, 0f), pos + new Vector2(11f, 0f), color);
                handle.DrawLine(pos + new Vector2(0f, -11f), pos + new Vector2(0f, -5f), color);
                handle.DrawLine(pos + new Vector2(0f, 5f), pos + new Vector2(0f, 11f), color);
                break;

            case TacticalMarkerType.Attack:
                // Crossed attack swords / X-strike
                handle.DrawLine(pos + new Vector2(-8f, -8f), pos + new Vector2(8f, 8f), color);
                handle.DrawLine(pos + new Vector2(8f, -8f), pos + new Vector2(-8f, 8f), color);
                handle.DrawLine(pos + new Vector2(-8f, -8f), pos + new Vector2(-3f, -8f), color);
                handle.DrawLine(pos + new Vector2(-8f, -8f), pos + new Vector2(-8f, -3f), color);
                handle.DrawLine(pos + new Vector2(8f, -8f), pos + new Vector2(3f, -8f), color);
                handle.DrawLine(pos + new Vector2(8f, -8f), pos + new Vector2(8f, -3f), color);
                break;

            case TacticalMarkerType.Move:
                // Forward movement chevron arrow
                handle.DrawLine(pos + new Vector2(0f, 9f), pos + new Vector2(0f, -8f), color);
                handle.DrawLine(pos + new Vector2(0f, -8f), pos + new Vector2(-6f, -2f), color);
                handle.DrawLine(pos + new Vector2(0f, -8f), pos + new Vector2(6f, -2f), color);
                handle.DrawCircle(pos + new Vector2(0f, 9f), 2.5f, color);
                break;

            case TacticalMarkerType.MortarStrike:
                // Double artillery target ring + full cross
                handle.DrawCircle(pos, 12f, color, false);
                handle.DrawCircle(pos, 6f, color, false);
                handle.DrawCircle(pos, 2.5f, color);
                handle.DrawLine(pos + new Vector2(-14f, 0f), pos + new Vector2(14f, 0f), color);
                handle.DrawLine(pos + new Vector2(0f, -14f), pos + new Vector2(0f, 14f), color);
                break;

            default:
                handle.DrawCircle(pos, 7f, color);
                break;
        }
    }

    private void DrawPointMarker(DrawingHandleScreen handle, TacticalPointData pt, Vector2 sPos)
    {
        if (pt.Id == "BaseRF")
        {
            // Base RF
            handle.DrawCircle(sPos, 14f, Color.FromHex("#1E3A8A"));
            handle.DrawCircle(sPos, 15f, Color.White, false);
            handle.DrawString(_boldFont, sPos + new Vector2(-22f, 16f), "БАЗА РФ", Color.FromHex("#93C5FD"));
        }
        else if (pt.Id == "BaseCRI")
        {
            // Base CRI
            handle.DrawCircle(sPos, 14f, Color.FromHex("#065F46"));
            handle.DrawCircle(sPos, 15f, Color.White, false);
            handle.DrawString(_boldFont, sPos + new Vector2(-25f, 16f), "БАЗА ЧРИ", Color.FromHex("#6EE7B7"));
        }
        else
        {
            // Points A, B, C
            Color ptColor = pt.Owner switch
            {
                1 => Color.FromHex("#2563EB"), // RF
                2 => Color.FromHex("#059669"), // CRI
                _ => Color.FromHex("#D97706")  // Neutral / Contest
            };

            handle.DrawCircle(sPos, 12f, ptColor);
            handle.DrawCircle(sPos, 13f, Color.White, false);

            var letter = pt.Id.Replace("Point", "");
            handle.DrawString(_boldFont, sPos + new Vector2(-5f, -8f), letter, Color.White);
            handle.DrawString(_font, sPos + new Vector2(-18f, 14f), pt.Name, Color.FromHex("#E2E8F0"));
        }
    }
}
