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
        int gold = source.GoldCollected;
        int silver = source.SilverCollected;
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
            Assert.Equal(gold, loaded.GoldCollected);
            Assert.Equal(silver, loaded.SilverCollected);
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
}
