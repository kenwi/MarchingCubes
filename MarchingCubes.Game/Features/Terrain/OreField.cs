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

        float gold = PerlinNoise.Sample(position.X * 0.022f, position.Y * 0.022f, position.Z * 0.022f);
        if (MathF.Abs(gold) < 0.018f)
            return OreKind.Gold;

        float silver = PerlinNoise.Sample(position.X * 0.026f + 80f, position.Y * 0.026f + 40f, position.Z * 0.026f + 60f);
        if (MathF.Abs(silver) < 0.016f)
            return OreKind.Silver;

        return OreKind.None;
    }

    public static Vector3 Color(OreKind kind) => kind switch
    {
        OreKind.Gold => new Vector3(0.92f, 0.75f, 0.28f),
        OreKind.Silver => new Vector3(0.76f, 0.78f, 0.82f),
        _ => new Vector3(0.46f, 0.42f, 0.38f),
    };
}
