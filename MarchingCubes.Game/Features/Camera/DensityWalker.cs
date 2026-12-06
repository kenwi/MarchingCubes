using System.Numerics;
using MarchingCubes.Features.Physics;
using MarchingCubes.Features.Terrain;

namespace MarchingCubes.Features.Camera;

/// <summary>
/// First-person motion against the density field. Used when Box3D is unavailable
/// (browser host). Accel, step height, and ground snap mirror the capsule mover.
/// </summary>
public static class DensityWalker
{
    public const float EyeHeight = PhysicsFeature.BodyHeight;
    public const float BodyRadius = PhysicsFeature.BodyRadius;
    public const float StepHeight = PhysicsFeature.StepHeight;
    // Voxel column tops jump by up to 1 m on steep grades, so snap is larger
    // than the Box3D mesh probe while still matching step-up reach.
    public const float GroundSnap = 1.05f;
    public const float GroundAccel = 42f;
    public const float GroundDecel = 54f;
    public const float AirAccel = 18f;
    public const float AirDecel = 8f;
    public const float JumpSpeed = 8.2f;
    public const float Gravity = 28f;
    const float StepProbe = 0.11f;

    public static Vector3 IntegrateHorizontal(
        Vector3 current,
        Vector3 wish,
        float speed,
        bool grounded,
        float dt)
    {
        Vector3 target = wish.LengthSquared() > 0f ? wish * speed : Vector3.Zero;
        float rate = wish.LengthSquared() > 0f
            ? (grounded ? GroundAccel : AirAccel)
            : (grounded ? GroundDecel : AirDecel);
        Vector3 next = MoveTowards(current, target, rate * dt);
        return next.LengthSquared() < 1e-6f ? Vector3.Zero : next;
    }

    public static void Step(
        DensityVolume volume,
        ref Vector3 eye,
        ref Vector3 horizontalVelocity,
        ref float verticalVelocity,
        ref bool grounded,
        Vector3 wish,
        float speed,
        float dt,
        bool jumpPressed)
    {
        horizontalVelocity = IntegrateHorizontal(horizontalVelocity, wish, speed, grounded, dt);

        Vector3 step = horizontalVelocity * dt;
        if (step.LengthSquared() > 1e-10f)
        {
            TryStep(volume, ref eye, step.X, 0f);
            TryStep(volume, ref eye, 0f, step.Z);
        }

        if (grounded && jumpPressed)
        {
            verticalVelocity = JumpSpeed;
            grounded = false;
        }

        if (grounded)
            verticalVelocity = 0f;
        else
            verticalVelocity -= Gravity * dt;

        float dy = verticalVelocity * dt;
        if (dy != 0f)
        {
            var dropped = new Vector3(eye.X, eye.Y + dy, eye.Z);
            if (!Overlaps(volume, dropped))
                eye = dropped;
            else if (dy < 0f)
                verticalVelocity = 0f;
            else
                verticalVelocity = 0f;
        }

        AttachGround(volume, ref eye, ref verticalVelocity, ref grounded);
    }

    public static void DropToSurface(DensityVolume volume, ref Vector3 eye)
    {
        int x = Math.Clamp((int)MathF.Floor(eye.X), 0, DensityVolume.Extent);
        int z = Math.Clamp((int)MathF.Floor(eye.Z), 0, DensityVolume.Extent);
        int top = DensityVolume.Extent;
        if (volume.TryGetGroundHeight(x, z, out float ground))
            top = Math.Min(DensityVolume.Extent, (int)MathF.Ceiling(ground) + 48);
        float height = 8f;
        for (int y = top; y >= 0; y--)
        {
            if (volume.Get(x, y, z) > 0)
            {
                height = y + EyeHeight + 1.1f;
                break;
            }
        }

        eye = new Vector3(x + 0.5f, height, z + 0.5f);
    }

    static void AttachGround(
        DensityVolume volume,
        ref Vector3 eye,
        ref float verticalVelocity,
        ref bool grounded)
    {
        if (verticalVelocity > 0.05f)
        {
            grounded = false;
            return;
        }

        float feet = eye.Y - EyeHeight;
        if (!TrySupport(volume, eye.X, eye.Z, feet + GroundSnap, out float support))
        {
            grounded = false;
            return;
        }

        float gap = feet - support;
        // Allow a little penetration from the previous frame, then snap flush.
        if (gap > GroundSnap || gap < -StepHeight)
        {
            grounded = false;
            return;
        }

        eye = new Vector3(eye.X, support + EyeHeight, eye.Z);
        grounded = true;
        if (verticalVelocity < 0f)
            verticalVelocity = 0f;
    }

    /// <summary>
    /// Top of the highest solid voxel at or below <paramref name="maxFeetY"/>.
    /// </summary>
    static bool TrySupport(DensityVolume volume, float x, float z, float maxFeetY, out float supportY)
    {
        supportY = 0f;
        int ix = (int)MathF.Floor(x);
        int iz = (int)MathF.Floor(z);
        if ((uint)ix > DensityVolume.Extent || (uint)iz > DensityVolume.Extent)
            return false;

        int start = Math.Clamp((int)MathF.Floor(maxFeetY), 0, DensityVolume.Extent);
        for (int y = start; y >= 0; y--)
        {
            if (volume.Get(ix, y, iz) <= 0f)
                continue;
            supportY = y + 1f;
            return true;
        }

        return false;
    }

    static void TryStep(DensityVolume volume, ref Vector3 eye, float dx, float dz)
    {
        var step = new Vector3(eye.X + dx, eye.Y, eye.Z + dz);
        if (!Overlaps(volume, step))
        {
            eye = step;
            return;
        }

        int lifts = Math.Max(1, (int)MathF.Ceiling(StepHeight / StepProbe));
        for (int i = 1; i <= lifts; i++)
        {
            var up = new Vector3(step.X, eye.Y + i * StepProbe, step.Z);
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

    static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDelta)
    {
        Vector3 delta = target - current;
        float distance = delta.Length();
        if (distance <= maxDelta || distance < 1e-8f)
            return target;
        return current + delta * (maxDelta / distance);
    }
}
