using System.Numerics;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Terrain;

namespace MarchingCubes.Features.Octree;

public static class OctreeSelector
{
    public static void Select(SurfaceMap map, Vector3 camera, OctreeParams parameters, List<OctreeLeaf> leaves) =>
        Select(map, camera, parameters, leaves, WorldStream.OriginFor(camera));

    public static void Select(
        SurfaceMap map,
        Vector3 camera,
        OctreeParams parameters,
        List<OctreeLeaf> leaves,
        StreamOrigin stream)
    {
        parameters = parameters.Clamp();
        leaves.Clear();

        int finest = parameters.Enabled ? WorldStream.Window >> parameters.MaxDepth : 16;
        var raw = new List<(int X, int Y, int Z, int Size)>(128);
        Walk(map, camera, parameters, finest, stream.X, stream.Y, stream.Z, WorldStream.Window, raw);
        Restrict(map, raw);

        var owner = new Dictionary<(int X, int Y, int Z), int>(raw.Count);
        FillOwner(raw, owner);

        for (int i = 0; i < raw.Count; i++)
        {
            (int x, int y, int z, int size) = raw[i];
            int stride = size / MarchingCubesMesher.Cells;
            SkirtMask skirts = SkirtsFor(raw, owner, i);
            leaves.Add(new OctreeLeaf(x, y, z, size, stride, skirts));
        }
    }

    static void Walk(
        SurfaceMap map,
        Vector3 camera,
        OctreeParams parameters,
        int finest,
        int x, int y, int z, int size,
        List<(int X, int Y, int Z, int Size)> raw)
    {
        if (!map.ContainsSurface(x, y, z, size))
            return;

        float distance = DistanceToBox(camera, x, y, z, size);
        bool subdivide = size > finest && (!parameters.Enabled || distance < size * parameters.LodFactor);
        if (!subdivide)
        {
            raw.Add((x, y, z, size));
            return;
        }

        int half = size / 2;
        for (int dz = 0; dz < 2; dz++)
        {
            for (int dy = 0; dy < 2; dy++)
            {
                for (int dx = 0; dx < 2; dx++)
                    Walk(map, camera, parameters, finest, x + dx * half, y + dy * half, z + dz * half, half, raw);
            }
        }
    }

    static void Restrict(SurfaceMap map, List<(int X, int Y, int Z, int Size)> raw)
    {
        for (int guard = 0; guard < 8; guard++)
        {
            var owner = new Dictionary<(int X, int Y, int Z), int>(raw.Count);
            FillOwner(raw, owner);
            var split = new HashSet<int>();

            for (int i = 0; i < raw.Count; i++)
            {
                (int x, int y, int z, int size) = raw[i];
                int span = size / 16;
                int bx = x / 16;
                int by = y / 16;
                int bz = z / 16;
                CheckFace(owner, raw, split, bx - 1, by, bz, span, 1, 1, size);
                CheckFace(owner, raw, split, bx + span, by, bz, span, 1, 1, size);
                CheckFace(owner, raw, split, bx, by - 1, bz, span, 0, 1, size);
                CheckFace(owner, raw, split, bx, by + span, bz, span, 0, 1, size);
                CheckFace(owner, raw, split, bx, by, bz - 1, span, 1, 0, size);
                CheckFace(owner, raw, split, bx, by, bz + span, span, 1, 0, size);
            }

            if (split.Count == 0)
                return;

            var next = new List<(int X, int Y, int Z, int Size)>(raw.Count + split.Count * 4);
            for (int i = 0; i < raw.Count; i++)
            {
                if (!split.Contains(i))
                {
                    next.Add(raw[i]);
                    continue;
                }

                (int x, int y, int z, int size) = raw[i];
                int half = size / 2;
                for (int dz = 0; dz < 2; dz++)
                {
                    for (int dy = 0; dy < 2; dy++)
                    {
                        for (int dx = 0; dx < 2; dx++)
                        {
                            int cx = x + dx * half;
                            int cy = y + dy * half;
                            int cz = z + dz * half;
                            if (map.ContainsSurface(cx, cy, cz, half))
                                next.Add((cx, cy, cz, half));
                        }
                    }
                }
            }

            raw.Clear();
            raw.AddRange(next);
        }
    }

    static void CheckFace(
        Dictionary<(int X, int Y, int Z), int> owner,
        List<(int X, int Y, int Z, int Size)> raw,
        HashSet<int> split,
        int originX, int originY, int originZ,
        int span,
        int acrossY, int acrossZ,
        int size)
    {
        for (int i = 0; i < span; i++)
        {
            for (int j = 0; j < span; j++)
            {
                int x = originX;
                int y = originY;
                int z = originZ;
                if (acrossY == 1 && acrossZ == 1) { y += i; z += j; }
                else if (acrossY == 0 && acrossZ == 1) { x += i; z += j; }
                else { x += i; y += j; }

                if ((uint)x >= (uint)SurfaceMap.Blocks || (uint)y >= (uint)SurfaceMap.Blocks || (uint)z >= (uint)SurfaceMap.Blocks)
                    continue;
                if (!owner.TryGetValue((x, y, z), out int neighbor))
                    continue;
                if (raw[neighbor].Size > size * 2)
                    split.Add(neighbor);
            }
        }
    }

    static void FillOwner(List<(int X, int Y, int Z, int Size)> raw, Dictionary<(int X, int Y, int Z), int> owner)
    {
        for (int i = 0; i < raw.Count; i++)
        {
            (int x, int y, int z, int size) = raw[i];
            int span = size / 16;
            int bx = x / 16;
            int by = y / 16;
            int bz = z / 16;
            for (int dz = 0; dz < span; dz++)
            {
                for (int dy = 0; dy < span; dy++)
                {
                    for (int dx = 0; dx < span; dx++)
                        owner[(bx + dx, by + dy, bz + dz)] = i;
                }
            }
        }
    }

    static SkirtMask SkirtsFor(
        List<(int X, int Y, int Z, int Size)> raw,
        Dictionary<(int X, int Y, int Z), int> owner,
        int index)
    {
        (int x, int y, int z, int size) = raw[index];
        int span = size / 16;
        int bx = x / 16;
        int by = y / 16;
        int bz = z / 16;
        SkirtMask mask = SkirtMask.None;
        if (FaceIsCoarser(raw, owner, bx - 1, by, bz, span, 1, 1, size)) mask |= SkirtMask.NegX;
        if (FaceIsCoarser(raw, owner, bx + span, by, bz, span, 1, 1, size)) mask |= SkirtMask.PosX;
        if (FaceIsCoarser(raw, owner, bx, by - 1, bz, span, 0, 1, size)) mask |= SkirtMask.NegY;
        if (FaceIsCoarser(raw, owner, bx, by + span, bz, span, 0, 1, size)) mask |= SkirtMask.PosY;
        if (FaceIsCoarser(raw, owner, bx, by, bz - 1, span, 1, 0, size)) mask |= SkirtMask.NegZ;
        if (FaceIsCoarser(raw, owner, bx, by, bz + span, span, 1, 0, size)) mask |= SkirtMask.PosZ;
        return mask;
    }

    static bool FaceIsCoarser(
        List<(int X, int Y, int Z, int Size)> raw,
        Dictionary<(int X, int Y, int Z), int> owner,
        int originX, int originY, int originZ,
        int span, int acrossY, int acrossZ, int size)
    {
        for (int i = 0; i < span; i++)
        {
            for (int j = 0; j < span; j++)
            {
                int x = originX;
                int y = originY;
                int z = originZ;
                if (acrossY == 1 && acrossZ == 1) { y += i; z += j; }
                else if (acrossY == 0 && acrossZ == 1) { x += i; z += j; }
                else { x += i; y += j; }

                if ((uint)x >= (uint)SurfaceMap.Blocks || (uint)y >= (uint)SurfaceMap.Blocks || (uint)z >= (uint)SurfaceMap.Blocks)
                    continue;
                if (owner.TryGetValue((x, y, z), out int neighbor) && raw[neighbor].Size > size)
                    return true;
            }
        }

        return false;
    }

    static float DistanceToBox(Vector3 p, int x, int y, int z, int size)
    {
        float cx = Math.Clamp(p.X, x, x + size);
        float cy = Math.Clamp(p.Y, y, y + size);
        float cz = Math.Clamp(p.Z, z, z + size);
        float dx = p.X - cx;
        float dy = p.Y - cy;
        float dz = p.Z - cz;
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
