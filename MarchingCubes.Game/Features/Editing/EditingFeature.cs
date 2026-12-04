using System.Numerics;
using MarchingCubes.Features.Terrain;
using Raylib_cs;
using CameraMode = MarchingCubes.Features.Camera.CameraMode;

namespace MarchingCubes.Features.Editing;

public sealed class EditingFeature
{
    public SculptTool Tool { get; set; } = SculptTool.Add;
    public float Radius { get; set; } = 4f;
    public float Strength { get; set; } = 0.55f;
    public float Falloff { get; set; } = 1f;
    public int ChunkCount { get; set; } = 48;
    bool _stroke;

    public bool HasHit { get; private set; }
    public Vector3 HitPoint { get; private set; }
    public Vector3 HitNormal { get; private set; } = Vector3.UnitY;
    readonly List<HemisphereSite> _planted = new();
    public IReadOnlyList<HemisphereSite> Planted => _planted;
    bool _explodeRequested;
    const int MaxPlanted = 12;

    public void HandleKeys()
    {
        if (Raylib.IsKeyPressed(KeyboardKey.One)) Tool = SculptTool.Add;
        if (Raylib.IsKeyPressed(KeyboardKey.Two)) Tool = SculptTool.Subtract;
        if (Raylib.IsKeyPressed(KeyboardKey.Three)) Tool = SculptTool.Smooth;
        if (Raylib.IsKeyPressed(KeyboardKey.Four)) Tool = SculptTool.Flatten;
        if (Raylib.IsKeyPressed(KeyboardKey.Five)) Tool = SculptTool.Sphere;
        if (Raylib.IsKeyPressed(KeyboardKey.Six)) Tool = SculptTool.Box;
        if (Raylib.IsKeyPressed(KeyboardKey.Seven)) Tool = SculptTool.Hemisphere;
        if (Raylib.IsKeyPressed(KeyboardKey.G)) RequestExplode();

        if (Raylib.IsKeyPressed(KeyboardKey.LeftBracket))
            Radius = Math.Clamp(Radius - 0.5f, 0.5f, 16f);
        if (Raylib.IsKeyPressed(KeyboardKey.RightBracket))
            Radius = Math.Clamp(Radius + 0.5f, 0.5f, 16f);
        if (Raylib.IsKeyPressed(KeyboardKey.Minus))
            Strength = Math.Clamp(Strength - 0.05f, 0.05f, 1f);
        if (Raylib.IsKeyPressed(KeyboardKey.Equal))
            Strength = Math.Clamp(Strength + 0.05f, 0.05f, 1f);
    }

    public void AdjustRadius(float wheel)
    {
        if (wheel == 0f)
            return;
        Radius = Math.Clamp(Radius + wheel * 0.45f, 0.5f, 16f);
    }

    public SampleAabb? Apply(
        DensityVolume volume,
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
        if (!down || pointerOverUi)
            _stroke = false;
        else if (pressed)
            _stroke = mode != CameraMode.FirstPerson || pointerCaptured;

        if (!_stroke || !HasHit)
            return null;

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

        if (Brush.IsInstant(Tool))
        {
            if (!pressed)
                return null;
            bool remove = Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift);
            return Brush.StampShape(volume, Tool, HitPoint, Radius, remove);
        }

        return Brush.Apply(volume, Tool, HitPoint, Radius, Strength, Falloff, deltaTime, HitPoint, HitNormal);
    }

    public void RequestExplode() => _explodeRequested = true;

    public bool ConsumeExplode()
    {
        bool requested = _explodeRequested;
        _explodeRequested = false;
        return requested;
    }

    public HemisphereSite[] TakePlanted()
    {
        if (_planted.Count == 0)
            return [];
        var copy = _planted.ToArray();
        _planted.Clear();
        return copy;
    }
}
