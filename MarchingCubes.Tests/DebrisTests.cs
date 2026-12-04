using System.Numerics;
using MarchingCubes.Features.Debris;
using MarchingCubes.Features.Editing;
using MarchingCubes.Features.Physics;
using MarchingCubes.Features.Terrain;
using Xunit;

namespace MarchingCubes.Tests;

public class DebrisTests
{
    [Fact]
    public void HemisphereKeepsTheInwardHalf()
    {
        var site = new HemisphereSite(new Vector3(10f, 20f, 10f), Vector3.UnitY, 5f);

        Assert.True(site.Contains(new Vector3(10f, 16f, 10f)));
        Assert.False(site.Contains(new Vector3(10f, 24f, 10f)));
        Assert.False(site.Contains(new Vector3(10f, 16f, 20f)));
    }

    [Fact]
    public void ExplodeClearsTheCapAndThrowsChunksOutward()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        var site = new HemisphereSite(new Vector3(30f, 40f, 30f), Vector3.UnitY, 8f);
        Assert.True(volume.Get(30, 36, 30) > 0f);

        using var field = new DebrisField();
        SampleAabb? edited = field.Explode(volume, site);

        Assert.NotNull(edited);
        Assert.True(volume.Get(30, 36, 30) <= 0f);
        Assert.NotEmpty(field.Chunks);
        foreach (DebrisChunk chunk in field.Chunks)
        {
            Assert.True(chunk.Mesh.IndexCount >= 3);
            Assert.True(Vector3.Dot(chunk.Velocity, Vector3.UnitY) > 0f);
            float max = 0f;
            for (int i = 0; i < chunk.Mesh.VertexCount; i++)
            {
                var point = new Vector3(
                    chunk.Mesh.Positions[i * 3],
                    chunk.Mesh.Positions[i * 3 + 1],
                    chunk.Mesh.Positions[i * 3 + 2]);
                max = MathF.Max(max, point.Length());
            }

            Assert.InRange(max, 0.2f, 12f);
        }
    }

    [Fact]
    public void DebrisComesToRestOnTheTerrain()
    {
        var volume = new DensityVolume();
        volume.FillPlane(20f);
        var site = new HemisphereSite(new Vector3(30f, 20f, 30f), Vector3.UnitY, 6f);
        using var physics = new PhysicsFeature();
        physics.Load(browser: false, volume);
        Assert.True(physics.IsActive);

        using var field = new DebrisField();
        SampleAabb? edited = field.Explode(volume, site);
        Assert.NotNull(edited);
        SampleAabb box = edited.Value;
        physics.MarkEdited(box.X0, box.Y0, box.Z0, box.X1, box.Y1, box.Z1);
        physics.Prepare(site.Center);
        int spawned = field.Chunks.Count;
        Assert.True(spawned > 0);

        field.Tick(1f / 60f, physics);
        const float step = 1f / 60f;
        for (int i = 0; i < 240; i++)
        {
            physics.Step(step);
            field.Sync(physics);
        }

        Assert.Equal(spawned, field.Chunks.Count);
        int asleep = 0;
        foreach (DebrisChunk chunk in field.Chunks)
        {
            Assert.InRange(chunk.Position.Y, 10f, 32f);
            if (!chunk.IsSimulating)
                asleep++;
        }

        Assert.True(asleep > 0);
    }

    [Fact]
    public void EmptyHemisphereLeavesTheVolumeAlone()
    {
        var volume = new DensityVolume();
        float before = volume.Get(10, 10, 10);
        var site = new HemisphereSite(new Vector3(10f, 10f, 10f), Vector3.UnitY, 4f);

        using var field = new DebrisField();
        SampleAabb? edited = field.Explode(volume, site);

        Assert.Null(edited);
        Assert.Empty(field.Chunks);
        Assert.Equal(before, volume.Get(10, 10, 10));
    }
}
