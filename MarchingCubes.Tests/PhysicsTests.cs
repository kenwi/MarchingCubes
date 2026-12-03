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
        var volume = new DensityVolume();
        for (int z = 16; z <= 64; z++)
        {
            for (int x = 16; x <= 64; x++)
            {
                float height = 10f + (x - 16) * 0.35f;
                for (int y = 0; y <= 40; y++)
                    volume.Set(x, y, z, (height - y) * DensityVolume.DensityPerVoxel);
            }
        }

        using var physics = new PhysicsFeature();
        physics.Load(browser: false, volume);
        Assert.True(physics.IsActive);

        var feet = new Vector3(40f, 24f, 40f);
        var velocity = Vector3.Zero;
        bool grounded = false;
        for (int i = 0; i < 40; i++)
        {
            velocity.Y -= 28f * 0.05f;
            physics.TryMove(feet, velocity, 0.05f, out feet, out velocity, out grounded);
        }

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
}
