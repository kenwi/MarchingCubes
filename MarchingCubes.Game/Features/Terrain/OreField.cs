using System.Numerics;

namespace MarchingCubes.Features.Terrain;

public enum OreKind
{
    None = 0,
    Gold = 1,
    Silver = 2,
}

/// <summary>
/// Gold and silver veins inside the rock. The same point stays the same metal
/// from every direction, and the soil layer above the rock stays bare.
/// </summary>
public static class OreField
{
    public const float RockDepth = 2.25f;

    public static OreKind At(DensityVolume volume, int x, int y, int z)
    {
        if (!volume.TryGetGroundHeight(x, z, out float ground))
            return OreKind.None;
        return At(new Vector3(x, y, z), ground);
    }

    public static OreKind At(Vector3 position, float ground)
    {
        if (ground - position.Y < RockDepth)
            return OreKind.None;

        // A sheet, and only where a slower field is high, so most of the rock stays bare.
        // The band is the thickness of the stream. Silver's region is wider, so a deposit holds more silver than gold.
        if (Vein(position, 0.10f, 0.025f, 11f, 4f, 7f, 0.120f, 0.018f, 3f, 9f, 1f, 0.42f))
            return OreKind.Gold;
        if (Vein(position, 0.08f, 0.020f, 60f, 5f, 22f, 0.120f, 0.015f, 33f, 7f, 9f, 0.36f))
            return OreKind.Silver;

        return OreKind.None;
    }

    static bool Vein(
        Vector3 p,
        float freq,
        float verticalFreq,
        float ox, float oy, float oz,
        float band,
        float regionFreq,
        float rx, float ry, float rz,
        float gate)
    {
        float sheet = PerlinNoise.Sample(p.X * freq + ox, p.Y * verticalFreq + oy, p.Z * freq + oz);
        if (MathF.Abs(sheet) >= band)
            return false;

        float region = PerlinNoise.Sample(p.X * regionFreq + rx, p.Y * regionFreq * 0.4f + ry, p.Z * regionFreq + rz);
        return region > gate;
    }

    public static Vector3 Color(OreKind kind) => kind switch
    {
        OreKind.Gold => new Vector3(0.92f, 0.75f, 0.28f),
        OreKind.Silver => new Vector3(0.76f, 0.78f, 0.82f),
        _ => new Vector3(0.46f, 0.42f, 0.38f),
    };
}
