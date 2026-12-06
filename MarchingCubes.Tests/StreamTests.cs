using System.Numerics;
using MarchingCubes.Features.Map;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Octree;
using MarchingCubes.Features.Terrain;
using Xunit;

namespace MarchingCubes.Tests;

public class StreamTests
{
    [Fact]
    public void WorldExtentIsLargerThanTheStreamWindow()
    {
        Assert.True(DensityVolume.Extent > WorldStream.Window);
        Assert.Equal(0, DensityVolume.Extent % WorldStream.Window);
        Assert.Equal(0, WorldStream.Window % WorldStream.Snap);
    }

    [Fact]
    public void StreamTileFollowsTheCameraAcrossTheWorld()
    {
        StreamOrigin near = WorldStream.OriginFor(new Vector3(72f, 120f, 84f));
        Assert.Equal(0, near.X);
        Assert.Equal(0, near.Z);

        StreamOrigin far = WorldStream.OriginFor(new Vector3(700f, 140f, 680f));
        Assert.True(far.X > WorldStream.Window);
        Assert.True(far.Z > WorldStream.Window);
        Assert.True(far.X + WorldStream.Window <= DensityVolume.Extent);
        Assert.True(far.Z + WorldStream.Window <= DensityVolume.Extent);

        var current = near;
        Assert.True(WorldStream.TryRetarget(ref current, new Vector3(700f, 140f, 680f), out StreamOrigin next));
        Assert.Equal(far, next);
        Assert.Equal(far, current);

        // Stay inside the snap margin of the far tile - no retarget chatter.
        var inside = new Vector3(far.X + WorldStream.Window * 0.5f, far.Y + 120f, far.Z + WorldStream.Window * 0.5f);
        Assert.False(WorldStream.TryRetarget(ref current, inside, out _));
        // Leave the margin toward the world edge and the tile should move again.
        Assert.True(WorldStream.TryRetarget(ref current, new Vector3(900f, 140f, 900f), out StreamOrigin edge));
        Assert.NotEqual(far, edge);
    }

    [Fact]
    public void SparseEditsAndPaintSurviveOutsideTheInitialTile()
    {
        var volume = new DensityVolume();
        volume.SeedTerrain();
        var materials = new MaterialField();
        int x = 720;
        int y = 100;
        int z = 640;

        Assert.True(x > WorldStream.Window);
        float buried = volume.Get(x, 10, z);
        Assert.True(buried > 0f);

        volume.Set(x, y, z, -4f);
        materials.Set(x, y, z, SurfaceMaterial.Grass);
        Assert.Equal(1, volume.EditedChunkCount);
        Assert.Equal(1, materials.EditedChunkCount);
        Assert.Equal(-4f, volume.Get(x, y, z));
        Assert.Equal(SurfaceMaterial.Grass, materials.Get(x, y, z));
        Assert.Equal(buried, volume.Get(x, 10, z));
    }

    [Fact]
    public void DigFindsCollectBeyondTheFirstTile()
    {
        var volume = new DensityVolume();
        volume.SeedTerrain();
        Assert.True(DigFarFind(volume, OreKind.Gold));
        Assert.True(DigFarFind(volume, OreKind.Crystal));
        Assert.Equal(1, volume.GoldCollected);
        Assert.Equal(1, volume.CrystalCollected);
    }

    [Fact]
    public void OctreeSelectsOnlyInsideTheStreamTile()
    {
        var volume = new DensityVolume();
        volume.SeedTerrain();
        volume.FocusHills(512, 512, WorldStream.Window + 1);
        var map = new SurfaceMap();
        map.Rebuild(volume);

        var camera = new Vector3(640f, 140f, 640f);
        StreamOrigin stream = WorldStream.OriginFor(camera);
        var leaves = new List<OctreeLeaf>();
        OctreeSelector.Select(map, camera, OctreeParams.Default, leaves, stream);

        Assert.NotEmpty(leaves);
        Assert.All(leaves, leaf =>
        {
            Assert.True(leaf.X >= stream.X);
            Assert.True(leaf.Y >= stream.Y);
            Assert.True(leaf.Z >= stream.Z);
            Assert.True(leaf.X + leaf.Size <= stream.X + WorldStream.Window);
            Assert.True(leaf.Y + leaf.Size <= stream.Y + WorldStream.Window);
            Assert.True(leaf.Z + leaf.Size <= stream.Z + WorldStream.Window);
        });
        Assert.Contains(leaves, leaf => leaf.Size == 16);
    }

    [Fact]
    public void MapRoundTripKeepsFarEditsAndPaint()
    {
        var source = new DensityVolume();
        source.SeedTerrain();
        int x = 800;
        int y = 96;
        int z = 720;
        source.Set(x, y, z, -6f);
        var materials = new MaterialField();
        materials.Set(x, y, z, SurfaceMaterial.Rock);
        DigCounts finds = source.Collected;

        byte[] bytes = MapFile.ToBytes(source, materials);
        var loaded = new DensityVolume();
        var loadedMaterials = new MaterialField();
        Assert.True(MapFile.TryLoad(loaded, loadedMaterials, bytes));
        Assert.Equal(-6f, loaded.Get(x, y, z));
        Assert.Equal(SurfaceMaterial.Rock, loadedMaterials.Get(x, y, z));
        Assert.Equal(finds, loaded.Collected);
        Assert.True(loaded.TryGetGroundHeight(x, z, out float ground));
        Assert.InRange(ground, 50f, 180f);
    }

    [Fact]
    public void StreamRetargetRefocusesHillCache()
    {
        var volume = new DensityVolume();
        volume.SeedTerrain();
        float near = volume.Get(80, 100, 80);

        volume.FocusHills(640, 640, WorldStream.Window + 1);
        float farCached = volume.Get(700, 100, 700);
        float farDirect = volume.Get(900, 100, 900);

        Assert.True(near > -128f);
        Assert.True(farCached > -128f);
        Assert.True(farDirect > -128f);
        Assert.NotEqual(near, farCached);
    }

    static bool DigFarFind(DensityVolume volume, OreKind want)
    {
        for (int z = 600; z < 900; z++)
        {
            for (int x = 600; x < 900; x++)
            {
                if (!volume.TryGetGroundHeight(x, z, out float ground))
                    continue;

                int y = (int)MathF.Floor(ground - OreField.RockDepth - 1f);
                if (y < 1)
                    continue;
                if (OreField.At(volume, x, y, z) != want)
                    continue;

                float before = volume.Get(x, y, z);
                if (before <= 0f)
                    continue;

                volume.Set(x, y, z, -4f);
                return true;
            }
        }

        return false;
    }
}
