using System.Numerics;
using MarchingCubes.Features.Debris;
using MarchingCubes.Features.Editing;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Physics;
using MarchingCubes.Features.Terrain;
using Xunit;

namespace MarchingCubes.Tests;

public class DebrisTests
{
    [Fact]
    public void DominantMaterialWinsTheChunk()
    {
        Assert.Equal(DebrisKind.Gold, ChunkLook.Dominant(dirt: 4, rock: 4, gold: 5, silver: 1));
        Assert.Equal(DebrisKind.Gold, ChunkLook.Dominant(dirt: 0, rock: 3, gold: 3, silver: 0));
        Assert.Equal(DebrisKind.Silver, ChunkLook.Dominant(dirt: 1, rock: 2, gold: 0, silver: 6));
        Assert.Equal(DebrisKind.Coal, ChunkLook.Dominant(dirt: 1, rock: 1, gold: 0, silver: 0, coal: 5));
        Assert.Equal(DebrisKind.Clay, ChunkLook.Dominant(dirt: 0, rock: 1, gold: 0, silver: 0, clay: 4));
        Assert.Equal(DebrisKind.Crystal, ChunkLook.Dominant(dirt: 0, rock: 0, gold: 1, silver: 1, crystal: 3));
        Assert.Equal(DebrisKind.Rock, ChunkLook.Dominant(dirt: 2, rock: 9, gold: 0, silver: 0));
        Assert.Equal(DebrisKind.Dirt, ChunkLook.Dominant(dirt: 8, rock: 1, gold: 0, silver: 0));
        Assert.Equal(DebrisKind.Grass, ChunkLook.Dominant(dirt: 1, rock: 0, gold: 0, silver: 0, grass: 6));
    }

    [Fact]
    public void ShallowBlastUsesTheDirtTexture()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        var site = new HemisphereSite(new Vector3(30f, 40f, 30f), Vector3.UnitY, 1.5f);
        using var field = new DebrisField();
        Assert.NotNull(field.Explode(volume, site, 8));
        Assert.NotEmpty(field.Chunks);
        foreach (DebrisChunk chunk in field.Chunks)
        {
            Assert.True(chunk.Mesh.Texcoords is { Length: > 1 });
            Assert.Equal(1f, chunk.Mesh.Texcoords![0]);
            Assert.Equal(0f, chunk.Mesh.Texcoords[1]);
        }
    }

    [Fact]
    public void MoreChunksSplitTheSameBlastIntoSmallerPieces()
    {
        var fewVolume = new DensityVolume();
        fewVolume.FillPlane(40f);
        var manyVolume = new DensityVolume();
        manyVolume.FillPlane(40f);
        var site = new HemisphereSite(new Vector3(30f, 40f, 30f), Vector3.UnitY, 8f);

        using var few = new DebrisField();
        using var many = new DebrisField();
        Assert.NotNull(few.Explode(fewVolume, site, 6));
        Assert.NotNull(many.Explode(manyVolume, site, 36));

        Assert.True(many.Chunks.Count > few.Chunks.Count);
        Assert.True(MeanExtent(many) < MeanExtent(few));
    }

    static float MeshVolume(MeshData mesh)
    {
        double sum = 0;
        var indices = mesh.Indices;
        for (int i = 0; i < mesh.IndexCount; i += 3)
        {
            int a = indices[i] * 3;
            int b = indices[i + 1] * 3;
            int c = indices[i + 2] * 3;
            var va = new Vector3(mesh.Positions[a], mesh.Positions[a + 1], mesh.Positions[a + 2]);
            var vb = new Vector3(mesh.Positions[b], mesh.Positions[b + 1], mesh.Positions[b + 2]);
            var vc = new Vector3(mesh.Positions[c], mesh.Positions[c + 1], mesh.Positions[c + 2]);
            sum += Vector3.Dot(va, Vector3.Cross(vb, vc));
        }

        return MathF.Abs((float)(sum / 6.0));
    }

    static float MeanExtent(DebrisField field)
    {
        float sum = 0f;
        foreach (DebrisChunk chunk in field.Chunks)
        {
            float max = 0f;
            for (int i = 0; i < chunk.Mesh.VertexCount; i++)
            {
                var point = new Vector3(
                    chunk.Mesh.Positions[i * 3],
                    chunk.Mesh.Positions[i * 3 + 1],
                    chunk.Mesh.Positions[i * 3 + 2]);
                max = MathF.Max(max, point.Length());
            }

            sum += max;
        }

        return sum / field.Chunks.Count;
    }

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

        field.Tick(1f / 60f, physics, volume);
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
    public void SoftDebrisComesToRestWithoutBox3D()
    {
        var volume = new DensityVolume();
        volume.FillPlane(20f);
        var site = new HemisphereSite(new Vector3(30f, 20f, 30f), Vector3.UnitY, 6f);
        using var physics = new PhysicsFeature();
        physics.Load(browser: true, volume);
        Assert.False(physics.IsActive);

        using var field = new DebrisField();
        Assert.NotNull(field.Explode(volume, site, 24));
        int spawned = field.Chunks.Count;
        Assert.True(spawned > 0);

        const float step = 1f / 60f;
        for (int i = 0; i < 300; i++)
            field.Tick(step, physics, volume);

        Assert.Equal(spawned, field.Chunks.Count);
        int asleep = 0;
        foreach (DebrisChunk chunk in field.Chunks)
        {
            Assert.InRange(chunk.Position.Y, 10f, 40f);
            if (!chunk.IsSimulating)
                asleep++;
        }

        Assert.True(asleep > 0);
    }

    [Fact]
    public void DebrisVolumeStaysWithinTheHemisphere()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        const float radius = 4f;
        var site = new HemisphereSite(new Vector3(30f, 40f, 30f), Vector3.UnitY, radius);
        using var field = new DebrisField();
        Assert.NotNull(field.Explode(volume, site, 48));

        Assert.True(field.Chunks.Count >= 24);
        float solid = 0f;
        float boxes = 0f;
        foreach (DebrisChunk chunk in field.Chunks)
        {
            solid += MeshVolume(chunk.Mesh);
            Vector3 min = new(float.MaxValue);
            Vector3 max = new(float.MinValue);
            for (int i = 0; i < chunk.Mesh.VertexCount; i++)
            {
                var point = new Vector3(
                    chunk.Mesh.Positions[i * 3],
                    chunk.Mesh.Positions[i * 3 + 1],
                    chunk.Mesh.Positions[i * 3 + 2]);
                min = Vector3.Min(min, point);
                max = Vector3.Max(max, point);
            }

            Vector3 size = max - min;
            boxes += size.X * size.Y * size.Z;
        }

        float hemisphere = 2f / 3f * MathF.PI * radius * radius * radius;
        Assert.InRange(boxes / hemisphere, 0.7f, 1.05f);
        Assert.True(solid < hemisphere);
    }

    [Fact]
    public void OverlappingHemispheresShareTheSolid()
    {
        var separate = new DensityVolume();
        separate.FillPlane(40f);
        var shared = new DensityVolume();
        shared.FillPlane(40f);
        var first = new HemisphereSite(new Vector3(30f, 40f, 30f), Vector3.UnitY, 6f);
        var second = new HemisphereSite(new Vector3(33f, 40f, 30f), Vector3.UnitY, 6f);

        using var one = new DebrisField();
        using var two = new DebrisField();
        Assert.NotNull(one.Explode(separate, first, 16));
        Assert.NotNull(two.Explode(shared, new[] { first, second }, 16));

        float single = SolidVolume(one);
        float both = SolidVolume(two);
        Assert.True(both > single);
        Assert.True(both < single * 1.75f);

        int removed = 0;
        for (int z = 20; z <= 45; z++)
            for (int y = 30; y <= 42; y++)
                for (int x = 20; x <= 45; x++)
                    if (shared.Get(x, y, z) <= 0f && (first.Contains(new Vector3(x, y, z)) || second.Contains(new Vector3(x, y, z))))
                        removed++;
        Assert.True(both < removed);
    }

    static float SolidVolume(DebrisField field)
    {
        float sum = 0f;
        foreach (DebrisChunk chunk in field.Chunks)
            sum += MeshVolume(chunk.Mesh);
        return sum;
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
