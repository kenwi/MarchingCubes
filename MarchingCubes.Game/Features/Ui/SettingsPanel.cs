using System.Globalization;
using System.Numerics;
using MarchingCubes.Features.Map;
using MarchingCubes.Features.Octree;
using MarchingCubes.Features.Rendering;
using MarchingCubes.Features.Terrain;
using Raylib_cs;
using CameraFeature = MarchingCubes.Features.Camera.CameraFeature;
using CameraMode = MarchingCubes.Features.Camera.CameraMode;

namespace MarchingCubes.Features.Ui;

public sealed class SettingsPanel
{
    const int Width = 300;
    const int Margin = 12;

    int _slider;
    bool _saveRequested;
    bool _loadRequested;
    bool _uploadRequested;

    public bool Collapsed { get; private set; }
    public bool CapturesPointer { get; private set; }
    public string Notice { get; set; } = "";
    public int SelectedSlot { get; private set; }
    public bool ShowUpload { get; set; }

    public bool ConsumeSave()
    {
        bool requested = _saveRequested;
        _saveRequested = false;
        return requested;
    }

    public bool ConsumeLoad()
    {
        bool requested = _loadRequested;
        _loadRequested = false;
        return requested;
    }

    public bool ConsumeUpload()
    {
        bool requested = _uploadRequested;
        _uploadRequested = false;
        return requested;
    }

    public void Update(
        int screenWidth,
        int screenHeight,
        CameraFeature camera,
        OctreeFeature octree,
        DensityVolume volume,
        SunLight sun,
        Vector2 mouse,
        bool pressed,
        bool down)
    {
        Rectangle toggle = ToggleRect(screenWidth);
        if (Collapsed)
        {
            if (pressed && UiWidgets.Contains(toggle, mouse))
                Collapsed = false;
            CapturesPointer = UiWidgets.Contains(toggle, mouse);
            _slider = 0;
            return;
        }

        Rectangle panel = PanelRect(screenWidth, screenHeight);
        if (pressed && UiWidgets.Contains(toggle, mouse))
        {
            Collapsed = true;
            CapturesPointer = true;
            _slider = 0;
            return;
        }

        float x = panel.X + 14;
        float y = panel.Y + 70;
        float inner = panel.Width - 28;
        var fly = new Rectangle(x, y, inner * 0.48f, 32);
        var person = new Rectangle(x + inner * 0.52f, y, inner * 0.48f, 32);
        if (pressed && UiWidgets.Contains(fly, mouse))
            camera.SetMode(CameraMode.Fly, volume);
        if (pressed && UiWidgets.Contains(person, mouse))
            camera.SetMode(CameraMode.FirstPerson, volume);

        y += 40;
        var roll = new Rectangle(x, y, inner, 32);
        if (pressed && UiWidgets.Contains(roll, mouse))
            camera.SetRollEnabled(!camera.RollEnabled);

        y += 40;
        var lamp = new Rectangle(x, y, inner, 32);
        if (pressed && UiWidgets.Contains(lamp, mouse))
            camera.ToggleHeadlamp();

        y += 40;
        var ore = new Rectangle(x, y, inner, 32);
        if (pressed && UiWidgets.Contains(ore, mouse))
            camera.ToggleOreOnly();

        y += 40;
        var surface = new Rectangle(x, y, inner, 32);
        if (pressed && UiWidgets.Contains(surface, mouse))
            camera.ToggleOreMesh();

        y += 44;
        OctreeParams parms = octree.Params;
        var enable = new Rectangle(x, y, inner, 32);
        if (pressed && UiWidgets.Contains(enable, mouse))
            parms = parms with { Enabled = !parms.Enabled };

        y += 44;
        float depth = ReadSlider(new Rectangle(x, y, inner, 40), parms.MaxDepth, 0f, OctreeParams.MaxAllowedDepth, 1, mouse, down);
        parms = parms with { MaxDepth = (int)MathF.Round(depth) };

        y += 52;
        parms = parms with { LodFactor = ReadSlider(new Rectangle(x, y, inner, 40), parms.LodFactor, 0.4f, 8f, 2, mouse, down) };

        y += 52;
        parms = parms with { SkirtDepth = ReadSlider(new Rectangle(x, y, inner, 40), parms.SkirtDepth, 0f, 2f, 3, mouse, down) };

        y += 52;
        sun.ElevationDegrees = ReadSlider(new Rectangle(x, y, inner, 40), sun.ElevationDegrees, -10f, 80f, 4, mouse, down);

        y += 78;
        float buttonWidth = (inner - 8) / 3f;
        parms = PickView(parms, MeshDebugView.Solid, new Rectangle(x, y, buttonWidth, 32), mouse, pressed);
        parms = PickView(parms, MeshDebugView.Wireframe, new Rectangle(x + buttonWidth + 4, y, buttonWidth, 32), mouse, pressed);
        parms = PickView(parms, MeshDebugView.Overlay, new Rectangle(x + (buttonWidth + 4) * 2, y, buttonWidth, 32), mouse, pressed);

        MapControls(panel, out Rectangle[] slots, out Rectangle save, out Rectangle load, out Rectangle upload);
        if (pressed)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (UiWidgets.Contains(slots[i], mouse))
                    SelectedSlot = i;
            }

            if (UiWidgets.Contains(save, mouse))
                _saveRequested = true;
            if (UiWidgets.Contains(load, mouse))
                _loadRequested = true;
            if (ShowUpload && UiWidgets.Contains(upload, mouse))
                _uploadRequested = true;
        }

        octree.Params = parms.Clamp();
        CapturesPointer = UiWidgets.Contains(panel, mouse) || _slider != 0;
    }

    public void Draw(
        int screenWidth,
        int screenHeight,
        CameraFeature camera,
        OctreeFeature octree,
        SunLight sun,
        bool physicsActive = true,
        bool canPersist = true)
    {
        Rectangle toggle = ToggleRect(screenWidth);
        if (Collapsed)
        {
            UiWidgets.Button(toggle, "Settings", false, default, false);
            return;
        }

        Rectangle panel = PanelRect(screenWidth, screenHeight);
        Raylib.DrawRectangleRec(panel, UiWidgets.Panel);
        UiWidgets.Button(toggle, "Settings", true, default, false);

        float x = panel.X + 14;
        float y = panel.Y + 48;
        float inner = panel.Width - 28;
        Raylib.DrawText("Camera", (int)x, (int)y, 16, UiWidgets.Muted);
        y += 22;
        UiWidgets.Button(new Rectangle(x, y, inner * 0.48f, 32), "6DOF", camera.Mode == CameraMode.Fly, default, false);
        UiWidgets.Button(new Rectangle(x + inner * 0.52f, y, inner * 0.48f, 32), "First person", camera.Mode == CameraMode.FirstPerson, default, false);

        y += 40;
        UiWidgets.Button(new Rectangle(x, y, inner, 32), camera.RollEnabled ? "Roll  on" : "Roll  off", camera.RollEnabled, default, false);

        y += 40;
        UiWidgets.Button(new Rectangle(x, y, inner, 32), camera.HeadlampEnabled ? "Headlamp  on" : "Headlamp  off", camera.HeadlampEnabled, default, false);

        y += 40;
        UiWidgets.Button(new Rectangle(x, y, inner, 32), camera.OreOnly ? "Veins only  on" : "Veins only  off", camera.OreOnly, default, false);

        y += 40;
        UiWidgets.Button(new Rectangle(x, y, inner, 32), camera.OreMesh ? "Vein surface  on" : "Vein surface  off", camera.OreMesh, default, false);

        y += 44;
        OctreeParams parms = octree.Params;
        UiWidgets.Button(new Rectangle(x, y, inner, 32), parms.Enabled ? "Octree LOD  on" : "Octree LOD  off", parms.Enabled, default, false);

        y += 44;
        DrawSlider(new Rectangle(x, y, inner, 40), "Max depth", parms.MaxDepth, 0f, OctreeParams.MaxAllowedDepth, parms.MaxDepth.ToString(CultureInfo.InvariantCulture));
        y += 52;
        DrawSlider(new Rectangle(x, y, inner, 40), "LOD factor", parms.LodFactor, 0.4f, 8f, parms.LodFactor.ToString("0.00", CultureInfo.InvariantCulture));
        y += 52;
        DrawSlider(new Rectangle(x, y, inner, 40), "Skirt depth", parms.SkirtDepth, 0f, 2f, parms.SkirtDepth.ToString("0.00", CultureInfo.InvariantCulture));
        y += 52;
        DrawSlider(new Rectangle(x, y, inner, 40), "Sun elevation", sun.ElevationDegrees, -10f, 80f, sun.ElevationDegrees.ToString("0", CultureInfo.InvariantCulture));

        y += 56;
        Raylib.DrawText("Mesh view", (int)x, (int)y, 16, UiWidgets.Muted);
        y += 22;
        float buttonWidth = (inner - 8) / 3f;
        UiWidgets.Button(new Rectangle(x, y, buttonWidth, 32), "Solid", parms.DebugView == MeshDebugView.Solid, default, false);
        UiWidgets.Button(new Rectangle(x + buttonWidth + 4, y, buttonWidth, 32), "Wire", parms.DebugView == MeshDebugView.Wireframe, default, false);
        UiWidgets.Button(new Rectangle(x + (buttonWidth + 4) * 2, y, buttonWidth, 32), "Overlay", parms.DebugView == MeshDebugView.Overlay, default, false);

        y += 46;
        string stats = $"Leaves {octree.ActiveLeaves}   Tris {octree.TriangleCount}";
        Raylib.DrawText(stats, (int)x, (int)y, 16, UiWidgets.Text);
        y += 22;
        string motion = physicsActive ? "Physics  Box3D" : "Physics  density walker";
        Raylib.DrawText(motion, (int)x, (int)y, 16, UiWidgets.Muted);
        if (!canPersist)
        {
            y += 20;
            Raylib.DrawText(MapFile.BrowserPersistNotice, (int)x, (int)y, 16, UiWidgets.Muted);
        }

        MapControls(panel, out Rectangle[] slots, out Rectangle save, out Rectangle load, out Rectangle upload);
        Raylib.DrawText("Map", (int)x, (int)(slots[0].Y - 22), 16, UiWidgets.Muted);
        for (int i = 0; i < slots.Length; i++)
            UiWidgets.Button(slots[i], $"{i + 1}", SelectedSlot == i, default, false);

        if (Notice.Length > 0)
            Raylib.DrawText(Notice, (int)x, (int)(save.Y - 22), 16, UiWidgets.Muted);
        UiWidgets.Button(save, "Save", false, default, false);
        UiWidgets.Button(load, "Load", false, default, false);
        if (ShowUpload)
            UiWidgets.Button(upload, "Upload", false, default, false);
    }

    float ReadSlider(Rectangle rect, float value, float min, float max, int id, Vector2 mouse, bool down) =>
        UiWidgets.ApplySlider(rect, value, min, max, id, ref _slider, mouse, down);

    static void DrawSlider(Rectangle rect, string label, float value, float min, float max, string readout) =>
        UiWidgets.DrawSlider(rect, label, value, min, max, readout);

    static OctreeParams PickView(OctreeParams parms, MeshDebugView view, Rectangle rect, Vector2 mouse, bool pressed)
    {
        if (pressed && UiWidgets.Contains(rect, mouse))
            return parms with { DebugView = view };
        return parms;
    }

    void MapControls(Rectangle panel, out Rectangle[] slots, out Rectangle save, out Rectangle load, out Rectangle upload)
    {
        float x = panel.X + 14;
        float inner = panel.Width - 28;
        float bottom = ShowUpload ? 118f : 86f;
        float slotY = panel.Y + panel.Height - bottom;
        float slotWidth = (inner - 8) / MapSlots.Count;
        slots = new Rectangle[MapSlots.Count];
        for (int i = 0; i < MapSlots.Count; i++)
            slots[i] = new Rectangle(x + i * (slotWidth + 4), slotY, slotWidth, 28);

        float rowY = slotY + 36;
        if (ShowUpload)
        {
            float width = (inner - 16) / 3f;
            save = new Rectangle(x, rowY, width, 32);
            load = new Rectangle(x + width + 8, rowY, width, 32);
            upload = new Rectangle(x + (width + 8) * 2, rowY, width, 32);
        }
        else
        {
            float width = (inner - 8) * 0.5f;
            save = new Rectangle(x, rowY, width, 32);
            load = new Rectangle(x + width + 8, rowY, width, 32);
            upload = default;
        }
    }

    static Rectangle ToggleRect(int screenWidth) => new(screenWidth - Margin - 108, Margin, 108, 28);

    static Rectangle PanelRect(int screenWidth, int screenHeight) =>
        new(screenWidth - Margin - Width, Margin, Width, Math.Min(820, screenHeight - Margin * 2));
}
