namespace MarchingCubes.Features.Terrain;

/// <summary>
/// Answers whether an octree node can contain the surface. Unedited ground is a
/// height band, so empty sky and solid rock are rejected without a stored grid.
/// </summary>
public sealed class SurfaceMap
{
    public const int Block = 16;
    public const int Blocks = DensityVolume.Extent / Block;

    DensityVolume? _volume;

    public void Rebuild(DensityVolume volume) => _volume = volume;

    public void Rebuild(DensityVolume volume, int x0, int y0, int z0, int x1, int y1, int z1) =>
        _volume = volume;

    public bool ContainsSurface(int x, int y, int z, int size)
    {
        if (_volume is null)
            return false;

        return _volume.SeedCrosses(x, y, z, size) || _volume.EditsOverlap(x, y, z, size);
    }
}
