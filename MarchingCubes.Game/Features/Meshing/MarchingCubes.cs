using System.Numerics;
using MarchingCubes.Features.Terrain;

namespace MarchingCubes.Features.Meshing;

/// <summary>
/// Classic marching cubes over a 16-cell block. Vertices are shared through an edge cache.
/// The scratch buffers live for the whole session so the cell loop does not allocate.
/// </summary>
public sealed class MarchingCubesMesher
{
    public const int Cells = 16;
    const int MaxVertices = 20000;
    const int MaxIndices = 60000;
    const int EdgeCount = Cells * (Cells + 1) * (Cells + 1);

    static readonly int[] CornerX = [0, 1, 1, 0, 0, 1, 1, 0];
    static readonly int[] CornerY = [0, 0, 1, 1, 0, 0, 1, 1];
    static readonly int[] CornerZ = [0, 0, 0, 0, 1, 1, 1, 1];

    readonly float[] _positions = new float[MaxVertices * 3];
    readonly float[] _normals = new float[MaxVertices * 3];
    readonly byte[] _colors = new byte[MaxVertices * 4];
    readonly float[] _texcoords = new float[MaxVertices * 2];
    readonly float[] _texcoords2 = new float[MaxVertices * 2];
    readonly ushort[] _indices = new ushort[MaxIndices];
    readonly int[] _xEdges = new int[EdgeCount];
    readonly int[] _yEdges = new int[EdgeCount];
    readonly int[] _zEdges = new int[EdgeCount];
    readonly HashSet<(int A, int B, SkirtMask Face)> _skirted = new();

    int _vertexCount;
    int _indexCount;
    DensityVolume? _volume;
    MaterialField? _materials;

    public MeshData Polygonize(
        DensityVolume volume,
        int originX,
        int originY,
        int originZ,
        int stride,
        float skirtDepth,
        SkirtMask skirts,
        MaterialField? materials = null)
    {
        _volume = volume;
        _materials = materials;
        _vertexCount = 0;
        _indexCount = 0;
        Array.Fill(_xEdges, -1);
        Array.Fill(_yEdges, -1);
        Array.Fill(_zEdges, -1);

        Span<float> values = stackalloc float[8];
        Span<int> cornerX = stackalloc int[8];
        Span<int> cornerY = stackalloc int[8];
        Span<int> cornerZ = stackalloc int[8];
        Span<int> edgeVertex = stackalloc int[12];

        for (int z = 0; z < Cells; z++)
        {
            for (int y = 0; y < Cells; y++)
            {
                for (int x = 0; x < Cells; x++)
                {
                    int cube = 0;
                    for (int c = 0; c < 8; c++)
                    {
                        int sx = originX + (x + CornerX[c]) * stride;
                        int sy = originY + (y + CornerY[c]) * stride;
                        int sz = originZ + (z + CornerZ[c]) * stride;
                        cornerX[c] = sx;
                        cornerY[c] = sy;
                        cornerZ[c] = sz;
                        float value = volume.Get(sx, sy, sz);
                        values[c] = value;
                        if (value > 0f)
                            cube |= 1 << c;
                    }

                    int edges = MarchingTables.EdgeTable[cube];
                    if (edges == 0)
                        continue;

                    for (int e = 0; e < 12; e++)
                    {
                        if ((edges & (1 << e)) == 0)
                        {
                            edgeVertex[e] = -1;
                            continue;
                        }

                        EdgeCorners(e, out int a, out int b);
                        edgeVertex[e] = GetEdgeVertex(
                            volume,
                            x, y, z, e,
                            cornerX[a], cornerY[a], cornerZ[a], values[a],
                            cornerX[b], cornerY[b], cornerZ[b], values[b]);
                    }

                    ReadOnlySpan<sbyte> tri = MarchingTables.TriTable;
                    int table = cube * 16;
                    for (int slot = 0; slot < 16; slot += 3)
                    {
                        int e0 = tri[table + slot];
                        if (e0 < 0)
                            break;
                        int i0 = edgeVertex[e0];
                        int i1 = edgeVertex[tri[table + slot + 1]];
                        int i2 = edgeVertex[tri[table + slot + 2]];
                        if (i0 < 0 || i1 < 0 || i2 < 0)
                            continue;
                        AddTriangle(i0, i1, i2);
                    }
                }
            }
        }

        if (skirtDepth > 0.001f && skirts != SkirtMask.None && _indexCount > 0)
            AddSkirts(originX, originY, originZ, Cells * stride, skirtDepth, skirts);

        return CopyOut();
    }

    int GetEdgeVertex(
        DensityVolume volume,
        int cellX, int cellY, int cellZ, int edge,
        int ax, int ay, int az, float aValue,
        int bx, int by, int bz, float bValue)
    {
        int slot = EdgeSlot(cellX, cellY, cellZ, edge, out int[] cache);
        int existing = cache[slot];
        if (existing >= 0)
            return existing;

        float denom = bValue - aValue;
        float t = MathF.Abs(denom) < 1e-5f ? 0.5f : (0f - aValue) / denom;
        t = Math.Clamp(t, 0f, 1f);
        var position = new Vector3(
            ax + (bx - ax) * t,
            ay + (by - ay) * t,
            az + (bz - az) * t);
        Vector3 gradient = volume.Gradient(position);
        var normal = -gradient;
        return AddVertex(position, normal);
    }

    int EdgeSlot(int x, int y, int z, int edge, out int[] cache)
    {
        switch (edge)
        {
            case 0: cache = _xEdges; return XEdge(x, y, z);
            case 1: cache = _yEdges; return YEdge(x + 1, y, z);
            case 2: cache = _xEdges; return XEdge(x, y + 1, z);
            case 3: cache = _yEdges; return YEdge(x, y, z);
            case 4: cache = _xEdges; return XEdge(x, y, z + 1);
            case 5: cache = _yEdges; return YEdge(x + 1, y, z + 1);
            case 6: cache = _xEdges; return XEdge(x, y + 1, z + 1);
            case 7: cache = _yEdges; return YEdge(x, y, z + 1);
            case 8: cache = _zEdges; return ZEdge(x, y, z);
            case 9: cache = _zEdges; return ZEdge(x + 1, y, z);
            case 10: cache = _zEdges; return ZEdge(x + 1, y + 1, z);
            default: cache = _zEdges; return ZEdge(x, y + 1, z);
        }
    }

    static int XEdge(int i, int j, int k) => i + Cells * (j + (Cells + 1) * k);
    static int YEdge(int i, int j, int k) => j + Cells * (i + (Cells + 1) * k);
    static int ZEdge(int i, int j, int k) => k + Cells * (i + (Cells + 1) * j);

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

    int AddVertex(Vector3 position, Vector3 normal)
    {
        if (_vertexCount >= MaxVertices)
            return -1;

        int v = _vertexCount++;
        int p = v * 3;
        _positions[p] = position.X;
        _positions[p + 1] = position.Y;
        _positions[p + 2] = position.Z;
        _normals[p] = normal.X;
        _normals[p + 1] = normal.Y;
        _normals[p + 2] = normal.Z;

        float up = Math.Clamp(normal.Y, 0f, 1f);
        float open = IsCovered(position) ? 0f : 1f;
        // Band against the historical 256 m height so snow and grass stay near hilltops
        // after the sparse world grew past the streamed tile.
        float height = Math.Clamp(position.Y / WorldStream.Window, 0f, 1f);
        float snow = Math.Clamp((height - 0.48f) / 0.18f, 0f, 1f) * up * open;
        var rock = new Vector3(0.46f, 0.42f, 0.38f);
        var grass = new Vector3(0.30f, 0.52f, 0.24f);
        var soil = new Vector3(0.42f, 0.28f, 0.16f);
        var snowColor = new Vector3(0.90f, 0.93f, 0.95f);
        bool hasGround = TryDepthBelowGround(position, out float depth);
        bool turf = hasGround && open > 0f && up > 0.35f && depth < 0.55f;
        Vector3 color;
        float rockMask = 0f;
        float dirtMask = 0f;
        float findMask = 0f;
        float findId = 0f;
        float grassMask = 0f;
        if (!hasGround)
        {
            float grassWeight = up * open;
            color = Vector3.Lerp(Vector3.Lerp(rock, grass, grassWeight), snowColor, snow);
            grassMask = grassWeight * (1f - snow);
        }
        else if (turf)
        {
            color = Vector3.Lerp(Vector3.Lerp(rock, grass, up), snowColor, snow);
            grassMask = up * (1f - snow);
        }
        else
        {
            OreKind ore = OreField.At(position, position.Y + depth);
            if (ore != OreKind.None)
            {
                color = OreField.Color(ore);
                findMask = 1f;
                findId = OreField.FindId(ore);
            }
            else
            {
                // Soil holds for about two meters under the original ground, then becomes rock.
                float rockBlend = Math.Clamp((depth - 1.75f) / 0.5f, 0f, 1f);
                color = Vector3.Lerp(soil, rock, rockBlend);
                rockMask = rockBlend;
                dirtMask = 1f - rockBlend;
            }
        }

        // Painted surface materials override the height fallback. Dig finds still win.
        if (findMask < 0.001f && _materials is not null)
        {
            SurfaceMaterial paint = _materials.Sample(position);
            if (paint != SurfaceMaterial.None)
            {
                rockMask = paint == SurfaceMaterial.Rock ? 1f : 0f;
                dirtMask = paint == SurfaceMaterial.Dirt ? 1f : 0f;
                grassMask = paint == SurfaceMaterial.Grass ? 1f : 0f;
                color = paint switch
                {
                    SurfaceMaterial.Rock => rock,
                    SurfaceMaterial.Dirt => soil,
                    _ => grass,
                };
            }
        }

        int c = v * 4;
        _colors[c] = (byte)(color.X * 255f);
        _colors[c + 1] = (byte)(color.Y * 255f);
        _colors[c + 2] = (byte)(color.Z * 255f);
        _colors[c + 3] = (byte)(rockMask * 255f);
        _texcoords[v * 2] = dirtMask;
        _texcoords[v * 2 + 1] = findMask;
        _texcoords2[v * 2] = findId;
        _texcoords2[v * 2 + 1] = grassMask;
        return v;
    }

    bool IsCovered(Vector3 position)
    {
        if (_volume is null)
            return false;

        int x = Math.Clamp((int)MathF.Floor(position.X + 0.5f), 0, DensityVolume.Extent);
        int z = Math.Clamp((int)MathF.Floor(position.Z + 0.5f), 0, DensityVolume.Extent);
        int y = Math.Clamp((int)MathF.Floor(position.Y) + 1, 0, DensityVolume.Extent);
        int limit = Math.Min(DensityVolume.Extent, y + 128);
        bool sawAir = false;
        for (int i = y; i <= limit; i++)
        {
            if (_volume.Get(x, i, z) > 0f)
            {
                if (sawAir)
                    return true;
            }
            else
            {
                sawAir = true;
            }
        }

        return false;
    }

    bool TryDepthBelowGround(Vector3 position, out float depth)
    {
        depth = 0f;
        if (_volume is null)
            return false;

        int x = Math.Clamp((int)MathF.Floor(position.X + 0.5f), 0, DensityVolume.Extent);
        int z = Math.Clamp((int)MathF.Floor(position.Z + 0.5f), 0, DensityVolume.Extent);
        if (!_volume.TryGetGroundHeight(x, z, out float ground))
            return false;

        depth = ground - position.Y;
        return true;
    }

    void AddTriangle(int i0, int i1, int i2)
    {
        if (_indexCount + 3 > MaxIndices)
            return;

        Vector3 a = Position(i0);
        Vector3 b = Position(i1);
        Vector3 c = Position(i2);
        Vector3 geometric = Vector3.Cross(b - a, c - a);
        Vector3 shading = Normal(i0) + Normal(i1) + Normal(i2);
        if (Vector3.Dot(geometric, shading) < 0f)
            (i1, i2) = (i2, i1);

        _indices[_indexCount++] = (ushort)i0;
        _indices[_indexCount++] = (ushort)i1;
        _indices[_indexCount++] = (ushort)i2;
    }

    void AddSkirts(int originX, int originY, int originZ, int extent, float depth, SkirtMask skirts)
    {
        _skirted.Clear();
        int surfaceIndices = _indexCount;
        float maxX = originX + extent;
        float maxY = originY + extent;
        float maxZ = originZ + extent;

        for (int i = 0; i < surfaceIndices; i += 3)
        {
            int i0 = _indices[i];
            int i1 = _indices[i + 1];
            int i2 = _indices[i + 2];
            TrySkirt(i0, i1, skirts, originX, originY, originZ, maxX, maxY, maxZ, depth);
            TrySkirt(i1, i2, skirts, originX, originY, originZ, maxX, maxY, maxZ, depth);
            TrySkirt(i2, i0, skirts, originX, originY, originZ, maxX, maxY, maxZ, depth);
        }
    }

    void TrySkirt(
        int i0, int i1, SkirtMask skirts,
        int originX, int originY, int originZ,
        float maxX, float maxY, float maxZ, float depth)
    {
        Vector3 a = Position(i0);
        Vector3 b = Position(i1);
        if (Has(skirts, SkirtMask.NegX) && OnPlane(a.X, originX) && OnPlane(b.X, originX))
            EmitSkirt(i0, i1, SkirtMask.NegX, new Vector3(depth, 0f, 0f));
        if (Has(skirts, SkirtMask.PosX) && OnPlane(a.X, maxX) && OnPlane(b.X, maxX))
            EmitSkirt(i0, i1, SkirtMask.PosX, new Vector3(-depth, 0f, 0f));
        if (Has(skirts, SkirtMask.NegY) && OnPlane(a.Y, originY) && OnPlane(b.Y, originY))
            EmitSkirt(i0, i1, SkirtMask.NegY, new Vector3(0f, depth, 0f));
        if (Has(skirts, SkirtMask.PosY) && OnPlane(a.Y, maxY) && OnPlane(b.Y, maxY))
            EmitSkirt(i0, i1, SkirtMask.PosY, new Vector3(0f, -depth, 0f));
        if (Has(skirts, SkirtMask.NegZ) && OnPlane(a.Z, originZ) && OnPlane(b.Z, originZ))
            EmitSkirt(i0, i1, SkirtMask.NegZ, new Vector3(0f, 0f, depth));
        if (Has(skirts, SkirtMask.PosZ) && OnPlane(a.Z, maxZ) && OnPlane(b.Z, maxZ))
            EmitSkirt(i0, i1, SkirtMask.PosZ, new Vector3(0f, 0f, -depth));
    }

    void EmitSkirt(int i0, int i1, SkirtMask face, Vector3 inward)
    {
        int a = Math.Min(i0, i1);
        int b = Math.Max(i0, i1);
        if (!_skirted.Add((a, b, face)))
            return;

        int c0 = CopyShifted(i0, inward);
        int c1 = CopyShifted(i1, inward);
        if (c0 < 0 || c1 < 0)
            return;

        Vector3 outward = -inward;
        Vector3 p0 = Position(i0);
        Vector3 p1 = Position(i1);
        Vector3 p2 = Position(c1);
        Vector3 geometric = Vector3.Cross(p1 - p0, p2 - p0);
        if (Vector3.Dot(geometric, outward) < 0f)
        {
            AddRawTriangle(i0, c1, i1);
            AddRawTriangle(i0, c0, c1);
        }
        else
        {
            AddRawTriangle(i0, i1, c1);
            AddRawTriangle(i0, c1, c0);
        }
    }

    int CopyShifted(int index, Vector3 offset)
    {
        Vector3 position = Position(index) + offset;
        return AddVertex(position, Normal(index));
    }

    void AddRawTriangle(int i0, int i1, int i2)
    {
        if (_indexCount + 3 > MaxIndices)
            return;
        _indices[_indexCount++] = (ushort)i0;
        _indices[_indexCount++] = (ushort)i1;
        _indices[_indexCount++] = (ushort)i2;
    }

    Vector3 Position(int index)
    {
        int p = index * 3;
        return new Vector3(_positions[p], _positions[p + 1], _positions[p + 2]);
    }

    Vector3 Normal(int index)
    {
        int p = index * 3;
        return new Vector3(_normals[p], _normals[p + 1], _normals[p + 2]);
    }

    MeshData CopyOut()
    {
        if (_vertexCount == 0 || _indexCount == 0)
            return MeshData.Empty;

        var positions = new float[_vertexCount * 3];
        var normals = new float[_vertexCount * 3];
        var colors = new byte[_vertexCount * 4];
        var texcoords = new float[_vertexCount * 2];
        var texcoords2 = new float[_vertexCount * 2];
        var indices = new ushort[_indexCount];
        _positions.AsSpan(0, positions.Length).CopyTo(positions);
        _normals.AsSpan(0, normals.Length).CopyTo(normals);
        _colors.AsSpan(0, colors.Length).CopyTo(colors);
        _texcoords.AsSpan(0, texcoords.Length).CopyTo(texcoords);
        _texcoords2.AsSpan(0, texcoords2.Length).CopyTo(texcoords2);
        _indices.AsSpan(0, _indexCount).CopyTo(indices);
        return new MeshData(positions, normals, colors, indices, _vertexCount, _indexCount, texcoords, texcoords2);
    }

    static bool OnPlane(float value, float plane) => MathF.Abs(value - plane) < 0.02f;
    static bool Has(SkirtMask mask, SkirtMask flag) => (mask & flag) != 0;
}
