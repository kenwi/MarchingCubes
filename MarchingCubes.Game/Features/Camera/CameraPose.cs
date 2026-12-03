using System.Numerics;

namespace MarchingCubes.Features.Camera;

/// <summary>
/// Gimbal-lock-free 6DOF pose. Local +X is right, local +Y is up, local -Z is forward.
/// </summary>
public readonly record struct CameraPose(Vector3 Position, Quaternion Orientation, float FovDegrees)
{
    public const float MinFov = 2f;
    public const float MaxFov = 95f;

    public void GetBasis(out Vector3 position, out Vector3 forward, out Vector3 right, out Vector3 up)
    {
        Quaternion q = Quaternion.Normalize(Orientation);
        position = Position;
        right = Vector3.Normalize(Vector3.Transform(Vector3.UnitX, q));
        up = Vector3.Normalize(Vector3.Transform(Vector3.UnitY, q));
        forward = Vector3.Normalize(Vector3.Transform(-Vector3.UnitZ, q));
    }

    public static Quaternion CreateOrientationFromBasis(Vector3 right, Vector3 up, Vector3 forward)
    {
        Vector3 r = Vector3.Normalize(right);
        Vector3 f = Vector3.Normalize(forward);
        Vector3 u = Vector3.Normalize(Vector3.Cross(r, f));
        r = Vector3.Normalize(Vector3.Cross(f, u));
        var m = new Matrix4x4(
            r.X, r.Y, r.Z, 0f,
            u.X, u.Y, u.Z, 0f,
            -f.X, -f.Y, -f.Z, 0f,
            0f, 0f, 0f, 1f);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(m));
    }

    public static CameraPose FromLookAt(Vector3 position, Vector3 target, Vector3 worldUp, float fovDegrees = 68f)
    {
        Vector3 forward = target - position;
        forward = forward.LengthSquared() < 1e-10f ? -Vector3.UnitZ : Vector3.Normalize(forward);
        Vector3 upRef = worldUp.LengthSquared() < 1e-10f ? Vector3.UnitY : Vector3.Normalize(worldUp);
        if (MathF.Abs(Vector3.Dot(forward, upRef)) > 0.999f)
            upRef = Vector3.UnitZ;

        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, upRef));
        Vector3 up = Vector3.Cross(right, forward);
        return new CameraPose(position, CreateOrientationFromBasis(right, up, forward), Math.Clamp(fovDegrees, MinFov, MaxFov));
    }

    public CameraPose RotateYawPitch(float yawRad, float pitchRad)
    {
        Quaternion q = Quaternion.Normalize(Orientation);
        if (yawRad != 0f)
            q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawRad) * q;
        if (pitchRad != 0f)
            q *= Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitchRad);
        return (this with { Orientation = Quaternion.Normalize(q) }).LevelHorizon();
    }

    public CameraPose RotateLocal(float yawRad, float pitchRad, float rollRad)
    {
        Quaternion q = Quaternion.Normalize(Orientation);
        if (yawRad != 0f)
            q *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawRad);
        if (pitchRad != 0f)
            q *= Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitchRad);
        if (rollRad != 0f)
            q *= Quaternion.CreateFromAxisAngle(Vector3.UnitZ, rollRad);
        return this with { Orientation = Quaternion.Normalize(q) };
    }

    public CameraPose TranslateLocal(float rightDelta, float upDelta, float forwardDelta)
    {
        GetBasis(out _, out Vector3 forward, out Vector3 right, out Vector3 up);
        return this with { Position = Position + right * rightDelta + up * upDelta + forward * forwardDelta };
    }

    public CameraPose LevelHorizon()
    {
        GetBasis(out _, out Vector3 forward, out _, out Vector3 currentUp);
        Vector3 upRef = MathF.Abs(forward.Y) > 0.995f ? currentUp : Vector3.UnitY;
        return FromLookAt(Position, Position + forward, upRef, FovDegrees);
    }
}
