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
    /// Density change per voxel near the surface. The stored field keeps a fraction
    /// of that step so a brush stroke can move the surface smoothly.
    /// </summary>
    public const float DensityPerVoxel = 18f;
    const float SampleScale = 32f;

    readonly short[] _samples = new short[Resolution * Resolution * Resolution];
    readonly float[] _ground = new float[Resolution * Resolution];
    bool _hasGround;

    public float Get(int x, int y, int z)
    {
        if ((uint)x > Extent || (uint)y > Extent || (uint)z > Extent)
            return -128f;
        return _samples[Index(x, y, z)] / SampleScale;
    }

    public int GoldCollected { get; private set; }
    public int SilverCollected { get; private set; }

    public void Set(int x, int y, int z, float value)
    {
        if ((uint)x > Extent || (uint)y > Extent || (uint)z > Extent)
            return;

        float previous = Get(x, y, z);
        float clamped = Math.Clamp(value, -128f, 127f);
        short stored = (short)MathF.Round(clamped * SampleScale);
        _samples[Index(x, y, z)] = stored;
        if (previous > 0f && stored <= 0)
            Collect(x, y, z);
    }

    void Collect(int x, int y, int z)
    {
        switch (OreField.At(this, x, y, z))
        {
            case OreKind.Gold:
                GoldCollected++;
                break;
            case OreKind.Silver:
                SilverCollected++;
                break;
        }
    }

    /// <summary>
    /// Original ground height for this column. Digging does not move it, so a cut
    /// can show the soil layer under the surface and rock beneath that.
    /// </summary>
    public bool TryGetGroundHeight(int x, int z, out float height)
    {
        if (!_hasGround || (uint)x > Extent || (uint)z > Extent)
        {
            height = 0f;
            return false;
        }

        height = _ground[x + Resolution * z];
        return true;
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
        _hasGround = true;
        const float heightFreq = 0.008f;
        const float detailFreq = 0.028f;
        for (int z = 0; z < Resolution; z++)
        {
            for (int x = 0; x < Resolution; x++)
            {
                float hills = PerlinNoise.Fbm(x * heightFreq, z * heightFreq, 5);
                float detail = PerlinNoise.Fbm(x * detailFreq, z * detailFreq, 3);
                float surface = 108f + hills * 46f + detail * 8f;
                _ground[x + Resolution * z] = surface;
                for (int y = 0; y < Resolution; y++)
                    Set(x, y, z, (surface - y) * DensityPerVoxel);
            }
        }
    }

    public void FillPlane(float isoY)
    {
        _hasGround = true;
        Array.Fill(_ground, isoY);
        for (int z = 0; z < Resolution; z++)
        {
            for (int y = 0; y < Resolution; y++)
            {
                float density = (isoY - y) * DensityPerVoxel;
                for (int x = 0; x < Resolution; x++)
                    Set(x, y, z, density);
            }
        }
    }

    public void CopyState(Span<short> samples, Span<float> ground, out bool hasGround, out int gold, out int silver)
    {
        if (samples.Length != _samples.Length || ground.Length != _ground.Length)
            throw new ArgumentException("Map state buffers do not match this volume.");

        _samples.AsSpan().CopyTo(samples);
        _ground.AsSpan().CopyTo(ground);
        hasGround = _hasGround;
        gold = GoldCollected;
        silver = SilverCollected;
    }

    public void Restore(ReadOnlySpan<short> samples, ReadOnlySpan<float> ground, bool hasGround, int gold, int silver)
    {
        if (samples.Length != _samples.Length || ground.Length != _ground.Length)
            throw new ArgumentException("Map state buffers do not match this volume.");

        samples.CopyTo(_samples);
        ground.CopyTo(_ground);
        _hasGround = hasGround;
        GoldCollected = gold;
        SilverCollected = silver;
    }

    static int Index(int x, int y, int z) => x + Resolution * (y + Resolution * z);
}
