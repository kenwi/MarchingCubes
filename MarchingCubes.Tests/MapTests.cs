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
        var materials = new MaterialField();
        string path = Path.Combine(Path.GetTempPath(), $"mcubes-{Guid.NewGuid():N}.mcubes");

        try
        {
            Assert.True(MapFile.Save(source, materials, path));
            source.Set(10, 20, 12, 9f);

            var loaded = new DensityVolume();
            var loadedMaterials = new MaterialField();
            loaded.FillPlane(8f);
            Assert.True(MapFile.TryLoad(loaded, loadedMaterials, path));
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
            Assert.True(MapFile.Save(source, new MaterialField(), path));
            var loaded = new DensityVolume();
            Assert.True(MapFile.TryLoad(loaded, new MaterialField(), path));
            Assert.Equal(finds, loaded.Collected);
            Assert.Equal(4, MapFile.Version);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void BrowserHostCannotPersistMapsWithoutStorage()
    {
        MapHostBridge.ClearBrowserStorage();
        Assert.True(MapFile.CanPersist(browser: false));
        Assert.False(MapFile.CanPersist(browser: true));
        Assert.False(string.IsNullOrWhiteSpace(MapFile.BrowserPersistNotice));
        Assert.Contains("filesystem", MapFile.BrowserPersistNotice, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BrowserHostCanPersistWhenStorageIsInstalled()
    {
        MapHostBridge.ClearBrowserStorage();
        try
        {
            MapHostBridge.InstallBrowserStorage(new MemoryMapStorage());
            Assert.True(MapFile.CanPersist(browser: true));
        }
        finally
        {
            MapHostBridge.ClearBrowserStorage();
        }
    }

    [Fact]
    public void MissingOrBrokenFileLeavesTheVolumeAlone()
    {
        var volume = new DensityVolume();
        volume.FillPlane(12f);
        var materials = new MaterialField();
        materials.Set(1, 1, 1, SurfaceMaterial.Rock);
        string missing = Path.Combine(Path.GetTempPath(), $"mcubes-{Guid.NewGuid():N}.mcubes");
        Assert.False(MapFile.TryLoad(volume, materials, missing));
        Assert.Equal(127f, volume.Get(3, 4, 5));
        Assert.Equal(SurfaceMaterial.Rock, materials.Get(1, 1, 1));

        string broken = Path.Combine(Path.GetTempPath(), $"mcubes-{Guid.NewGuid():N}.mcubes");
        try
        {
            File.WriteAllBytes(broken, "nope"u8.ToArray());
            Assert.False(MapFile.TryLoad(volume, materials, broken));
            Assert.Equal(127f, volume.Get(3, 4, 5));
            Assert.Equal(SurfaceMaterial.Rock, materials.Get(1, 1, 1));
        }
        finally
        {
            if (File.Exists(broken))
                File.Delete(broken);
        }
    }

    [Fact]
    public void BytesRoundTripKeepsPaintAndEdits()
    {
        var source = new DensityVolume();
        source.FillPlane(22f);
        source.Set(8, 16, 9, -3f);
        var materials = new MaterialField();
        materials.Set(8, 16, 9, SurfaceMaterial.Grass);
        byte[] bytes = MapFile.ToBytes(source, materials);

        var fromBytes = new DensityVolume();
        var loadedMaterials = new MaterialField();
        Assert.True(MapFile.TryLoad(fromBytes, loadedMaterials, bytes));
        Assert.Equal(-3f, fromBytes.Get(8, 16, 9));
        Assert.Equal(22f, fromBytes.TryGetGroundHeight(8, 9, out float ground) ? ground : float.NaN);
        Assert.Equal(SurfaceMaterial.Grass, loadedMaterials.Get(8, 16, 9));
    }

    [Fact]
    public void SlotsKeepMapsApartAndSurfaceSaveFailures()
    {
        var storage = new MemoryMapStorage();
        var maps = new MapStore(storage);
        var first = new DensityVolume();
        first.FillPlane(30f);
        first.Set(5, 10, 6, -2f);
        var firstPaint = new MaterialField();
        firstPaint.Set(5, 10, 6, SurfaceMaterial.Dirt);
        var second = new DensityVolume();
        second.FillPlane(18f);
        second.Set(7, 12, 8, -6f);
        var secondPaint = new MaterialField();
        secondPaint.Set(7, 12, 8, SurfaceMaterial.Rock);

        Assert.True(maps.TrySave(first, firstPaint, 0, out string error));
        Assert.Equal("", error);
        Assert.True(maps.TrySave(second, secondPaint, 1, out error));
        Assert.True(storage.Exists(0));
        Assert.True(storage.Exists(1));
        Assert.False(storage.Exists(2));

        var loaded = new DensityVolume();
        var loadedPaint = new MaterialField();
        Assert.True(maps.TryLoad(loaded, loadedPaint, 0, out error));
        Assert.Equal(-2f, loaded.Get(5, 10, 6));
        Assert.Equal(SurfaceMaterial.Dirt, loadedPaint.Get(5, 10, 6));
        Assert.True(maps.TryLoad(loaded, loadedPaint, 1, out error));
        Assert.Equal(-6f, loaded.Get(7, 12, 8));
        Assert.Equal(SurfaceMaterial.Rock, loadedPaint.Get(7, 12, 8));

        storage.FailNextSave = true;
        storage.FailMessage = "disk full";
        Assert.False(maps.TrySave(first, firstPaint, 2, out error));
        Assert.Equal("disk full", error);
        Assert.False(storage.Exists(2));
    }

    [Fact]
    public void DiskSlotsWriteSeparateFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), $"mcubes-slots-{Guid.NewGuid():N}");
        try
        {
            var storage = new DiskMapStorage(root);
            var maps = new MapStore(storage);
            var volume = new DensityVolume();
            volume.FillPlane(14f);
            volume.Set(3, 9, 4, -1f);
            var materials = new MaterialField();

            Assert.True(maps.TrySave(volume, materials, 0, out _));
            volume.Set(3, 9, 4, -9f);
            Assert.True(maps.TrySave(volume, materials, 2, out _));

            Assert.True(File.Exists(Path.Combine(root, MapSlots.FileName(0))));
            Assert.True(File.Exists(Path.Combine(root, MapSlots.FileName(2))));
            Assert.False(File.Exists(Path.Combine(root, MapSlots.FileName(1))));

            var loaded = new DensityVolume();
            Assert.True(maps.TryLoad(loaded, new MaterialField(), 0, out _));
            Assert.Equal(-1f, loaded.Get(3, 9, 4));
            Assert.True(maps.TryLoad(loaded, new MaterialField(), 2, out _));
            Assert.Equal(-9f, loaded.Get(3, 9, 4));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void DiskSaveFailureIsReported()
    {
        string root = Path.Combine(Path.GetTempPath(), $"mcubes-ro-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var storage = new DiskMapStorage(Path.Combine(root, "missing-parent", "maps"));
            File.WriteAllText(Path.Combine(root, "missing-parent"), "block");
            var maps = new MapStore(storage);
            var volume = new DensityVolume();
            volume.FillPlane(10f);
            Assert.False(maps.TrySave(volume, new MaterialField(), 0, out string error));
            Assert.False(string.IsNullOrWhiteSpace(error));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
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
