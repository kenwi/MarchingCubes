using System.Numerics;
using MarchingCubes.Features.Physics;
using MarchingCubes.Features.Terrain;
using Xunit;

namespace MarchingCubes.Tests;

public class PhysicsTests
{
    [Fact]
    public void CapsuleComesToRestOnTheTerrainMesh()
    {
        var volume = new DensityVolume();
        volume.FillPlane(8f);
        using var physics = new PhysicsFeature();
        physics.Load(browser: false, volume);
        Assert.True(physics.IsActive);

        var feet = new Vector3(40f, 18f, 40f);
        var velocity = Vector3.Zero;
        bool grounded = false;
        for (int i = 0; i < 90; i++)
        {
            velocity.Y -= 28f * 0.05f;
            Assert.True(physics.TryMove(feet, velocity, 0.05f, out feet, out velocity, out grounded));
        }

        Assert.True(grounded);
        Assert.InRange(feet.Y, 7.2f, 9.2f);

        float startX = feet.X;
        velocity = new Vector3(6.5f, 0f, 0f);
        for (int i = 0; i < 20; i++)
        {
            velocity.Y -= 28f * 0.05f;
            physics.TryMove(feet, velocity, 0.05f, out feet, out velocity, out grounded);
        }

        Assert.True(feet.X > startX + 1f);
        Assert.InRange(feet.Y, 7.2f, 9.2f);
        Assert.True(grounded);
    }

    [Fact]
    public void GroundedCapsuleDoesNotSlideDownASlope()
    {
        using var physics = CreateSlopePhysics(grade: 0.35f, out Vector3 feet);
        var velocity = Vector3.Zero;
        bool grounded = Settle(physics, ref feet, ref velocity);

        Assert.True(grounded);
        float settledX = feet.X;
        float settledZ = feet.Z;
        for (int i = 0; i < 120; i++)
        {
            velocity = new Vector3(0f, -28f * 0.05f, 0f);
            physics.TryMove(feet, velocity, 0.05f, out feet, out velocity, out grounded);
        }

        Assert.True(grounded);
        Assert.InRange(feet.X, settledX - 0.35f, settledX + 0.35f);
        Assert.InRange(feet.Z, settledZ - 0.35f, settledZ + 0.35f);
    }

    [Fact]
    public void StandingStillOnASteepSlopeDoesNotMicroJump()
    {
        using var physics = CreateSlopePhysics(grade: 0.85f, out Vector3 feet);
        var velocity = Vector3.Zero;
        bool grounded = Settle(physics, ref feet, ref velocity);

        Assert.True(grounded);
        float minY = feet.Y;
        float maxY = feet.Y;
        float maxAbsDy = 0f;
        float previousY = feet.Y;
        for (int i = 0; i < 120; i++)
        {
            velocity = new Vector3(0f, -28f * 0.05f, 0f);
            physics.TryMove(feet, velocity, 0.05f, out feet, out velocity, out grounded);
            float dy = feet.Y - previousY;
            maxAbsDy = MathF.Max(maxAbsDy, MathF.Abs(dy));
            minY = MathF.Min(minY, feet.Y);
            maxY = MathF.Max(maxY, feet.Y);
            previousY = feet.Y;
        }

        Assert.True(grounded);
        Assert.True(maxY - minY < 0.02f, $"Y range {maxY - minY:F4} (min={minY:F4} max={maxY:F4})");
        Assert.True(maxAbsDy < 0.015f, $"per-frame |dy| {maxAbsDy:F4}");
        Assert.InRange(feet.X, 39.5f, 40.5f);
        Assert.InRange(feet.Z, 39.5f, 40.5f);
    }

    [Fact]
    public void WalkingDownhillStaysSnappedToTheSlope()
    {
        const float grade = 0.55f;
        using var physics = CreateSlopePhysics(grade, out Vector3 feet);
        var velocity = Vector3.Zero;
        bool grounded = Settle(physics, ref feet, ref velocity);
        Assert.True(grounded);

        float maxGap = 0f;
        float previousY = feet.Y;
        float maxUnexpected = 0f;
        for (int i = 0; i < 80; i++)
        {
            float beforeX = feet.X;
            // Walk downhill (negative X lowers the sculpted surface).
            velocity = new Vector3(-4f, -28f * 0.05f, 0f);
            physics.TryMove(feet, velocity, 0.05f, out feet, out velocity, out grounded);
            Assert.True(grounded);

            float dx = feet.X - beforeX;
            float dy = feet.Y - previousY;
            float expected = dx * grade;
            maxUnexpected = MathF.Max(maxUnexpected, MathF.Abs(dy - expected));
            previousY = feet.Y;

            float surfaceY = 10f + (feet.X - 16f) * grade;
            maxGap = MathF.Max(maxGap, feet.Y - surfaceY);
        }

        Assert.True(maxGap < 0.55f, $"max feet-above-surface gap {maxGap:F4}");
        Assert.True(maxUnexpected < 0.12f, $"unexpected per-frame slope dy {maxUnexpected:F4}");
        Assert.True(feet.X < 39f);
    }

    static PhysicsFeature CreateSlopePhysics(float grade, out Vector3 feet)
    {
        var volume = new DensityVolume();
        for (int z = 16; z <= 64; z++)
        {
            for (int x = 16; x <= 64; x++)
            {
                float height = 10f + (x - 16) * grade;
                for (int y = 0; y <= 50; y++)
                    volume.Set(x, y, z, (height - y) * DensityVolume.DensityPerVoxel);
            }
        }

        var physics = new PhysicsFeature();
        physics.Load(browser: false, volume);
        Assert.True(physics.IsActive);
        feet = new Vector3(40f, 42f, 40f);
        return physics;
    }

    static bool Settle(PhysicsFeature physics, ref Vector3 feet, ref Vector3 velocity)
    {
        bool grounded = false;
        for (int i = 0; i < 80; i++)
        {
            velocity.Y -= 28f * 0.05f;
            physics.TryMove(feet, velocity, 0.05f, out feet, out velocity, out grounded);
        }

        return grounded;
    }
}
