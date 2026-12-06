using System.Numerics;
using MarchingCubes.Features.Physics;
using MarchingCubes.Features.Terrain;
using Rayforge;
using Raylib_cs;

namespace MarchingCubes.Features.Camera;

public sealed class CameraFeature
{
    const float PitchLimit = 1.45f;
    const float LookSensitivity = 0.0032f;
    const float WalkSpeed = 6.5f;
    const float SprintSpeed = 14f;

    readonly SixDofCamera _fly = new();
    Vector3 _body = new(48f, 160f, 64f);
    float _yaw = 0.6f;
    float _pitch = -0.35f;
    Vector3 _horizontalVelocity;
    float _verticalVelocity;
    bool _grounded;

    public CameraMode Mode { get; private set; } = CameraMode.Fly;

    public bool RollEnabled { get; private set; } = false;

    public bool HeadlampEnabled { get; private set; } = true;

    public bool OreOnly { get; private set; }

    public bool OreMesh { get; private set; }

    public Vector3 Position => Mode == CameraMode.FirstPerson ? _body : _fly.Pose.Position;

    public Vector3 Forward
    {
        get
        {
            if (Mode == CameraMode.Fly)
            {
                _fly.Pose.GetBasis(out _, out Vector3 forward, out _, out _);
                return forward;
            }

            float cp = MathF.Cos(_pitch);
            return new Vector3(MathF.Cos(_yaw) * cp, MathF.Sin(_pitch), MathF.Sin(_yaw) * cp);
        }
    }

    public float FovDegrees => Mode == CameraMode.Fly ? _fly.Pose.FovDegrees : 68f;

    public Camera3D View
    {
        get
        {
            GetBasis(out Vector3 position, out Vector3 forward, out _, out Vector3 up);
            return new Camera3D
            {
                Position = position,
                Target = position + forward,
                Up = up,
                FovY = FovDegrees,
                Projection = CameraProjection.Perspective,
            };
        }
    }

    public void GetBasis(out Vector3 position, out Vector3 forward, out Vector3 right, out Vector3 up)
    {
        if (Mode == CameraMode.Fly)
        {
            _fly.Pose.GetBasis(out position, out forward, out right, out up);
            return;
        }

        position = _body;
        forward = Forward;
        right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        up = Vector3.UnitY;
    }

    public void PlaceInitial()
    {
        var eye = new Vector3(72f, 188f, 84f);
        var target = new Vector3(DensityVolume.Extent * 0.5f, 120f, DensityVolume.Extent * 0.5f);
        _fly.SetPose(CameraPose.FromLookAt(eye, target, Vector3.UnitY, 68f));
        _body = eye;
        _yaw = MathF.Atan2(target.Z - eye.Z, target.X - eye.X);
        _pitch = -0.35f;
        ResetMotion();
    }

    public void SetMode(CameraMode mode, DensityVolume volume)
    {
        if (Mode == mode)
            return;

        if (mode == CameraMode.FirstPerson)
        {
            _body = _fly.Pose.Position;
            Vector3 forward = Forward;
            _yaw = MathF.Atan2(forward.Z, forward.X);
            _pitch = Math.Clamp(MathF.Asin(Math.Clamp(forward.Y, -1f, 1f)), -PitchLimit, PitchLimit);
            Mode = mode;
            ResetMotion();
            DensityWalker.DropToSurface(volume, ref _body);
            _grounded = true;
            return;
        }

        _fly.SetPose(CameraPose.FromLookAt(_body, _body + Forward, Vector3.UnitY, 68f));
        Mode = mode;
        ResetMotion();
    }

    public void ToggleMode(DensityVolume volume) =>
        SetMode(Mode == CameraMode.Fly ? CameraMode.FirstPerson : CameraMode.Fly, volume);

    public void ToggleHeadlamp() => HeadlampEnabled = !HeadlampEnabled;

    public void ToggleOreOnly() => OreOnly = !OreOnly;

    public void ToggleOreMesh() => OreMesh = !OreMesh;

    public void SetRollEnabled(bool enabled)
    {
        if (RollEnabled == enabled)
            return;

        RollEnabled = enabled;
        CameraPose pose = enabled ? _fly.Pose : _fly.Pose.LevelHorizon();
        _fly.SetPose(pose);
    }

    public void Update(float deltaTime, DensityVolume volume, PhysicsFeature physics, bool blockLook, IMouseCapture mouse)
    {
        float dt = Math.Clamp(deltaTime, 0f, 0.05f);
        if (Mode == CameraMode.Fly)
        {
            Vector2 delta = !blockLook && Raylib.IsMouseButtonDown(MouseButton.Right)
                ? Raylib.GetMouseDelta()
                : Vector2.Zero;
            _fly.Look(delta, delta.LengthSquared() > 0f, RollEnabled);
            _fly.Update(dt, RollEnabled);
            return;
        }

        if (!blockLook)
            Look(mouse);
        if (physics.IsActive)
            WalkPhysics(dt, physics);
        else
            Walk(dt, volume);
    }

    public bool HandlePointer(bool pointerOverUi, IMouseCapture mouse)
    {
        if (Mode != CameraMode.FirstPerson || pointerOverUi)
            return false;

        if (Raylib.IsMouseButtonPressed(MouseButton.Left) && !mouse.IsCaptured)
        {
            mouse.Request();
            return true;
        }

        return mouse.IsCaptured;
    }

    void Look(IMouseCapture mouse)
    {
        Vector2 delta = mouse.IsCaptured ? mouse.ConsumeDelta() : Vector2.Zero;
        _yaw += delta.X * LookSensitivity;
        _pitch = Math.Clamp(_pitch - delta.Y * LookSensitivity, -PitchLimit, PitchLimit);
    }

    void WalkPhysics(float dt, PhysicsFeature physics)
    {
        Vector3 wish = ReadWishDirection();
        float speed = Raylib.IsKeyDown(KeyboardKey.LeftShift) ? SprintSpeed : WalkSpeed;
        _horizontalVelocity = DensityWalker.IntegrateHorizontal(
            _horizontalVelocity,
            wish,
            speed,
            _grounded,
            dt);

        if (_grounded && Raylib.IsKeyPressed(KeyboardKey.Space))
        {
            _verticalVelocity = DensityWalker.JumpSpeed;
            _grounded = false;
        }

        _verticalVelocity -= DensityWalker.Gravity * dt;
        var velocity = new Vector3(_horizontalVelocity.X, _verticalVelocity, _horizontalVelocity.Z);
        Vector3 feet = _body - new Vector3(0f, DensityWalker.EyeHeight, 0f);
        if (!physics.TryMove(feet, velocity, dt, out Vector3 moved, out Vector3 solved, out bool grounded))
            return;

        _body = moved + new Vector3(0f, DensityWalker.EyeHeight, 0f);
        _horizontalVelocity = new Vector3(solved.X, 0f, solved.Z);
        _verticalVelocity = grounded && solved.Y < 0f ? 0f : solved.Y;
        _grounded = grounded;
    }

    void Walk(float dt, DensityVolume volume)
    {
        Vector3 wish = ReadWishDirection();
        float speed = Raylib.IsKeyDown(KeyboardKey.LeftShift) ? SprintSpeed : WalkSpeed;
        bool jump = Raylib.IsKeyPressed(KeyboardKey.Space);
        DensityWalker.Step(
            volume,
            ref _body,
            ref _horizontalVelocity,
            ref _verticalVelocity,
            ref _grounded,
            wish,
            speed,
            dt,
            jump);
    }

    Vector3 ReadWishDirection()
    {
        Vector3 forward = Forward;
        var flat = new Vector3(forward.X, 0f, forward.Z);
        if (flat.LengthSquared() < 1e-6f)
            flat = new Vector3(MathF.Cos(_yaw), 0f, MathF.Sin(_yaw));
        flat = Vector3.Normalize(flat);
        Vector3 right = Vector3.Normalize(Vector3.Cross(flat, Vector3.UnitY));

        Vector3 wish = Vector3.Zero;
        if (Raylib.IsKeyDown(KeyboardKey.W)) wish += flat;
        if (Raylib.IsKeyDown(KeyboardKey.S)) wish -= flat;
        if (Raylib.IsKeyDown(KeyboardKey.D)) wish += right;
        if (Raylib.IsKeyDown(KeyboardKey.A)) wish -= right;
        if (wish.LengthSquared() > 1f)
            wish = Vector3.Normalize(wish);
        return wish;
    }

    void ResetMotion()
    {
        _horizontalVelocity = Vector3.Zero;
        _verticalVelocity = 0f;
        _grounded = false;
    }
}
