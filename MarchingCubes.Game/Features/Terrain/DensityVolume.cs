using System.Numerics;

namespace MarchingCubes.Features.Terrain;

/// <summary>
/// Full-resolution scalar field. The far sample is <see cref="Extent"/> so octree
/// nodes can share faces: indices run 0 through Extent inclusive.
/// </summary>
public sealed class DensityVolume
{
    public const int Extent = 256;
    public const int Resolution = Extent + 1;

    /// <summary>
    /// Density change per voxel near the surface. Large enough that a fractional
    /// height survives the sbyte quantizer, so marching cubes does not snap to the grid.
    /// </summary>
    public const float DensityPerVoxel = 18f;

    readonly sbyte[] _samples = new sbyte[Resolution * Resolution * Resolution];

    public sbyte Get(int x, int y, int z)
    {
        if ((uint)x > Extent || (uint)y > Extent || (uint)z > Extent)
            return -128;
        return _samples[Index(x, y, z)];
    }

    public void Set(int x, int y, int z, sbyte value)
    {
        if ((uint)x > Extent || (uint)y > Extent || (uint)z > Extent)
            return;
        _samples[Index(x, y, z)] = value;
    }

    public float Sample(float x, float y, float z)
    {
        if (x < 0f || y < 0f || z < 0f || x > Extent || y > Extent || z > Extent)
            return -128f;

        int x0 = (int)MathF.Floor(x);
        int y0 = (int)MathF.Floor(y);
        int z0 = (int)MathF.Floor(z);
        int x1 = Math.Min(x0 + 1, Extent);
        int y1 = Math.Min(y0 + 1, Extent);
        int z1 = Math.Min(z0 + 1, Extent);
        float tx = x - x0;
        float ty = y - y0;
        float tz = z - z0;

        float c000 = Get(x0, y0, z0);
        float c100 = Get(x1, y0, z0);
        float c010 = Get(x0, y1, z0);
        float c110 = Get(x1, y1, z0);
        float c001 = Get(x0, y0, z1);
        float c101 = Get(x1, y0, z1);
        float c011 = Get(x0, y1, z1);
        float c111 = Get(x1, y1, z1);

        float c00 = c000 + (c100 - c000) * tx;
        float c10 = c010 + (c110 - c010) * tx;
        float c01 = c001 + (c101 - c001) * tx;
        float c11 = c011 + (c111 - c011) * tx;
        float c0 = c00 + (c10 - c00) * ty;
        float c1 = c01 + (c11 - c01) * ty;
        return c0 + (c1 - c0) * tz;
    }

    public Vector3 Gradient(Vector3 p)
    {
        const float step = 0.5f;
        float dx = Sample(p.X + step, p.Y, p.Z) - Sample(p.X - step, p.Y, p.Z);
        float dy = Sample(p.X, p.Y + step, p.Z) - Sample(p.X, p.Y - step, p.Z);
        float dz = Sample(p.X, p.Y, p.Z + step) - Sample(p.X, p.Y, p.Z - step);
        var g = new Vector3(dx, dy, dz);
        if (g.LengthSquared() < 1e-6f)
            return Vector3.UnitY;
        return Vector3.Normalize(g);
    }

    public void SeedTerrain()
    {
        const float heightFreq = 0.012f;
        const float caveFreq = 0.028f;
        for (int z = 0; z < Resolution; z++)
        {
            for (int x = 0; x < Resolution; x++)
            {
                float hills = PerlinNoise.Fbm(x * heightFreq, 0.25f, z * heightFreq, 4);
                float surface = 108f + hills * 42f;
                float warp = PerlinNoise.Fbm(x * caveFreq, 0.2f, z * caveFreq, 3);
                for (int y = 0; y < Resolution; y++)
                {
                    float caves = PerlinNoise.Fbm(x * caveFreq, y * caveFreq, z * caveFreq, 3);
                    float signed = surface - y + warp * 5f + caves * 4f;
                    if (y < surface - 14f)
                    {
                        float cave = MathF.Max(0f, caves - 0.45f);
                        signed -= cave * cave * 90f;
                    }

                    Set(x, y, z, (sbyte)Math.Clamp(signed * DensityPerVoxel, -128f, 127f));
                }
            }
        }
    }

    public void FillPlane(float isoY)
    {
        for (int z = 0; z < Resolution; z++)
        {
            for (int y = 0; y < Resolution; y++)
            {
                float density = (isoY - y) * 20f;
                sbyte value = (sbyte)Math.Clamp(density, -128f, 127f);
                for (int x = 0; x < Resolution; x++)
                    Set(x, y, z, value);
            }
        }
    }

    static int Index(int x, int y, int z) => x + Resolution * (y + Resolution * z);
}
