using System.Numerics;
using MarchingCubes.Features.Meshing;

namespace MarchingCubes.Features.Terrain;

/// <summary>
/// Coarse sample of dig finds in the rock. Each sample stands for a small cube,
/// so the totals are an estimate of the deposit.
/// </summary>
public sealed class OreSurvey
{
    public const int Stride = 2;

    const int MaxVertices = 8000 * 8;

    readonly List<MeshData> _meshes = new();
    readonly List<float> _positions = new(MaxVertices * 3);
    readonly List<float> _normals = new(MaxVertices * 3);
    readonly List<byte> _colors = new(MaxVertices * 4);
    readonly List<ushort> _indices = new(MaxVertices / 8 * 36);

    public const int Window = 256;

    int _focusX;
    int _focusZ;

    public int Gold { get; private set; }
    public int Silver { get; private set; }
    public int Coal { get; private set; }
    public int Clay { get; private set; }
    public int Crystal { get; private set; }
    public bool IsBuilt { get; private set; }
    public IReadOnlyList<MeshData> Meshes => _meshes;

    public void Focus(int x, int z)
    {
        int originX = Snap(x);
        int originZ = Snap(z);
        if (originX == _focusX && originZ == _focusZ)
            return;

        _focusX = originX;
        _focusZ = originZ;
        IsBuilt = false;
    }

    public void Ensure(DensityVolume volume)
    {
        if (!IsBuilt)
            Build(volume);
    }

    public void Invalidate() => IsBuilt = false;

    public void Build(DensityVolume volume)
    {
        _meshes.Clear();
        _positions.Clear();
        _normals.Clear();
        _colors.Clear();
        _indices.Clear();
        Gold = 0;
        Silver = 0;
        Coal = 0;
        Clay = 0;
        Crystal = 0;
        int scale = Stride * Stride * Stride;

        int x1 = Math.Min(DensityVolume.Extent, _focusX + Window);
        int z1 = Math.Min(DensityVolume.Extent, _focusZ + Window);
        for (int z = _focusZ; z <= z1; z += Stride)
        {
            for (int x = _focusX; x <= x1; x += Stride)
            {
                if (!volume.TryGetGroundHeight(x, z, out float ground))
                    continue;

                int bottom = (int)MathF.Floor(ground - OreField.RockDepth);
                for (int y = 0; y <= bottom; y += Stride)
                {
                    OreKind kind = OreField.At(new Vector3(x, y, z), ground);
                    if (kind == OreKind.None)
                        continue;

                    switch (kind)
                    {
                        case OreKind.Gold:
                            Gold += scale;
                            break;
                        case OreKind.Silver:
                            Silver += scale;
                            break;
                        case OreKind.Coal:
                            Coal += scale;
                            break;
                        case OreKind.Clay:
                            Clay += scale;
                            break;
                        case OreKind.Crystal:
                            Crystal += scale;
                            break;
                    }

                    if (_positions.Count / 3 + 8 > MaxVertices)
                        Flush();

                    AddCube(new Vector3(x, y, z), Stride, OreField.Color(kind));
                }
            }
        }

        Flush();
        IsBuilt = true;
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

    void AddCube(Vector3 center, float size, Vector3 color)
    {
        ushort start = (ushort)(_positions.Count / 3);
        float h = size * 0.5f;
        ReadOnlySpan<Vector3> corners =
        [
            new(-h, -h, -h), new(h, -h, -h), new(h, h, -h), new(-h, h, -h),
            new(-h, -h, h), new(h, -h, h), new(h, h, h), new(-h, h, h),
        ];
        byte r = (byte)(color.X * 255f);
        byte g = (byte)(color.Y * 255f);
        byte b = (byte)(color.Z * 255f);
        for (int i = 0; i < corners.Length; i++)
        {
            Vector3 p = center + corners[i];
            _positions.Add(p.X);
            _positions.Add(p.Y);
            _positions.Add(p.Z);
            _normals.Add(0f);
            _normals.Add(1f);
            _normals.Add(0f);
            _colors.Add(r);
            _colors.Add(g);
            _colors.Add(b);
            _colors.Add(255);
        }

        ReadOnlySpan<byte> faces =
        [
            4, 5, 6, 4, 6, 7,
            1, 0, 3, 1, 3, 2,
            0, 4, 7, 0, 7, 3,
            5, 1, 2, 5, 2, 6,
            0, 1, 5, 0, 5, 4,
            3, 7, 6, 3, 6, 2,
        ];
        for (int i = 0; i < faces.Length; i++)
            _indices.Add((ushort)(start + faces[i]));
    }
}
