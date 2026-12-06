using System.Numerics;
using MarchingCubes.Features.Meshing;

namespace MarchingCubes.Features.Terrain;

/// <summary>
/// Marching cubes over the ore samples. A sample is solid when it holds any dig
/// find, so the mesh is the surface of that set. Built a few chunks at a time.
/// </summary>
public sealed class OreSurface
{
    public const int Cells = 16;
    public const int Window = 256;
    public const int ChunksPerAxis = Window / Cells;
    public const int ChunkCount = ChunksPerAxis * ChunksPerAxis * ChunksPerAxis;

    const int Grid = Cells + 1;
    const int MaxVertices = 20000;

    static readonly int[] CornerX = [0, 1, 1, 0, 0, 1, 1, 0];
    static readonly int[] CornerY = [0, 0, 1, 1, 0, 0, 1, 1];
    static readonly int[] CornerZ = [0, 0, 0, 0, 1, 1, 1, 1];

    readonly List<MeshData> _meshes = new();
    readonly List<float> _positions = new(MaxVertices * 3);
    readonly List<float> _normals = new(MaxVertices * 3);
    readonly List<byte> _colors = new(MaxVertices * 4);
    readonly List<ushort> _indices = new(MaxVertices);
    readonly byte[] _grid = new byte[Grid * Grid * Grid];

    int _cursor;
    int _originX;
    int _originZ;

    public bool IsComplete { get; private set; }
    public int ChunksDone => _cursor;
    public IReadOnlyList<MeshData> Meshes => _meshes;

    public void Focus(int x, int z)
    {
        int originX = Snap(x);
        int originZ = Snap(z);
        if (originX == _originX && originZ == _originZ)
            return;

        _originX = originX;
        _originZ = originZ;
        Reset();
    }

    public void Reset()
    {
        _meshes.Clear();
        _positions.Clear();
        _normals.Clear();
        _colors.Clear();
        _indices.Clear();
        _cursor = 0;
        IsComplete = false;
    }

    public void Step(DensityVolume volume, int chunks)
    {
        if (IsComplete)
            return;

        int end = Math.Min(ChunkCount, _cursor + Math.Max(chunks, 1));
        while (_cursor < end)
        {
            int cursor = _cursor++;
            int ix = cursor % ChunksPerAxis;
            int iy = cursor / ChunksPerAxis % ChunksPerAxis;
            int iz = cursor / (ChunksPerAxis * ChunksPerAxis);
            Emit(volume, _originX + ix * Cells, iy * Cells, _originZ + iz * Cells);
        }

        if (_cursor >= ChunkCount)
        {
            Flush();
            IsComplete = true;
        }
    }

    public MeshData Polygonize(DensityVolume volume, int originX, int originY, int originZ)
    {
        _meshes.Clear();
        _positions.Clear();
        _normals.Clear();
        _colors.Clear();
        _indices.Clear();
        Emit(volume, originX, originY, originZ);
        Flush();
        MeshData mesh = _meshes.Count == 0 ? MeshData.Empty : _meshes[0];
        _meshes.Clear();
        return mesh;
    }

    void Emit(DensityVolume volume, int originX, int originY, int originZ)
    {
        if (!HoldsRock(volume, originX, originY, originZ))
            return;

        for (int z = 0; z < Grid; z++)
        {
            for (int y = 0; y < Grid; y++)
            {
                for (int x = 0; x < Grid; x++)
                {
                    OreKind kind = OreField.At(volume, originX + x, originY + y, originZ + z);
                    _grid[x + Grid * (y + Grid * z)] = (byte)kind;
                }
            }
        }

        Span<Vector3> positions = stackalloc Vector3[3];
        Span<Vector3> normals = stackalloc Vector3[3];
        Span<OreKind> kinds = stackalloc OreKind[3];
        ReadOnlySpan<ushort> edgeTable = MarchingTables.EdgeTable;
        ReadOnlySpan<sbyte> triTable = MarchingTables.TriTable;

        for (int z = 0; z < Cells; z++)
        {
            for (int y = 0; y < Cells; y++)
            {
                for (int x = 0; x < Cells; x++)
                {
                    int cube = 0;
                    for (int c = 0; c < 8; c++)
                    {
                        if (Sample(x + CornerX[c], y + CornerY[c], z + CornerZ[c]) != OreKind.None)
                            cube |= 1 << c;
                    }

                    int edges = edgeTable[cube];
                    if (edges == 0)
                        continue;

                    int table = cube * 16;
                    for (int slot = 0; slot < 16; slot += 3)
                    {
                        int e0 = triTable[table + slot];
                        if (e0 < 0)
                            break;

                        EdgePoint(originX, originY, originZ, x, y, z, e0, out positions[0], out normals[0], out kinds[0]);
                        EdgePoint(originX, originY, originZ, x, y, z, triTable[table + slot + 1], out positions[1], out normals[1], out kinds[1]);
                        EdgePoint(originX, originY, originZ, x, y, z, triTable[table + slot + 2], out positions[2], out normals[2], out kinds[2]);

                        Vector3 geometric = Vector3.Cross(positions[1] - positions[0], positions[2] - positions[0]);
                        Vector3 shading = normals[0] + normals[1] + normals[2];
                        if (Vector3.Dot(geometric, shading) < 0f)
                        {
                            (positions[1], positions[2]) = (positions[2], positions[1]);
                            (normals[1], normals[2]) = (normals[2], normals[1]);
                            (kinds[1], kinds[2]) = (kinds[2], kinds[1]);
                        }

                        AddTriangle(positions, normals, kinds);
                    }
                }
            }
        }
    }

    bool HoldsRock(DensityVolume volume, int originX, int originY, int originZ)
    {
        float highest = float.NegativeInfinity;
        bool any = false;
        int x1 = Math.Min(originX + Cells, DensityVolume.Extent);
        int z1 = Math.Min(originZ + Cells, DensityVolume.Extent);
        for (int z = originZ; z <= z1; z++)
        {
            for (int x = originX; x <= x1; x++)
            {
                if (!volume.TryGetGroundHeight(x, z, out float ground))
                    continue;
                any = true;
                if (ground > highest)
                    highest = ground;
            }
        }

        return any && originY <= highest - OreField.RockDepth;
    }

    OreKind Sample(int x, int y, int z) => (OreKind)_grid[x + Grid * (y + Grid * z)];

    void EdgePoint(
        int originX, int originY, int originZ,
        int x, int y, int z, int edge,
        out Vector3 position, out Vector3 normal, out OreKind kind)
    {
        EdgeCorners(edge, out int a, out int b);
        int ax = x + CornerX[a];
        int ay = y + CornerY[a];
        int az = z + CornerZ[a];
        int bx = x + CornerX[b];
        int by = y + CornerY[b];
        int bz = z + CornerZ[b];
        OreKind ka = Sample(ax, ay, az);
        OreKind kb = Sample(bx, by, bz);
        bool aSolid = ka != OreKind.None;
        position = new Vector3(
            originX + (ax + bx) * 0.5f,
            originY + (ay + by) * 0.5f,
            originZ + (az + bz) * 0.5f);
        normal = aSolid
            ? new Vector3(bx - ax, by - ay, bz - az)
            : new Vector3(ax - bx, ay - by, az - bz);
        kind = aSolid ? ka : kb;
    }

    static void EdgeCorners(int edge, out int a, out int b)
    {
        (a, b) = edge switch
        {
            0 => (0, 1),
            1 => (1, 2),
            2 => (2, 3),
            3 => (3, 0),
            4 => (4, 5),
            5 => (5, 6),
            6 => (6, 7),
            7 => (7, 4),
            8 => (0, 4),
            9 => (1, 5),
            10 => (2, 6),
            _ => (3, 7),
        };
    }

    void AddTriangle(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> normals, ReadOnlySpan<OreKind> kinds)
    {
        if (_positions.Count / 3 + 3 > MaxVertices)
            Flush();

        ushort start = (ushort)(_positions.Count / 3);
        for (int i = 0; i < 3; i++)
        {
            _positions.Add(positions[i].X);
            _positions.Add(positions[i].Y);
            _positions.Add(positions[i].Z);
            _normals.Add(normals[i].X);
            _normals.Add(normals[i].Y);
            _normals.Add(normals[i].Z);
            Vector3 color = OreField.Color(kinds[i]);
            _colors.Add((byte)(color.X * 255f));
            _colors.Add((byte)(color.Y * 255f));
            _colors.Add((byte)(color.Z * 255f));
            _colors.Add(255);
        }

        _indices.Add(start);
        _indices.Add((ushort)(start + 1));
        _indices.Add((ushort)(start + 2));
    }

    static int Snap(int value)
    {
        int origin = Math.Clamp(value, 0, DensityVolume.Extent);
        origin = origin / Window * Window;
        return Math.Min(origin, Math.Max(0, DensityVolume.Extent - Window));
    }

    void Flush()
    {
        if (_indices.Count == 0)
            return;

        _meshes.Add(new MeshData(
            _positions.ToArray(),
            _normals.ToArray(),
            _colors.ToArray(),
            _indices.ToArray(),
            _positions.Count / 3,
            _indices.Count));
        _positions.Clear();
        _normals.Clear();
        _colors.Clear();
        _indices.Clear();
    }
}
