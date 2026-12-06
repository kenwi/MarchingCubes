using System.Numerics;
using MarchingCubes.Features.Camera;
using MarchingCubes.Features.Terrain;
using Xunit;

namespace MarchingCubes.Tests;

public class WalkerTests
{
    [Fact]
    public void AccelRampsTowardWalkSpeedOnTheGround()
    {
        Vector3 velocity = Vector3.Zero;
        var wish = new Vector3(1f, 0f, 0f);
        for (int i = 0; i < 20; i++)
            velocity = DensityWalker.IntegrateHorizontal(velocity, wish, speed: 6.5f, grounded: true, dt: 0.05f);

        Assert.InRange(velocity.X, 6.2f, 6.5f);
        Assert.Equal(0f, velocity.Y);
        Assert.Equal(0f, velocity.Z);
    }

    [Fact]
    public void WalkerSettlesOnAFlatPlane()
    {
        var volume = new DensityVolume();
        volume.FillPlane(12f);
        var eye = new Vector3(40.5f, 30f, 40.5f);
        var horizontal = Vector3.Zero;
        float vertical = 0f;
        bool grounded = false;

        for (int i = 0; i < 90; i++)
        {
            DensityWalker.Step(
                volume,
                ref eye,
                ref horizontal,
                ref vertical,
                ref grounded,
                wish: Vector3.Zero,
                speed: 6.5f,
                dt: 0.05f,
                jumpPressed: false);
        }

        Assert.True(grounded);
        Assert.InRange(eye.Y - DensityWalker.EyeHeight, 11.5f, 13.2f);
    }

    [Fact]
    public void WalkingDownhillStaysSnappedToTheDensitySlope()
    {
        const float grade = 0.55f;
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

        var eye = new Vector3(40.5f, 42f, 40.5f);
        var horizontal = Vector3.Zero;
        float vertical = 0f;
        bool grounded = false;
        for (int i = 0; i < 80; i++)
        {
            DensityWalker.Step(
                volume,
                ref eye,
                ref horizontal,
                ref vertical,
                ref grounded,
                wish: Vector3.Zero,
                speed: 6.5f,
                dt: 0.05f,
                jumpPressed: false);
        }

        Assert.True(grounded);
        float maxGap = 0f;
        for (int i = 0; i < 80; i++)
        {
            DensityWalker.Step(
                volume,
                ref eye,
                ref horizontal,
                ref vertical,
                ref grounded,
                wish: new Vector3(-1f, 0f, 0f),
                speed: 4f,
                dt: 0.05f,
                jumpPressed: false);
            Assert.True(grounded);

            float surfaceY = 10f + (eye.X - 16f) * grade;
            float feet = eye.Y - DensityWalker.EyeHeight;
            maxGap = MathF.Max(maxGap, feet - surfaceY);
        }

        Assert.True(maxGap < 1.15f, $"max feet-above-surface gap {maxGap:F4}");
        Assert.True(eye.X < 39f);
    }

    [Fact]
    public void StandingStillDoesNotMicroJumpOnASteepDensitySlope()
    {
        const float grade = 0.85f;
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

        var eye = new Vector3(40.5f, 42f, 40.5f);
        var horizontal = Vector3.Zero;
        float vertical = 0f;
        bool grounded = false;
        for (int i = 0; i < 80; i++)
        {
            DensityWalker.Step(
                volume,
                ref eye,
                ref horizontal,
                ref vertical,
                ref grounded,
                wish: Vector3.Zero,
                speed: 6.5f,
                dt: 0.05f,
                jumpPressed: false);
        }

        Assert.True(grounded);
        float minY = eye.Y;
        float maxY = eye.Y;
        float maxAbsDy = 0f;
        float previousY = eye.Y;
        for (int i = 0; i < 120; i++)
        {
            DensityWalker.Step(
                volume,
                ref eye,
                ref horizontal,
                ref vertical,
                ref grounded,
                wish: Vector3.Zero,
                speed: 6.5f,
                dt: 0.05f,
                jumpPressed: false);
            float dy = eye.Y - previousY;
            maxAbsDy = MathF.Max(maxAbsDy, MathF.Abs(dy));
            minY = MathF.Min(minY, eye.Y);
            maxY = MathF.Max(maxY, eye.Y);
            previousY = eye.Y;
        }

        Assert.True(grounded);
        Assert.True(maxY - minY < 0.05f, $"Y range {maxY - minY:F4}");
        Assert.True(maxAbsDy < 0.03f, $"per-frame |dy| {maxAbsDy:F4}");
    }
}
