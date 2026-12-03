using System.Numerics;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Terrain;
using Xunit;

namespace MarchingCubes.Tests;

public class OreTests
{
    [Fact]
    public void SoilHasNoOreAndRockContainsBothMetals()
    {
        const float ground = 40f;
        int gold = 0;
        int silver = 0;
        for (int z = 0; z < DensityVolume.Extent; z++)
        {
            for (int y = 0; y < 40; y++)
            {
                for (int x = 0; x < DensityVolume.Extent; x++)
                {
                    var kind = OreField.At(new Vector3(x, y, z), ground);
                    if (ground - y < OreField.RockDepth)
                        Assert.Equal(OreKind.None, kind);
                    else if (kind == OreKind.Gold)
                        gold++;
                    else if (kind == OreKind.Silver)
                        silver++;
                }
            }
        }

        Assert.True(gold > 0);
        Assert.True(silver > 0);
    }

    [Fact]
    public void DeletingASolidOreVoxelCountsOnce()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        Assert.True(TryFind(volume, OreKind.Gold, out int gx, out int gy, out int gz));
        Assert.True(TryFind(volume, OreKind.Silver, out int sx, out int sy, out int sz));

        volume.Set(gx, gy, gz, -40f);
        volume.Set(sx, sy, sz, -40f);
        volume.Set(gx, gy, gz, -40f);
        Assert.Equal(1, volume.GoldCollected);
        Assert.Equal(1, volume.SilverCollected);

        volume.Set(gx, 39, gz, -40f);
        Assert.Equal(OreKind.None, OreField.At(volume, gx, 39, gz));
        Assert.Equal(1, volume.GoldCollected);
    }

    [Fact]
    public void ACutThroughGoldIsColoredGold()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        Assert.True(TryFind(volume, OreKind.Gold, out int x, out int y, out int z));

        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int sy = y; sy <= y + 4; sy++)
                    volume.Set(x + dx, sy, z + dz, -80f);
            }
        }

        int originX = Math.Clamp(x / 16 * 16, 0, DensityVolume.Extent - 16);
        int originY = Math.Clamp((y - 1) / 16 * 16, 0, DensityVolume.Extent - 16);
        int originZ = Math.Clamp(z / 16 * 16, 0, DensityVolume.Extent - 16);
        MeshData mesh = new MarchingCubesMesher().Polygonize(volume, originX, originY, originZ, 1, 0f, SkirtMask.None);

        int red = 0;
        int blue = 0;
        float nearest = float.MaxValue;
        var spot = new Vector3(x, y - 0.35f, z);
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            var position = new Vector3(mesh.Positions[i * 3], mesh.Positions[i * 3 + 1], mesh.Positions[i * 3 + 2]);
            float distance = Vector3.Distance(position, spot);
            if (distance > 1.2f || distance >= nearest)
                continue;
            nearest = distance;
            red = mesh.Colors[i * 4];
            blue = mesh.Colors[i * 4 + 2];
        }

        Assert.True(nearest < float.MaxValue);
        Assert.True(red > 200);
        Assert.True(blue < 120);
    }

    [Fact]
    public void SurveyEstimatesBothDeposits()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        var survey = new OreSurvey();
        survey.Build(volume);

        Assert.True(survey.Gold > 0);
        Assert.True(survey.Silver > survey.Gold);
        Assert.True(survey.Meshes.Count > 0);
        Assert.True(survey.Meshes[0].VertexCount >= 8);
    }

    [Fact]
    public void MarchingCubesTracesTheOreSet()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        Assert.True(TryFind(volume, OreKind.Gold, out int x, out int y, out int z));

        MeshData mesh = new OreSurface().Polygonize(volume, x / 16 * 16, y / 16 * 16, z / 16 * 16);
        Assert.True(mesh.VertexCount >= 3);

        bool gold = false;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            if (mesh.Colors[i * 4] > 200 && mesh.Colors[i * 4 + 2] < 120)
                gold = true;
        }

        Assert.True(gold);
    }

    static bool TryFind(DensityVolume volume, OreKind kind, out int x, out int y, out int z)
    {
        for (int iz = 4; iz < 160; iz++)
        {
            for (int iy = 4; iy < 36; iy++)
            {
                for (int ix = 4; ix < 160; ix++)
                {
                    if (OreField.At(volume, ix, iy, iz) != kind)
                        continue;
                    if (OreField.At(new Vector3(ix, iy - 0.35f, iz), 40f) != kind)
                        continue;
                    x = ix;
                    y = iy;
                    z = iz;
                    return true;
                }
            }
        }

        x = y = z = 0;
        return false;
    }
}
