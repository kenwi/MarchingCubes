using System.Numerics;

namespace MarchingCubes.Features.Terrain;

public enum OreKind
{
    None = 0,
    Gold = 1,
    Silver = 2,
    Coal = 3,
    Clay = 4,
    Crystal = 5,
}

/// <summary>
/// Diggable finds inside the rock. The same point stays the same kind from every
/// direction, and the soil layer above the rock stays bare.
/// </summary>
public static class OreField
{
    public const float RockDepth = 2.25f;

    /// <summary>
    /// Atlas tile id in [0, 1] for the finds texture (3x2). Gold=0 … Crystal=1.
    /// </summary>
    public static float FindId(OreKind kind) => kind switch
    {
        OreKind.Gold => 0f,
        OreKind.Silver => 0.25f,
        OreKind.Coal => 0.5f,
        OreKind.Clay => 0.75f,
        OreKind.Crystal => 1f,
        _ => 0f,
    };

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

        // Sheets gated by a slower field so most of the rock stays bare.
        // Order is priority when veins overlap. Silver's region is wider than gold.
        if (Vein(position, 0.10f, 0.025f, 11f, 4f, 7f, 0.120f, 0.018f, 3f, 9f, 1f, 0.42f))
            return OreKind.Gold;
        if (Vein(position, 0.08f, 0.020f, 60f, 5f, 22f, 0.120f, 0.015f, 33f, 7f, 9f, 0.36f))
            return OreKind.Silver;
        if (Vein(position, 0.07f, 0.018f, 91f, 12f, 41f, 0.145f, 0.014f, 17f, 4f, 28f, 0.34f))
            return OreKind.Coal;
        if (Vein(position, 0.09f, 0.022f, 140f, 8f, 55f, 0.130f, 0.016f, 48f, 11f, 19f, 0.38f))
            return OreKind.Clay;
        if (Vein(position, 0.11f, 0.028f, 200f, 15f, 73f, 0.095f, 0.020f, 62f, 3f, 37f, 0.48f))
            return OreKind.Crystal;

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
        OreKind.Coal => new Vector3(0.14f, 0.13f, 0.12f),
        OreKind.Clay => new Vector3(0.66f, 0.42f, 0.28f),
        OreKind.Crystal => new Vector3(0.45f, 0.62f, 0.88f),
        _ => new Vector3(0.46f, 0.42f, 0.38f),
    };
}
