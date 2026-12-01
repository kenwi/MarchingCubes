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

    public void Look(Vector2 delta, bool active)
    {
        if (!active || delta.LengthSquared() <= 0f)
            return;
        Pose = Pose.RotateLocal(-delta.X * 0.0042f, -delta.Y * 0.0042f, 0f);
    }

    public void Update(float dt)
    {
        if (Raylib.IsKeyPressed(KeyboardKey.X))
        {
            Pose = Pose.LevelHorizon();
            _angularVelocity = Vector3.Zero;
        }

        float moveSpeed = Speed;
        if (Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift))
            moveSpeed *= 3f;
        if (Raylib.IsKeyDown(KeyboardKey.LeftControl) || Raylib.IsKeyDown(KeyboardKey.RightControl))
            moveSpeed *= 0.3f;

        Vector3 localInput = Vector3.Zero;
        if (Raylib.IsKeyDown(KeyboardKey.W)) localInput.Z += 1f;
        if (Raylib.IsKeyDown(KeyboardKey.S)) localInput.Z -= 1f;
        if (Raylib.IsKeyDown(KeyboardKey.D)) localInput.X += 1f;
        if (Raylib.IsKeyDown(KeyboardKey.A)) localInput.X -= 1f;
        if (Raylib.IsKeyDown(KeyboardKey.Space)) localInput.Y += 1f;
        if (Raylib.IsKeyDown(KeyboardKey.C)) localInput.Y -= 1f;
        if (localInput.LengthSquared() > 1f)
            localInput = Vector3.Normalize(localInput);

        Vector3 angInput = Vector3.Zero;
        if (Raylib.IsKeyDown(KeyboardKey.Left)) angInput.Y += 1.4f;
        if (Raylib.IsKeyDown(KeyboardKey.Right)) angInput.Y -= 1.4f;
        if (Raylib.IsKeyDown(KeyboardKey.Up)) angInput.X += 1.2f;
        if (Raylib.IsKeyDown(KeyboardKey.Down)) angInput.X -= 1.2f;
        if (Raylib.IsKeyDown(KeyboardKey.Q)) angInput.Z += 1.6f;
        if (Raylib.IsKeyDown(KeyboardKey.E)) angInput.Z -= 1.6f;

        float linBlend = 1f - MathF.Exp(-LinearDamping * dt);
        float angBlend = 1f - MathF.Exp(-AngularDamping * dt);
        _linearVelocity = Vector3.Lerp(_linearVelocity, localInput * moveSpeed, linBlend);
        _angularVelocity = Vector3.Lerp(_angularVelocity, angInput, angBlend);

        if (_angularVelocity.LengthSquared() > 1e-6f)
            Pose = Pose.RotateLocal(_angularVelocity.Y * dt, _angularVelocity.X * dt, _angularVelocity.Z * dt);
        else
            _angularVelocity = Vector3.Zero;

        if (_linearVelocity.LengthSquared() > 1e-6f)
            Pose = Pose.TranslateLocal(_linearVelocity.X * dt, _linearVelocity.Y * dt, _linearVelocity.Z * dt);
        else
            _linearVelocity = Vector3.Zero;

        Speed = Math.Clamp(Speed, MinSpeed, MaxSpeed);
    }
}
