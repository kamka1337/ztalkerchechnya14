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
        _font = new VectorFont(cache.GetResource<FontResource>("/EngineFonts/NotoSans/NotoSans-Regular.ttf"), 11);
        _boldFont = new VectorFont(cache.GetResource<FontResource>("/EngineFonts/NotoSans/NotoSans-Bold.ttf"), 12);
    }

    public void CenterOnPlayer()
    {
        var normX = (PlayerPos.X - MinX) / MapWidthWorld;
        var normY = (MaxY - PlayerPos.Y) / MapHeightWorld;
        var targetCenter = new Vector2(normX * BaseTextureSize.X * Zoom, normY * BaseTextureSize.Y * Zoom);
        Pan = (Size / 2f) - targetCenter;
        _initializedPan = true;
    }

    public void SetZoom(float newZoom)
    {
        var centerScreen = Size / 2f;
        var oldZoom = Zoom;
        Zoom = Math.Clamp(newZoom, 0.3f, 3.5f);
        Pan = centerScreen - (centerScreen - Pan) * (Zoom / oldZoom);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function == EngineKeyFunctions.Use)
        {
            _isDragging = true;
            _lastMousePos = args.PointerLocation.Position;
        }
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
            Pan += args.Relative;
        }
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        var oldZoom = Zoom;
        var factor = 1f + args.Delta.Y * 0.15f;
        Zoom = Math.Clamp(Zoom * factor, 0.3f, 3.5f);

        var mousePos = args.RelativePosition;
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
        handle.DrawRect(new UIBox2(Vector2.Zero, Size), new Color(18, 22, 28));

        // 2. Map Texture
        var mapBox = new UIBox2(Pan.X, Pan.Y, Pan.X + BaseTextureSize.X * Zoom, Pan.Y + BaseTextureSize.Y * Zoom);
        handle.DrawTextureRect(_mapTexture, mapBox);

        // 3. Draw Points & Bases
        foreach (var pt in Points)
        {
            var sPos = WorldToScreen(pt.Position);
            DrawPointMarker(handle, pt, sPos);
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
