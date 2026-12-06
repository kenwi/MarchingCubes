using System.Numerics;
using MarchingCubes.Features.Terrain;
using Raylib_cs;
using CameraMode = MarchingCubes.Features.Camera.CameraMode;

namespace MarchingCubes.Features.Editing;

public sealed class EditingFeature
{
    public SculptTool Tool { get; set; } = SculptTool.Add;
    public SurfaceMaterial PaintMaterial { get; set; } = SurfaceMaterial.Grass;
    public float Radius { get; set; } = 4f;
    public float Strength { get; set; } = 0.55f;
    public float Falloff { get; set; } = 1f;
    public int ChunkCount { get; set; } = 48;
    bool _stroke;
    bool _historyOpen;
    bool _undoRequested;
    bool _redoRequested;

    public EditHistory History { get; } = new();
    public bool HasHit { get; private set; }
    public Vector3 HitPoint { get; private set; }
    public Vector3 HitNormal { get; private set; } = Vector3.UnitY;
    readonly List<HemisphereSite> _planted = new();
    public IReadOnlyList<HemisphereSite> Planted => _planted;
    bool _explodeRequested;
    public const int MaxPlanted = 12;

    public void HandleKeys()
    {
        if (Raylib.IsKeyPressed(KeyboardKey.One)) Tool = SculptTool.Add;
        if (Raylib.IsKeyPressed(KeyboardKey.Two)) Tool = SculptTool.Subtract;
        if (Raylib.IsKeyPressed(KeyboardKey.Three)) Tool = SculptTool.Smooth;
        if (Raylib.IsKeyPressed(KeyboardKey.Four)) Tool = SculptTool.Flatten;
        if (Raylib.IsKeyPressed(KeyboardKey.Five)) Tool = SculptTool.Sphere;
        if (Raylib.IsKeyPressed(KeyboardKey.Six)) Tool = SculptTool.Box;
        if (Raylib.IsKeyPressed(KeyboardKey.Seven)) Tool = SculptTool.Hemisphere;
        if (Raylib.IsKeyPressed(KeyboardKey.Eight)) Tool = SculptTool.Paint;
        if (Raylib.IsKeyPressed(KeyboardKey.G)) RequestExplode();
        if (Tool == SculptTool.Paint && Raylib.IsKeyPressed(KeyboardKey.T))
            CyclePaintMaterial();

        if (Raylib.IsKeyPressed(KeyboardKey.LeftBracket))
            Radius = Math.Clamp(Radius - 0.5f, 0.5f, 16f);
        if (Raylib.IsKeyPressed(KeyboardKey.RightBracket))
            Radius = Math.Clamp(Radius + 0.5f, 0.5f, 16f);
        if (Raylib.IsKeyPressed(KeyboardKey.Minus))
            Strength = Math.Clamp(Strength - 0.05f, 0.05f, 1f);
        if (Raylib.IsKeyPressed(KeyboardKey.Equal))
            Strength = Math.Clamp(Strength + 0.05f, 0.05f, 1f);

        bool ctrl = Raylib.IsKeyDown(KeyboardKey.LeftControl) || Raylib.IsKeyDown(KeyboardKey.RightControl);
        if (ctrl && Raylib.IsKeyPressed(KeyboardKey.Z))
            RequestUndo();
        if (ctrl && Raylib.IsKeyPressed(KeyboardKey.Y))
            RequestRedo();
    }

    public void AdjustRadius(float wheel)
    {
        if (wheel == 0f)
            return;
        Radius = Math.Clamp(Radius + wheel * 0.45f, 0.5f, 16f);
    }

    public SampleAabb? Apply(
        DensityVolume volume,
        MaterialField materials,
        Ray ray,
        CameraMode mode,
        bool pointerCaptured,
        bool pointerOverUi,
        float deltaTime)
    {
        Vector3 direction = ray.Direction;
        HasHit = DensityRaycast.TryHit(volume, ray.Position, direction, 240f, out Vector3 point, out Vector3 normal);
        if (HasHit)
        {
            HitPoint = point;
            HitNormal = normal;
        }

        bool pressed = Raylib.IsMouseButtonPressed(MouseButton.Left);
        bool down = Raylib.IsMouseButtonDown(MouseButton.Left);
        bool wasStroke = _stroke;
        if (!down || pointerOverUi)
            _stroke = false;
        else if (pressed)
            _stroke = mode != CameraMode.FirstPerson || pointerCaptured;

        if (!_stroke)
        {
            if (wasStroke)
                EndHistory(volume);
            return null;
        }

        if (Tool == SculptTool.Hemisphere)
        {
            if (pressed)
            {
                Vector3 axis = HitNormal;
                axis = axis.LengthSquared() < 1e-8f ? Vector3.UnitY : Vector3.Normalize(axis);
                if (_planted.Count >= MaxPlanted)
                    _planted.RemoveAt(0);
                _planted.Add(new HemisphereSite(HitPoint, axis, Radius));
            }

            return null;
        }

        if (!HasHit)
            return null;

        if (Brush.IsPaint(Tool))
        {
            SurfaceMaterial paint = PaintMaterial == SurfaceMaterial.None
                ? SurfaceMaterial.Grass
                : PaintMaterial;
            return Brush.Paint(materials, paint, HitPoint, Radius, Falloff);
        }

        if (Brush.IsInstant(Tool))
        {
            if (!pressed)
                return null;
            bool remove = Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift);
            BeginHistory(volume);
            SampleAabb stampBounds = Brush.StampBounds(Tool, HitPoint, Radius);
            History.Remember(volume, stampBounds);
            SampleAabb edited = Brush.StampShape(volume, Tool, HitPoint, Radius, remove);
            EndHistory(volume);
            return edited;
        }

        BeginHistory(volume);
        SampleAabb brushBounds = Brush.BrushBounds(HitPoint, Radius);
        History.Remember(volume, brushBounds);
        return Brush.Apply(volume, Tool, HitPoint, Radius, Strength, Falloff, deltaTime, HitPoint, HitNormal);
    }

    public void RequestExplode() => _explodeRequested = true;

    public bool ConsumeExplode()
    {
        bool requested = _explodeRequested;
        _explodeRequested = false;
        return requested;
    }

    public void RequestUndo() => _undoRequested = true;
    public void RequestRedo() => _redoRequested = true;

    public bool ConsumeUndo()
    {
        bool requested = _undoRequested;
        _undoRequested = false;
        return requested;
    }

    public bool ConsumeRedo()
    {
        bool requested = _redoRequested;
        _redoRequested = false;
        return requested;
    }

    public void BeginHistory(DensityVolume volume)
    {
        if (_historyOpen)
            return;
        History.Begin(volume);
        _historyOpen = true;
    }

    public void EndHistory(DensityVolume volume)
    {
        if (!_historyOpen)
            return;
        History.Commit(volume);
        _historyOpen = false;
    }

    public void CancelHistory()
    {
        if (!_historyOpen)
            return;
        History.Cancel();
        _historyOpen = false;
    }

    public HemisphereSite[] TakePlanted()
    {
        if (_planted.Count == 0)
            return [];
        var copy = _planted.ToArray();
        _planted.Clear();
        return copy;
    }

    public void CyclePaintMaterial()
    {
        PaintMaterial = PaintMaterial switch
        {
            SurfaceMaterial.Dirt => SurfaceMaterial.Rock,
            SurfaceMaterial.Rock => SurfaceMaterial.Grass,
            _ => SurfaceMaterial.Dirt,
        };
    }
}
