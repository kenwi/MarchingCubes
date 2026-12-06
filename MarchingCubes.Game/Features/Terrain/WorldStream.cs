using System.Numerics;

namespace MarchingCubes.Features.Terrain;

/// <summary>
/// Active mesh window inside a larger sparse world. Density edits, dig finds, and
/// paint stay at absolute world coordinates; the octree only selects this tile.
/// </summary>
public readonly record struct StreamOrigin(int X, int Y, int Z)
{
    public bool Contains(int x, int y, int z, int size) =>
        x >= X && y >= Y && z >= Z
        && x + size <= X + WorldStream.Window
        && y + size <= Y + WorldStream.Window
        && z + size <= Z + WorldStream.Window;
}

public static class WorldStream
{
    /// <summary>Meshed tile edge length in meters. Matches the pre-stream world size.</summary>
    public const int Window = 256;

    /// <summary>How far the camera can drift before the tile reanchors.</summary>
    public const int Snap = 64;

    public static StreamOrigin OriginFor(Vector3 camera)
    {
        int maxOrigin = DensityVolume.Extent - Window;
        if (maxOrigin < 0)
            return new StreamOrigin(0, 0, 0);

        int originX = SnapAxis(camera.X, maxOrigin);
        int originY = SnapAxis(camera.Y, maxOrigin);
        int originZ = SnapAxis(camera.Z, maxOrigin);
        return new StreamOrigin(originX, originY, originZ);
    }

    public static bool TryRetarget(ref StreamOrigin current, Vector3 camera, out StreamOrigin next)
    {
        // Keep the tile while the camera stays inside the margin. Recompute only when
        // it drifts near an edge so snap boundaries do not chatter.
        if (InsideMargin(current, camera))
        {
            next = current;
            return false;
        }

        next = OriginFor(camera);
        if (next == current)
            return false;

        current = next;
        return true;
    }

    static bool InsideMargin(StreamOrigin origin, Vector3 camera)
    {
        float x0 = origin.X + Snap;
        float y0 = origin.Y + Snap;
        float z0 = origin.Z + Snap;
        float x1 = origin.X + Window - Snap;
        float y1 = origin.Y + Window - Snap;
        float z1 = origin.Z + Window - Snap;
        return camera.X >= x0 && camera.X <= x1
            && camera.Y >= y0 && camera.Y <= y1
            && camera.Z >= z0 && camera.Z <= z1;
    }

    static int SnapAxis(float camera, int maxOrigin)
    {
        int centered = (int)MathF.Floor(camera) - Window / 2;
        int snapped = AlignDown(centered, Snap);
        return Math.Clamp(snapped, 0, maxOrigin);
    }

    static int AlignDown(int value, int step)
    {
        if (value >= 0)
            return value / step * step;

        return (value - (step - 1)) / step * step;
    }
}
