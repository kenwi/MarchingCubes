namespace MarchingCubes.Features.Terrain;

/// <summary>
/// Min and max density for each 16-sample block, including the shared far sample,
/// so octree nodes can reject empty space without scanning the whole volume.
/// </summary>
public sealed class SurfaceMap
{
    public const int Block = 16;
    public const int Blocks = DensityVolume.Extent / Block;

    readonly float[] _min = new float[Blocks * Blocks * Blocks];
    readonly float[] _max = new float[Blocks * Blocks * Blocks];

    public void Rebuild(DensityVolume volume) =>
        Rebuild(volume, 0, 0, 0, DensityVolume.Extent, DensityVolume.Extent, DensityVolume.Extent);

    public void Rebuild(DensityVolume volume, int x0, int y0, int z0, int x1, int y1, int z1)
    {
        int bx0 = Math.Clamp(x0 / Block, 0, Blocks - 1);
        int by0 = Math.Clamp(y0 / Block, 0, Blocks - 1);
        int bz0 = Math.Clamp(z0 / Block, 0, Blocks - 1);
        int bx1 = Math.Clamp(x1 / Block, 0, Blocks - 1);
        int by1 = Math.Clamp(y1 / Block, 0, Blocks - 1);
        int bz1 = Math.Clamp(z1 / Block, 0, Blocks - 1);

        for (int bz = bz0; bz <= bz1; bz++)
        {
            for (int by = by0; by <= by1; by++)
            {
                for (int bx = bx0; bx <= bx1; bx++)
                    RebuildBlock(volume, bx, by, bz);
            }
        }
    }

    public bool ContainsSurface(int x, int y, int z, int size)
    {
        int firstX = x / Block;
        int firstY = y / Block;
        int firstZ = z / Block;
        int lastX = (x + size) / Block - 1;
        int lastY = (y + size) / Block - 1;
        int lastZ = (z + size) / Block - 1;

        float min = 127f;
        float max = -128f;
        for (int bz = firstZ; bz <= lastZ; bz++)
        {
            for (int by = firstY; by <= lastY; by++)
            {
                for (int bx = firstX; bx <= lastX; bx++)
                {
                    int index = bx + Blocks * (by + Blocks * bz);
                    if (_min[index] < min) min = _min[index];
                    if (_max[index] > max) max = _max[index];
                }
            }
        }

        return min <= 0 && max > 0;
    }

    void RebuildBlock(DensityVolume volume, int bx, int by, int bz)
    {
        int x0 = bx * Block;
        int y0 = by * Block;
        int z0 = bz * Block;
        int x1 = Math.Min(DensityVolume.Extent, x0 + Block);
        int y1 = Math.Min(DensityVolume.Extent, y0 + Block);
        int z1 = Math.Min(DensityVolume.Extent, z0 + Block);

        float min = 127f;
        float max = -128f;
        for (int z = z0; z <= z1; z++)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float value = volume.Get(x, y, z);
                    if (value < min) min = value;
                    if (value > max) max = value;
                }
            }
        }

        _min[bx + Blocks * (by + Blocks * bz)] = min;
        _max[bx + Blocks * (by + Blocks * bz)] = max;
    }
}
