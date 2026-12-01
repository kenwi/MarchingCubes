using System.Globalization;
using System.Numerics;
using MarchingCubes.Features.Editing;
using CameraFeature = MarchingCubes.Features.Camera.CameraFeature;
using CameraMode = MarchingCubes.Features.Camera.CameraMode;
using MarchingCubes.Features.Octree;
using MarchingCubes.Features.Rendering;
using MarchingCubes.Features.Terrain;
using MarchingCubes.Features.Ui;
using Rayforge;
using Raylib_cs;

namespace MarchingCubes.App;

/// <summary>
/// Portable entry point. Hosts only choose this type. The slices own the landscape,
/// the octree, both cameras, sculpting, and the raylib panels.
/// </summary>
public sealed class MarchingCubesGame : GameBase
{
    readonly DensityVolume _volume = new();
    readonly CameraFeature _camera = new();
    readonly EditingFeature _editing = new();
    readonly OctreeFeature _octree = new();
    readonly TerrainRenderer _renderer = new();
    readonly ToolsPanel _tools = new();
    readonly SettingsPanel _settings = new();

    bool _panels = true;

    protected override void OnInitialize()
    {
        _volume.SeedTerrain();
        _camera.PlaceInitial();
        _renderer.Load(Context.IsBrowser);
        _octree.Load(_volume, _camera.Position);
        Context.Log.Info($"MarchingCubes ready (browser={Context.IsBrowser}, tris={_octree.TriangleCount})");
    }

    public override void Update(float deltaTime)
    {
        if (Raylib.IsKeyPressed(KeyboardKey.Escape))
        {
            if (_camera.Mode == CameraMode.FirstPerson && Context.MouseCapture.IsCaptured)
            {
                Context.MouseCapture.Release();
                return;
            }

            Context.Runtime.RequestQuit();
            return;
        }

        if (Raylib.IsKeyPressed(KeyboardKey.F))
            Context.Runtime.ToggleFullscreen();
        if (Raylib.IsKeyPressed(KeyboardKey.H))
            _panels = !_panels;
        if (Raylib.IsKeyPressed(KeyboardKey.Tab))
            _camera.ToggleMode(_volume);
        if (Raylib.IsKeyPressed(KeyboardKey.V))
            CycleView();

        _editing.HandleKeys();

        int width = Raylib.GetScreenWidth();
        int height = Raylib.GetScreenHeight();
        Vector2 mouse = Raylib.GetMousePosition();
        bool pressed = Raylib.IsMouseButtonPressed(MouseButton.Left);
        bool down = Raylib.IsMouseButtonDown(MouseButton.Left);

        if (_panels)
        {
            _tools.Update(_editing, mouse, pressed, down);
            _settings.Update(width, height, _camera, _octree, _volume, _renderer.Sun, mouse, pressed, down);
        }

        bool overUi = _panels && (_tools.CapturesPointer || _settings.CapturesPointer);
        if (!overUi)
            _editing.AdjustRadius(Raylib.GetMouseWheelMove());

        bool captured = _camera.HandlePointer(overUi, Context.MouseCapture);
        _camera.Update(deltaTime, _volume, overUi, Context.MouseCapture);

        Ray aim = AimRay(width, height, captured);
        SampleAabb? edited = _editing.Apply(_volume, aim, _camera.Mode, captured, overUi, deltaTime);
        if (edited is SampleAabb box)
            _octree.MarkEdited(box.X0, box.Y0, box.Z0, box.X1, box.Y1, box.Z1);

        _octree.Update(_camera.Position);
    }

    public override void Draw()
    {
        int width = Raylib.GetScreenWidth();
        int height = Raylib.GetScreenHeight();

        Raylib.BeginDrawing();
        Raylib.ClearBackground(new Color(8, 10, 16, 255));
        _renderer.DrawSky(width, height, _camera, _octree.Params.DebugView);
        Rlgl.SetClipPlanes(0.08f, 4000f);
        Raylib.BeginMode3D(_camera.View);
        _renderer.Draw(_octree);
        if (_editing.HasHit)
        {
            Raylib.DrawSphereWires(
                _editing.HitPoint,
                _editing.Radius,
                10,
                10,
                new Color(255, 220, 120, 255));
        }

        Raylib.EndMode3D();

        if (_panels)
        {
            _tools.Draw(_editing);
            _settings.Draw(width, height, _camera, _octree, _renderer.Sun);
        }

        DrawHud(width, height);
        Raylib.EndDrawing();
    }

    public override void Dispose()
    {
        _octree.Dispose();
        _renderer.Dispose();
    }

    Ray AimRay(int width, int height, bool captured)
    {
        Vector2 pixel = _camera.Mode == CameraMode.FirstPerson && captured
            ? new Vector2(width * 0.5f, height * 0.5f)
            : Raylib.GetMousePosition();
        return Raylib.GetScreenToWorldRay(pixel, _camera.View);
    }

    void CycleView()
    {
        OctreeParams parms = _octree.Params;
        MeshDebugView next = parms.DebugView switch
        {
            MeshDebugView.Solid => MeshDebugView.Wireframe,
            MeshDebugView.Wireframe => MeshDebugView.Overlay,
            _ => MeshDebugView.Solid,
        };
        _octree.Params = parms with { DebugView = next };
    }

    void DrawHud(int width, int height)
    {
        string line =
            $"{_camera.Mode}   {_editing.Tool}   r {_editing.Radius.ToString("0.0", CultureInfo.InvariantCulture)}"
            + $"   leaves {_octree.ActiveLeaves}   tris {_octree.TriangleCount}"
            + $"   queue {_octree.QueuedRemesh}   H panels  Tab camera  V view  Q/E roll  X level";
        Raylib.DrawText(line, 16, height - 28, 16, new Color(16, 18, 22, 230));
        _ = width;
    }
}
