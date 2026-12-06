using System.Numerics;
using MarchingCubes.Features.Editing;
using MarchingCubes.Features.Map;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Terrain;
using Xunit;

namespace MarchingCubes.Tests;

public class MaterialTests
{
    [Fact]
    public void PaintWritesMaterialWithoutChangingDensity()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        var materials = new MaterialField();
        float before = volume.Get(40, 40, 40);

        SampleAabb bounds = Brush.Paint(materials, SurfaceMaterial.Rock, new Vector3(40f, 40f, 40f), 3f, 1f);

        Assert.Equal(SurfaceMaterial.Rock, materials.Get(40, 40, 40));
        Assert.Equal(before, volume.Get(40, 40, 40));
        Assert.True(materials.EditedChunkCount >= 1);
        Assert.True(bounds.X0 <= 40 && bounds.X1 >= 40);
    }

    [Fact]
    public void UnpaintedSamplesStayNone()
    {
        var materials = new MaterialField();
        materials.Set(8, 8, 8, SurfaceMaterial.Dirt);
        Assert.Equal(SurfaceMaterial.Dirt, materials.Get(8, 8, 8));
        Assert.Equal(SurfaceMaterial.None, materials.Get(9, 8, 8));
    }

    [Fact]
    public void MesherUsesPaintedGrassOnTheShaderPath()
    {
        var volume = new DensityVolume();
        const float surface = 40f;
        for (int z = 0; z < 20; z++)
        {
            for (int y = 0; y < 50; y++)
            {
                float value = (surface - y) * DensityVolume.DensityPerVoxel;
                for (int x = 0; x < 20; x++)
                    volume.Set(x, y, z, value);
            }
        }

        var materials = new MaterialField();
        for (int z = 0; z < 20; z++)
        {
            for (int x = 0; x < 20; x++)
                materials.Set(x, 40, z, SurfaceMaterial.Grass);
        }

        MeshData mesh = new MarchingCubesMesher().Polygonize(
            volume, 0, 32, 0, 1, 0f, SkirtMask.None, materials);

        Assert.True(mesh.VertexCount > 0);
        Assert.NotNull(mesh.Texcoords2);
        float maxGrass = 0f;
        for (int i = 0; i < mesh.VertexCount; i++)
            maxGrass = MathF.Max(maxGrass, mesh.Texcoords2![i * 2 + 1]);
        Assert.True(maxGrass > 0.9f);
    }

    [Fact]
    public void SaveAndLoadRestoresPaintSeparateFromDensity()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        volume.Set(12, 20, 14, -3f);
        var materials = new MaterialField();
        materials.Set(12, 40, 14, SurfaceMaterial.Dirt);
        materials.Set(13, 40, 14, SurfaceMaterial.Rock);
        materials.Set(14, 40, 14, SurfaceMaterial.Grass);
        string path = Path.Combine(Path.GetTempPath(), $"mcubes-paint-{Guid.NewGuid():N}.mcubes");

        try
        {
            Assert.True(MapFile.Save(volume, materials, path));
            Assert.Equal(4, MapFile.Version);

            var loadedVolume = new DensityVolume();
            var loadedMaterials = new MaterialField();
            loadedVolume.FillPlane(8f);
            loadedMaterials.Set(0, 0, 0, SurfaceMaterial.Grass);
            Assert.True(MapFile.TryLoad(loadedVolume, loadedMaterials, path));

            Assert.Equal(-3f, loadedVolume.Get(12, 20, 14));
            Assert.Equal(SurfaceMaterial.Dirt, loadedMaterials.Get(12, 40, 14));
            Assert.Equal(SurfaceMaterial.Rock, loadedMaterials.Get(13, 40, 14));
            Assert.Equal(SurfaceMaterial.Grass, loadedMaterials.Get(14, 40, 14));
            Assert.Equal(SurfaceMaterial.None, loadedMaterials.Get(0, 0, 0));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }
}
