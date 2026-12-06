using MarchingCubes.Features.Map;
using MarchingCubes.Features.Terrain;
using Xunit;

namespace MarchingCubes.Tests;

public class MapTests
{
    [Fact]
    public void SaveAndLoadRestoresEditsAndGround()
    {
        var source = new DensityVolume();
        source.FillPlane(40f);
        source.Set(10, 20, 12, -4f);
        DigCounts finds = source.Collected;
        string path = Path.Combine(Path.GetTempPath(), $"mcubes-{Guid.NewGuid():N}.mcubes");

        try
        {
            Assert.True(MapFile.Save(source, path));
            source.Set(10, 20, 12, 9f);

            var loaded = new DensityVolume();
            loaded.FillPlane(8f);
            Assert.True(MapFile.TryLoad(loaded, path));
            Assert.Equal(-4f, loaded.Get(10, 20, 12));
            Assert.Equal(127f, loaded.Get(4, 30, 6));
            Assert.True(loaded.TryGetGroundHeight(10, 12, out float ground));
            Assert.Equal(40f, ground);
            Assert.Equal(finds, loaded.Collected);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void SaveAndLoadKeepsEveryFindCounter()
    {
        var source = new DensityVolume();
        source.FillPlane(40f);
        Assert.True(Dig(source, OreKind.Gold));
        Assert.True(Dig(source, OreKind.Silver));
        Assert.True(Dig(source, OreKind.Coal));
        Assert.True(Dig(source, OreKind.Clay));
        Assert.True(Dig(source, OreKind.Crystal));
        DigCounts finds = source.Collected;
        Assert.Equal(1, finds.Gold);
        Assert.Equal(1, finds.Silver);
        Assert.Equal(1, finds.Coal);
        Assert.Equal(1, finds.Clay);
        Assert.Equal(1, finds.Crystal);

        string path = Path.Combine(Path.GetTempPath(), $"mcubes-{Guid.NewGuid():N}.mcubes");
        try
        {
            Assert.True(MapFile.Save(source, path));
            var loaded = new DensityVolume();
            Assert.True(MapFile.TryLoad(loaded, path));
            Assert.Equal(finds, loaded.Collected);
            Assert.Equal(3, MapFile.Version);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void MissingOrBrokenFileLeavesTheVolumeAlone()
    {
        var volume = new DensityVolume();
        volume.FillPlane(12f);
        string missing = Path.Combine(Path.GetTempPath(), $"mcubes-{Guid.NewGuid():N}.mcubes");
        Assert.False(MapFile.TryLoad(volume, missing));
        Assert.Equal(127f, volume.Get(3, 4, 5));

        string broken = Path.Combine(Path.GetTempPath(), $"mcubes-{Guid.NewGuid():N}.mcubes");
        try
        {
            File.WriteAllBytes(broken, "nope"u8.ToArray());
            Assert.False(MapFile.TryLoad(volume, broken));
            Assert.Equal(127f, volume.Get(3, 4, 5));
        }
        finally
        {
            if (File.Exists(broken))
                File.Delete(broken);
        }
    }

    static bool Dig(DensityVolume volume, OreKind kind)
    {
        for (int z = 4; z < 220; z++)
        {
            for (int y = 4; y < 36; y++)
            {
                for (int x = 4; x < 220; x++)
                {
                    if (OreField.At(volume, x, y, z) != kind)
                        continue;
                    volume.Set(x, y, z, -40f);
                    return true;
                }
            }
        }

        return false;
    }
}
