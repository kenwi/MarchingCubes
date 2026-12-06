using System.Globalization;
using System.Numerics;
using MarchingCubes.Features.Debris;
using MarchingCubes.Features.Editing;
using MarchingCubes.Features.Map;
using CameraFeature = MarchingCubes.Features.Camera.CameraFeature;
using CameraMode = MarchingCubes.Features.Camera.CameraMode;
using MarchingCubes.Features.Octree;
using MarchingCubes.Features.Physics;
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
    readonly MaterialField _materials = new();
    readonly OreSurvey _ore = new();
    readonly OreSurface _oreSurface = new();
    readonly PhysicsFeature _physics = new();
    readonly CameraFeature _camera = new();
    readonly EditingFeature _editing = new();
    readonly DebrisField _debris = new();
    readonly OctreeFeature _octree = new();
    readonly TerrainRenderer _renderer = new();
    readonly ToolsPanel _tools = new();
    readonly SettingsPanel _settings = new();
    readonly EditorStatus _status = new();
    MapStore _maps = null!;

    bool _panels = true;
    bool _waitingUpload;

    protected override void OnInitialize()
    {
        _volume.SeedTerrain();
        _camera.PlaceInitial();
        _physics.Load(Context.IsBrowser, _volume);
        _renderer.Load(Context.IsBrowser);
        _octree.Load(_volume, _camera.Position, _materials);
        _maps = MapStore.Create(Context.IsBrowser);
        _settings.ShowUpload = Context.IsBrowser && MapBrowserUpload.Begin is not null;
        if (!MapFile.CanPersist(Context.IsBrowser))
            _status.SetMapNotice(MapFile.BrowserPersistNotice);
        else if (!_physics.IsActive)
            _status.SetMapNotice("Physics unavailable");
        Context.Log.Info($"MarchingCubes ready (browser={Context.IsBrowser}, physics={_physics.IsActive}, tris={_octree.TriangleCount})");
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
        if (Raylib.IsKeyPressed(KeyboardKey.L))
            _camera.ToggleHeadlamp();
        if (Raylib.IsKeyPressed(KeyboardKey.O))
            _camera.ToggleOreOnly();
        if (Raylib.IsKeyPressed(KeyboardKey.M))
            _camera.ToggleOreMesh();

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
            if (_settings.ConsumeSave())
                SaveMap();
            if (_settings.ConsumeLoad())
                LoadMap();
            if (_settings.ConsumeUpload())
                BeginUpload();
        }

        PollUpload();

        bool overUi = _panels && (_tools.CapturesPointer || _settings.CapturesPointer);
        if (!overUi)
            _editing.AdjustRadius(Raylib.GetMouseWheelMove());

        bool captured = _camera.HandlePointer(overUi, Context.MouseCapture);
        _camera.Update(deltaTime, _volume, _physics, overUi, Context.MouseCapture);

        if (_editing.ConsumeUndo())
            ApplyHistory(_editing.History.Undo(_volume));
        if (_editing.ConsumeRedo())
            ApplyHistory(_editing.History.Redo(_volume));

        Ray aim = AimRay(width, height, captured);
        SampleAabb? edited = _editing.Apply(_volume, _materials, aim, _camera.Mode, captured, overUi, deltaTime);
        if (edited is SampleAabb box)
            MarkEdited(box);
        if (_editing.ConsumeExplode())
        {
            HemisphereSite[] planted = _editing.TakePlanted();
            if (planted.Length > 0)
            {
                _editing.BeginHistory(_volume);
                foreach (HemisphereSite site in planted)
                    _editing.History.Remember(_volume, Brush.HemisphereBounds(site));
                if (_debris.Explode(_volume, planted, _editing.ChunkCount) is SampleAabb blast)
                {
                    _editing.EndHistory(_volume);
                    MarkEdited(blast);
                    _physics.Prepare(_camera.Position);
                    foreach (HemisphereSite site in planted)
                        _physics.Prepare(site.Center);
                }
                else
                {
                    _editing.CancelHistory();
                }
            }
        }

        _debris.Tick(deltaTime, _physics, _volume);
        _physics.Step(deltaTime);
        _debris.Sync(_physics);

        Vector3? brush = _editing.HasHit ? _editing.HitPoint : null;
        _octree.Update(_camera.Position, brush);
        int focusX = Math.Clamp((int)_camera.Position.X, 0, DensityVolume.Extent);
        int focusZ = Math.Clamp((int)_camera.Position.Z, 0, DensityVolume.Extent);
        _ore.Focus(focusX, focusZ);
        _oreSurface.Focus(focusX, focusZ);
        if (_camera.OreOnly)
            _ore.Ensure(_volume);
        if (_camera.OreOnly && _camera.OreMesh)
            _oreSurface.Step(_volume, 48);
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
        if (_camera.OreOnly && _camera.OreMesh && _oreSurface.IsComplete)
            _renderer.DrawOre(_oreSurface, _oreSurface.Meshes);
        else if (_camera.OreOnly)
            _renderer.DrawOre(_ore, _ore.Meshes);
        else
            _renderer.Draw(_octree, _camera);
        foreach (HemisphereSite pending in _editing.Planted)
            DrawHemisphereWire(pending.Center, pending.Axis, pending.Radius, new Color((byte)240, (byte)120, (byte)48, (byte)255));
        if (!_camera.OreOnly && _editing.HasHit && _editing.Tool == SculptTool.Hemisphere)
            DrawHemisphereWire(_editing.HitPoint, _editing.HitNormal, _editing.Radius, new Color((byte)255, (byte)210, (byte)90, (byte)255));
        _renderer.PrepareLit(_camera);
        _debris.Draw(_renderer.LitMaterial);
        if (!_camera.OreOnly && _editing.HasHit && _editing.Tool != SculptTool.Hemisphere)
        {
            bool carve = Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift);
            if (Brush.IsInstant(_editing.Tool))
                DrawStampWire(_editing.HitPoint, _editing.Radius, _editing.Tool, carve);
            else
            {
                _renderer.DrawBrush(
                    _octree,
                    _editing.HitPoint,
                    _editing.Radius,
                    _editing.Strength,
                    _editing.Falloff,
                    0f,
                    0f,
                    false);
            }
        }

        Raylib.EndMode3D();

        if (_panels)
        {
            _tools.Draw(_editing);
            _settings.Notice = _status.MapNotice;
            _settings.Draw(
                width,
                height,
                _camera,
                _octree,
                _renderer.Sun,
                _physics.IsActive,
                MapFile.CanPersist(Context.IsBrowser));
        }

        _status.Draw(width, _editing.Tool, _octree.QueuedRemesh, _editing.Planted.Count, EditingFeature.MaxPlanted);
        DrawHud(width, height);
        Raylib.EndDrawing();
    }

    public override void Dispose()
    {
        _debris.Dispose();
        _octree.Dispose();
        _physics.Dispose();
        _renderer.Dispose();
    }

    void SaveMap()
    {
        if (!MapFile.CanPersist(Context.IsBrowser))
        {
            _status.SetMapNotice(MapFile.BrowserPersistNotice);
            Context.Log.Info("Map save skipped: no durable filesystem in the browser");
            return;
        }

        int slot = _settings.SelectedSlot;
        byte[] bytes;
        try
        {
            bytes = MapFile.ToBytes(_volume, _materials);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _status.SetMapNotice("Save failed");
            Context.Log.Info($"Map save failed ({MapSlots.Label(slot)}): {ex.Message}");
            return;
        }

        if (!_maps.Storage.TrySave(slot, bytes, out string error))
        {
            _status.SetMapNotice("Save failed");
            Context.Log.Info($"Map save failed ({MapSlots.Label(slot)}): {error}");
            return;
        }

        MapBrowserUpload.Download?.Invoke(MapSlots.FileName(slot), bytes);
        _status.SetMapNotice($"Saved  {MapSlots.Label(slot)}");
        Context.Log.Info($"Saved map {MapSlots.Label(slot)}");
    }

    void LoadMap()
    {
        if (!MapFile.CanPersist(Context.IsBrowser))
        {
            _status.SetMapNotice(MapFile.BrowserPersistNotice);
            Context.Log.Info("Map load skipped: no durable filesystem in the browser");
            return;
        }

        int slot = _settings.SelectedSlot;
        if (!_maps.TryLoad(_volume, _materials, slot, out string error))
        {
            _status.SetMapNotice(error.Length > 0 ? error : "No map");
            if (!string.Equals(error, "No map", StringComparison.Ordinal))
                Context.Log.Info($"Map load failed ({MapSlots.Label(slot)}): {error}");
            return;
        }

        ApplyLoadedMap();
        _status.SetMapNotice($"Loaded  {MapSlots.Label(slot)}");
        Context.Log.Info($"Loaded map {MapSlots.Label(slot)}");
    }

    void BeginUpload()
    {
        if (MapBrowserUpload.Begin is null)
            return;

        MapBrowserUpload.Begin();
        _waitingUpload = true;
        _status.SetMapNotice("Pick a map");
    }

    void PollUpload()
    {
        if (!_waitingUpload || MapBrowserUpload.TryTake is null)
            return;

        if (!MapBrowserUpload.TryTake(out byte[] bytes, out string error))
        {
            if (error.Length > 0)
            {
                _waitingUpload = false;
                _status.SetMapNotice("Upload failed");
                Context.Log.Info($"Map upload failed: {error}");
            }

            return;
        }

        _waitingUpload = false;
        int slot = _settings.SelectedSlot;
        if (!_maps.Storage.TrySave(slot, bytes, out string saveError))
        {
            _status.SetMapNotice("Save failed");
            Context.Log.Info($"Map upload store failed ({MapSlots.Label(slot)}): {saveError}");
            return;
        }

        if (!MapFile.TryLoad(_volume, _materials, bytes))
        {
            _status.SetMapNotice("Broken map");
            Context.Log.Info($"Map upload was not a valid map for {MapSlots.Label(slot)}");
            return;
        }

        ApplyLoadedMap();
        _status.SetMapNotice($"Loaded  {MapSlots.Label(slot)}");
        Context.Log.Info($"Uploaded map into {MapSlots.Label(slot)}");
    }

    void ApplyLoadedMap()
    {
        _editing.TakePlanted();
        _editing.CancelHistory();
        _editing.History.Clear();
        _debris.Clear();
        _physics.ClearDebris();
        _ore.Invalidate();
        _oreSurface.Reset();
        _octree.Reload(_camera.Position);
        _physics.DiscardTerrain();
        _physics.Prepare(_camera.Position);
    }

    void ApplyHistory(SampleAabb? box)
    {
        if (box is not SampleAabb restored)
            return;

        MarkEdited(restored);
        _ore.Invalidate();
        _oreSurface.Reset();
        _physics.Prepare(_camera.Position);
    }

    void MarkEdited(SampleAabb box)
    {
        _octree.MarkEdited(box.X0, box.Y0, box.Z0, box.X1, box.Y1, box.Z1);
        _physics.MarkEdited(box.X0, box.Y0, box.Z0, box.X1, box.Y1, box.Z1);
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

    static void DrawStampWire(Vector3 center, float radius, SculptTool tool, bool carve)
    {
        var color = carve
            ? new Color((byte)240, (byte)70, (byte)60, (byte)255)
            : new Color((byte)255, (byte)210, (byte)90, (byte)255);
        Rlgl.DisableDepthTest();
        if (tool == SculptTool.Box)
        {
            float size = radius * 2f;
            Raylib.DrawCubeWires(center, size, size, size, color);
        }
        else
        {
            Raylib.DrawSphereWires(center, radius, 16, 16, color);
            Raylib.DrawSphereWires(center, radius * (1f + Brush.SphereBlend), 12, 12, new Color(color.R, color.G, color.B, (byte)90));
        }

        Rlgl.EnableDepthTest();
    }

    static void DrawHemisphereWire(Vector3 center, Vector3 axis, float radius, Color color)
    {
        if (axis.LengthSquared() < 1e-8f)
            axis = Vector3.UnitY;
        else
            axis = Vector3.Normalize(axis);

        Vector3 helper = MathF.Abs(axis.Y) < 0.95f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 tangent = Vector3.Normalize(Vector3.Cross(axis, helper));
        Vector3 bitangent = Vector3.Cross(axis, tangent);
        const int slices = 12;
        const int stacks = 6;

        Vector3 Point(float polar, float azimuth)
        {
            float sp = MathF.Sin(polar);
            float cp = MathF.Cos(polar);
            Vector3 dir = axis * cp + (tangent * MathF.Cos(azimuth) + bitangent * MathF.Sin(azimuth)) * sp;
            return center + dir * radius;
        }

        Rlgl.DisableDepthTest();
        for (int slice = 0; slice < slices; slice++)
        {
            float azimuth = slice * MathF.Tau / slices;
            Vector3 previous = Point(MathF.PI * 0.5f, azimuth);
            for (int stack = 1; stack <= stacks; stack++)
            {
                float polar = MathF.PI * 0.5f + MathF.PI * 0.5f * stack / stacks;
                Vector3 next = Point(polar, azimuth);
                Raylib.DrawLine3D(previous, next, color);
                previous = next;
            }
        }

        for (int stack = 0; stack <= stacks; stack++)
        {
            float polar = MathF.PI * 0.5f + MathF.PI * 0.5f * stack / stacks;
            Vector3 previous = Point(polar, 0f);
            for (int slice = 1; slice <= slices; slice++)
            {
                Vector3 next = Point(polar, slice * MathF.Tau / slices);
                Raylib.DrawLine3D(previous, next, color);
                previous = next;
            }
        }

        Rlgl.EnableDepthTest();
    }

    void DrawHud(int width, int height)
    {
        string line =
            $"{_camera.Mode}   r {_editing.Radius.ToString("0.0", CultureInfo.InvariantCulture)}"
            + $"   leaves {_octree.ActiveLeaves}   tris {_octree.TriangleCount}"
            + $"   H panels  Tab camera  V view  L lamp  M mesh  {(_camera.RollEnabled ? "Q/E roll" : "roll off")}  X level";
        Raylib.DrawText(line, 16, height - 28, 16, new Color(16, 18, 22, 230));
        Raylib.DrawText($"Gold {_volume.GoldCollected}", 16, height - 52, 18, new Color(230, 190, 70, 255));
        Raylib.DrawText($"Silver {_volume.SilverCollected}", 120, height - 52, 18, new Color(198, 204, 214, 255));
        Raylib.DrawText($"Coal {_volume.CoalCollected}", 240, height - 52, 18, new Color(110, 108, 106, 255));
        Raylib.DrawText($"Clay {_volume.ClayCollected}", 340, height - 52, 18, new Color(186, 122, 82, 255));
        Raylib.DrawText($"Crystal {_volume.CrystalCollected}", 430, height - 52, 18, new Color(120, 165, 230, 255));
        if (_camera.OreOnly && _ore.IsBuilt)
        {
            Raylib.DrawText($"Gold ~ {_ore.Gold}", 16, height - 76, 18, new Color(230, 190, 70, 255));
            Raylib.DrawText($"Silver ~ {_ore.Silver}", 130, height - 76, 18, new Color(198, 204, 214, 255));
            Raylib.DrawText($"Coal ~ {_ore.Coal}", 250, height - 76, 18, new Color(110, 108, 106, 255));
            Raylib.DrawText($"Clay ~ {_ore.Clay}", 360, height - 76, 18, new Color(186, 122, 82, 255));
            Raylib.DrawText($"Crystal ~ {_ore.Crystal}", 460, height - 76, 18, new Color(120, 165, 230, 255));
            if (_camera.OreMesh && !_oreSurface.IsComplete)
                Raylib.DrawText($"Meshing veins {_oreSurface.ChunksDone} / {OreSurface.ChunkCount}", 16, height - 100, 18, new Color(210, 214, 220, 255));
        }
        _ = width;
    }
}
