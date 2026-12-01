using System.Numerics;

namespace MarchingCubes.Features.Rendering;

/// <summary>
/// Directional sun used by the atmosphere disc and the terrain light.
/// Azimuth and elevation match ProceduralWorld's planet sun.
/// </summary>
public sealed class SunLight
{
    public const float PlanetRadiusKm = 6371f;
    public const float AtmosphereThicknessKm = 110f;

    public float Azimuth { get; set; } = 0.85f;
    public float ElevationDegrees { get; set; } = 28f;

    public Vector3 Direction
    {
        get
        {
            float elevation = ElevationDegrees * (MathF.PI / 180f);
            return Vector3.Normalize(new Vector3(
                MathF.Cos(elevation) * MathF.Cos(Azimuth),
                MathF.Sin(elevation),
                MathF.Cos(elevation) * MathF.Sin(Azimuth)));
        }
    }

    public static Vector3 ToPlanetCamera(Vector3 worldPosition)
    {
        float altitudeKm = worldPosition.Y * 0.001f;
        return new Vector3(0f, PlanetRadiusKm + altitudeKm, 0f);
    }
}
