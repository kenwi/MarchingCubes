using System.Numerics;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Terrain;
using Raylib_cs;

namespace MarchingCubes.Features.Octree;

public sealed class OctreeFeature : IDisposable
{
    const int RemeshBudget = 4;

    readonly MarchingCubesMesher _mesher = new();
    readonly SurfaceMap _surface = new();
    readonly NodeResidency _residency = new();
    readonly Dictionary<NodeKey, GpuMesh> _meshes = new();
    readonly List<OctreeLeaf> _leaves = new();
    readonly Queue<NodeKey> _queue = new();
    readonly HashSet<NodeKey> _queued = new();

    DensityVolume? _volume;
    float _meshedSkirt = float.NaN;

    public OctreeParams Params { get; set; } = OctreeParams.Default;
    public int ActiveLeaves => _leaves.Count;
    public int TriangleCount { get; private set; }
    public int QueuedRemesh => _queue.Count;

    public void Load(DensityVolume volume, Vector3 camera)
    {
        _volume = volume;
        _surface.Rebuild(volume);
        Params = Params.Clamp();
        _meshedSkirt = Params.SkirtDepth;
        Select(camera);
        while (RemeshOne())
        {
        }

        Recount();
    }

    public void Reload(Vector3 camera)
    {
        if (_volume is null)
            return;

        _surface.Rebuild(_volume);
        _residency.MarkAll();
        _queue.Clear();
        _queued.Clear();
        Select(camera);
        while (RemeshOne())
        {
        }

        Recount();
    }

    public void MarkEdited(int x0, int y0, int z0, int x1, int y1, int z1)
    {
        if (_volume is null)
            return;
        _surface.Rebuild(_volume, x0, y0, z0, x1, y1, z1);
        _residency.MarkRegion(x0, y0, z0, x1, y1, z1);
    }

    public void Update(Vector3 camera)
    {
        if (_volume is null)
            return;

        Params = Params.Clamp();
        if (MathF.Abs(_meshedSkirt - Params.SkirtDepth) > 0.001f)
        {
            _meshedSkirt = Params.SkirtDepth;
            _residency.MarkAll();
        }

        Select(camera);

        int budget = RemeshBudget;
        while (budget > 0 && RemeshOne())
            budget--;

        Recount();
    }

    public void Draw(Material material) => Draw(material, null, 0f);

    public void DrawOverlapping(Material material, Vector3 center, float radius) =>
        Draw(material, center, radius);

    void Draw(Material material, Vector3? center, float radius)
    {
        byte skirt = Params.SkirtQuantized;
        float radiusSq = radius * radius;
        for (int i = 0; i < _leaves.Count; i++)
        {
            OctreeLeaf leaf = _leaves[i];
            if (center is Vector3 point && !Overlaps(leaf, point, radiusSq))
                continue;
            if (_meshes.TryGetValue(leaf.Key(skirt), out GpuMesh? mesh))
                mesh.Draw(material);
        }
    }

    static bool Overlaps(OctreeLeaf leaf, Vector3 center, float radiusSq)
    {
        float dx = Outside(center.X, leaf.X, leaf.X + leaf.Size);
        float dy = Outside(center.Y, leaf.Y, leaf.Y + leaf.Size);
        float dz = Outside(center.Z, leaf.Z, leaf.Z + leaf.Size);
        return dx * dx + dy * dy + dz * dz <= radiusSq;
    }

    static float Outside(float value, float min, float max)
    {
        if (value < min)
            return min - value;
        if (value > max)
            return value - max;
        return 0f;
    }

    public void Dispose()
    {
        foreach (GpuMesh mesh in _meshes.Values)
            mesh.Dispose();
        _meshes.Clear();
    }

    void Select(Vector3 camera)
    {
        OctreeSelector.Select(_surface, camera, Params, _leaves);
        byte skirt = Params.SkirtQuantized;
        for (int i = 0; i < _leaves.Count; i++)
        {
            NodeKey key = _leaves[i].Key(skirt);
            bool known = _residency.IsCached(key);
            _residency.Remember(key);
            if (!known || _residency.IsDirty(key))
                Enqueue(key);
        }
    }

    bool RemeshOne()
    {
        if (_volume is null || _queue.Count == 0)
            return false;

        NodeKey key = _queue.Dequeue();
        _queued.Remove(key);
        _residency.Consume(key);

        OctreeLeaf? leaf = null;
        byte skirt = Params.SkirtQuantized;
        for (int i = 0; i < _leaves.Count; i++)
        {
            if (_leaves[i].Key(skirt).Equals(key))
            {
                leaf = _leaves[i];
                break;
            }
        }

        if (leaf is null)
            return true;

        MeshData data = _mesher.Polygonize(
            _volume,
            leaf.Value.X,
            leaf.Value.Y,
            leaf.Value.Z,
            leaf.Value.Stride,
            Params.SkirtDepth,
            leaf.Value.Skirts);

        if (!_meshes.TryGetValue(key, out GpuMesh? mesh))
        {
            mesh = new GpuMesh();
            _meshes.Add(key, mesh);
        }

        mesh.Upload(data);
        return true;
    }

    void Enqueue(NodeKey key)
    {
        if (_queued.Add(key))
            _queue.Enqueue(key);
    }

    void Recount()
    {
        int triangles = 0;
        byte skirt = Params.SkirtQuantized;
        for (int i = 0; i < _leaves.Count; i++)
        {
            if (_meshes.TryGetValue(_leaves[i].Key(skirt), out GpuMesh? mesh))
                triangles += mesh.TriangleCount;
        }

        TriangleCount = triangles;
    }
}
