namespace MarchingCubes.Features.Terrain;

/// <summary>
/// Authored surface look. None keeps the height-based dirt / rock / grass fallback.
/// Dig finds stay separate and still win when a cut exposes ore.
/// </summary>
public enum SurfaceMaterial : byte
{
    None = 0,
    Dirt = 1,
    Rock = 2,
    Grass = 3,
}
