using System.Numerics;
using MarchingCubes.Features.Physics;
using MarchingCubes.Features.Terrain;
using Rayforge;
using Raylib_cs;

namespace MarchingCubes.Features.Camera;

public sealed class CameraFeature
{
    const float EyeHeight = 1.7f;
    const float BodyRadius = 0.32f;
    const float PitchLimit = 1.45f;
    const float LookSensitivity = 0.0032f;
    const float LookSmooth = 28f;
    const float WalkSpeed = 6.5f;
    const float SprintSpeed = 14f;
    const float GroundAccel = 42f;
    const float GroundDecel = 54f;
    const float AirAccel = 18f;
    const float AirDecel = 8f;
    const float JumpSpeed = 8.2f;
    const float Gravity = 28f;

    readonly SixDofCamera _fly = new();
    Vector3 _body = new(48f, 160f, 64f);
    float _yaw = 0.6f;
    float _pitch = -0.35f;
    float _lookYawRate;
    float _lookPitchRate;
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
            DropToSurface(volume);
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
            Look(mouse, dt);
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

    void Look(IMouseCapture mouse, float dt)
    {
        Vector2 delta = mouse.IsCaptured ? mouse.ConsumeDelta() : Vector2.Zero;
        float targetYaw = delta.X * LookSensitivity;
        float targetPitch = -delta.Y * LookSensitivity;
        float blend = 1f - MathF.Exp(-LookSmooth * dt);
        _lookYawRate += (targetYaw - _lookYawRate) * blend;
        _lookPitchRate += (targetPitch - _lookPitchRate) * blend;
        if (delta.LengthSquared() < 1e-8f && MathF.Abs(_lookYawRate) + MathF.Abs(_lookPitchRate) < 1e-5f)
        {
            _lookYawRate = 0f;
            _lookPitchRate = 0f;
        }

        _yaw += _lookYawRate;
        _pitch = Math.Clamp(_pitch + _lookPitchRate, -PitchLimit, PitchLimit);
    }

    void WalkPhysics(float dt, PhysicsFeature physics)
    {
        Vector3 wish = ReadWishDirection();
        float speed = Raylib.IsKeyDown(KeyboardKey.LeftShift) ? SprintSpeed : WalkSpeed;
        IntegrateHorizontal(wish, speed, dt);

        if (_grounded && Raylib.IsKeyPressed(KeyboardKey.Space))
        {
            _verticalVelocity = JumpSpeed;
            _grounded = false;
        }

        _verticalVelocity -= Gravity * dt;
        var velocity = new Vector3(_horizontalVelocity.X, _verticalVelocity, _horizontalVelocity.Z);
        Vector3 feet = _body - new Vector3(0f, EyeHeight, 0f);
        if (!physics.TryMove(feet, velocity, dt, out Vector3 moved, out Vector3 solved, out bool grounded))
            return;

        _body = moved + new Vector3(0f, EyeHeight, 0f);
        _horizontalVelocity = new Vector3(solved.X, 0f, solved.Z);
        _verticalVelocity = grounded && solved.Y < 0f ? 0f : solved.Y;
        _grounded = grounded;
    }

    void Walk(float dt, DensityVolume volume)
    {
        Vector3 wish = ReadWishDirection();
        float speed = Raylib.IsKeyDown(KeyboardKey.LeftShift) ? SprintSpeed : WalkSpeed;
        IntegrateHorizontal(wish, speed, dt);

        Vector3 eye = _body;
        Vector3 step = _horizontalVelocity * dt;
        if (step.LengthSquared() > 1e-10f)
        {
            TryStep(volume, ref eye, step.X, 0f);
            TryStep(volume, ref eye, 0f, step.Z);
        }

        if (_grounded && Raylib.IsKeyPressed(KeyboardKey.Space))
        {
            _verticalVelocity = JumpSpeed;
            _grounded = false;
        }

        _verticalVelocity -= Gravity * dt;
        float dy = _verticalVelocity * dt;
        var dropped = new Vector3(eye.X, eye.Y + dy, eye.Z);
        if (!Overlaps(volume, dropped))
        {
            eye = dropped;
            _grounded = Overlaps(volume, new Vector3(eye.X, eye.Y - 0.12f, eye.Z));
            if (_grounded && _verticalVelocity < 0f)
                _verticalVelocity = 0f;
        }
        else if (dy < 0f)
        {
            float lifted = dropped.Y;
            bool freed = false;
            for (int i = 0; i < 10; i++)
            {
                lifted += 0.08f;
                if (!Overlaps(volume, new Vector3(eye.X, lifted, eye.Z)))
                {
                    freed = true;
                    break;
                }
            }

            if (freed && lifted <= eye.Y + 0.15f)
                eye.Y = lifted;
            _verticalVelocity = 0f;
            _grounded = true;
        }
        else
        {
            _verticalVelocity = 0f;
        }

        _body = eye;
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

    void IntegrateHorizontal(Vector3 wish, float speed, float dt)
    {
        Vector3 target = wish.LengthSquared() > 0f ? wish * speed : Vector3.Zero;
        float rate = wish.LengthSquared() > 0f
            ? (_grounded ? GroundAccel : AirAccel)
            : (_grounded ? GroundDecel : AirDecel);
        _horizontalVelocity = MoveTowards(_horizontalVelocity, target, rate * dt);
        if (_horizontalVelocity.LengthSquared() < 1e-6f)
            _horizontalVelocity = Vector3.Zero;
    }

    void ResetMotion()
    {
        _horizontalVelocity = Vector3.Zero;
        _verticalVelocity = 0f;
        _lookYawRate = 0f;
        _lookPitchRate = 0f;
        _grounded = false;
    }

    void DropToSurface(DensityVolume volume)
    {
        int x = Math.Clamp((int)MathF.Floor(_body.X), 0, DensityVolume.Extent);
        int z = Math.Clamp((int)MathF.Floor(_body.Z), 0, DensityVolume.Extent);
        int top = DensityVolume.Extent;
        if (volume.TryGetGroundHeight(x, z, out float ground))
            top = Math.Min(DensityVolume.Extent, (int)MathF.Ceiling(ground) + 48);
        float eye = 8f;
        for (int y = top; y >= 0; y--)
        {
            if (volume.Get(x, y, z) > 0)
            {
                eye = y + EyeHeight + 1.1f;
                break;
            }
        }

        _body = new Vector3(x + 0.5f, eye, z + 0.5f);
        _horizontalVelocity = Vector3.Zero;
        _verticalVelocity = 0f;
        _grounded = true;
    }

    static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDelta)
    {
        Vector3 delta = target - current;
        float distance = delta.Length();
        if (distance <= maxDelta || distance < 1e-8f)
            return target;
        return current + delta * (maxDelta / distance);
    }

    static void TryStep(DensityVolume volume, ref Vector3 eye, float dx, float dz)
    {
        var step = new Vector3(eye.X + dx, eye.Y, eye.Z + dz);
        if (!Overlaps(volume, step))
        {
            eye = step;
            return;
        }

        for (int i = 1; i <= 5; i++)
        {
            var up = new Vector3(step.X, eye.Y + i * 0.12f, step.Z);
            if (!Overlaps(volume, up))
            {
                eye = up;
                return;
            }
        }
    }

    static bool Overlaps(DensityVolume volume, Vector3 eye)
    {
        float feet = eye.Y - EyeHeight;
        float mid = eye.Y - 0.9f;
        if (Solid(volume, eye.X, feet + 0.08f, eye.Z)) return true;
        if (Solid(volume, eye.X, mid, eye.Z)) return true;
        if (Solid(volume, eye.X, eye.Y - 0.25f, eye.Z)) return true;
        if (Solid(volume, eye.X + BodyRadius, mid, eye.Z)) return true;
        if (Solid(volume, eye.X - BodyRadius, mid, eye.Z)) return true;
        if (Solid(volume, eye.X, mid, eye.Z + BodyRadius)) return true;
        if (Solid(volume, eye.X, mid, eye.Z - BodyRadius)) return true;
        return false;
    }

    static bool Solid(DensityVolume volume, float x, float y, float z)
    {
        int ix = (int)MathF.Floor(x);
        int iy = (int)MathF.Floor(y);
        int iz = (int)MathF.Floor(z);
        return volume.Get(ix, iy, iz) > 0;
    }
}
