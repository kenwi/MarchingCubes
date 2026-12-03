using System.Numerics;
using Raylib_cs;

namespace MarchingCubes.Features.Camera;

/// <summary>
/// Spacecraft-style 6DOF fly camera: local thrust, damped velocity, and roll without gimbal lock.
/// </summary>
public sealed class SixDofCamera
{
    const float LinearDamping = 10f;
    const float AngularDamping = 14f;
    const float MinSpeed = 4f;
    const float MaxSpeed = 180f;

    Vector3 _linearVelocity;
    Vector3 _angularVelocity;

    public CameraPose Pose { get; private set; } = CameraPose.FromLookAt(new Vector3(48f, 180f, 64f), new Vector3(128f, 100f, 128f), Vector3.UnitY);
    public float Speed { get; private set; } = 36f;

    public void SetPose(CameraPose pose)
    {
        Pose = pose with { FovDegrees = Math.Clamp(pose.FovDegrees, CameraPose.MinFov, CameraPose.MaxFov) };
        _linearVelocity = Vector3.Zero;
        _angularVelocity = Vector3.Zero;
    }

    public void Look(Vector2 delta, bool active, bool rollEnabled)
    {
        if (!active || delta.LengthSquared() <= 0f)
            return;

        float yaw = -delta.X * 0.0042f;
        float pitch = -delta.Y * 0.0042f;
        Pose = rollEnabled ? Pose.RotateLocal(yaw, pitch, 0f) : Pose.RotateYawPitch(yaw, pitch);
    }

    public void Update(float dt, bool rollEnabled)
    {
        if (Raylib.IsKeyPressed(KeyboardKey.X) || !rollEnabled)
        {
            Pose = Pose.LevelHorizon();
            if (!rollEnabled)
                _angularVelocity.Z = 0f;
            else
                _angularVelocity = Vector3.Zero;
        }

        float moveSpeed = Speed;
        if (Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift))
            moveSpeed *= 3f;
        if (Raylib.IsKeyDown(KeyboardKey.LeftControl) || Raylib.IsKeyDown(KeyboardKey.RightControl))
            moveSpeed *= 0.3f;

        Vector3 angInput = Vector3.Zero;
        if (Raylib.IsKeyDown(KeyboardKey.Left)) angInput.Y += 1.4f;
        if (Raylib.IsKeyDown(KeyboardKey.Right)) angInput.Y -= 1.4f;
        if (Raylib.IsKeyDown(KeyboardKey.Up)) angInput.X += 1.2f;
        if (Raylib.IsKeyDown(KeyboardKey.Down)) angInput.X -= 1.2f;
        if (rollEnabled && Raylib.IsKeyDown(KeyboardKey.Q)) angInput.Z += 1.6f;
        if (rollEnabled && Raylib.IsKeyDown(KeyboardKey.E)) angInput.Z -= 1.6f;

        float angBlend = 1f - MathF.Exp(-AngularDamping * dt);
        _angularVelocity = Vector3.Lerp(_angularVelocity, angInput, angBlend);
        if (_angularVelocity.LengthSquared() > 1e-6f)
        {
            Pose = rollEnabled
                ? Pose.RotateLocal(_angularVelocity.Y * dt, _angularVelocity.X * dt, _angularVelocity.Z * dt)
                : Pose.RotateYawPitch(_angularVelocity.Y * dt, _angularVelocity.X * dt);
        }
        else
        {
            _angularVelocity = Vector3.Zero;
        }

        float linBlend = 1f - MathF.Exp(-LinearDamping * dt);
        if (rollEnabled)
        {
            Vector3 localInput = Vector3.Zero;
            if (Raylib.IsKeyDown(KeyboardKey.W)) localInput.Z += 1f;
            if (Raylib.IsKeyDown(KeyboardKey.S)) localInput.Z -= 1f;
            if (Raylib.IsKeyDown(KeyboardKey.D)) localInput.X += 1f;
            if (Raylib.IsKeyDown(KeyboardKey.A)) localInput.X -= 1f;
            if (Raylib.IsKeyDown(KeyboardKey.Space)) localInput.Y += 1f;
            if (Raylib.IsKeyDown(KeyboardKey.C)) localInput.Y -= 1f;
            if (localInput.LengthSquared() > 1f)
                localInput = Vector3.Normalize(localInput);

            _linearVelocity = Vector3.Lerp(_linearVelocity, localInput * moveSpeed, linBlend);
            if (_linearVelocity.LengthSquared() > 1e-6f)
                Pose = Pose.TranslateLocal(_linearVelocity.X * dt, _linearVelocity.Y * dt, _linearVelocity.Z * dt);
            else
                _linearVelocity = Vector3.Zero;
        }
        else
        {
            Pose.GetBasis(out _, out Vector3 forward, out Vector3 right, out _);
            Vector3 wish = Vector3.Zero;
            if (Raylib.IsKeyDown(KeyboardKey.W)) wish += forward;
            if (Raylib.IsKeyDown(KeyboardKey.S)) wish -= forward;
            if (Raylib.IsKeyDown(KeyboardKey.D)) wish += right;
            if (Raylib.IsKeyDown(KeyboardKey.A)) wish -= right;
            if (Raylib.IsKeyDown(KeyboardKey.Space)) wish += Vector3.UnitY;
            if (Raylib.IsKeyDown(KeyboardKey.C)) wish -= Vector3.UnitY;
            if (wish.LengthSquared() > 1f)
                wish = Vector3.Normalize(wish);

            _linearVelocity = Vector3.Lerp(_linearVelocity, wish * moveSpeed, linBlend);
            if (_linearVelocity.LengthSquared() > 1e-6f)
                Pose = Pose with { Position = Pose.Position + _linearVelocity * dt };
            else
                _linearVelocity = Vector3.Zero;
        }

        Speed = Math.Clamp(Speed, MinSpeed, MaxSpeed);
    }
}
