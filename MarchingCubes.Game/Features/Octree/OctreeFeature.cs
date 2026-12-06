using System.Numerics;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Terrain;
using Raylib_cs;

namespace MarchingCubes.Features.Octree;

public sealed class OctreeFeature : IDisposable
{
    readonly MarchingCubesMesher _mesher = new();
    readonly SurfaceMap _surface = new();
    readonly NodeResidency _residency = new();
    readonly Dictionary<NodeKey, GpuMesh> _meshes = new();
    readonly List<OctreeLeaf> _leaves = new();
    readonly List<NodeKey> _queue = new();
    readonly HashSet<NodeKey> _queued = new();
    readonly HashSet<NodeKey> _live = new();
    readonly List<NodeKey> _drop = new();
    readonly List<(NodeKey Key, float Score)> _order = new();

    DensityVolume? _volume;
    MaterialField? _materials;
    StreamOrigin _stream;
    float _meshedSkirt = float.NaN;

    public OctreeParams Params { get; set; } = OctreeParams.Default;
    public int ActiveLeaves => _leaves.Count;
    public int TriangleCount { get; private set; }
    public int QueuedRemesh => _queue.Count;
    public int LastRemeshBudget { get; private set; }
    public StreamOrigin Stream => _stream;

    public void Load(DensityVolume volume, Vector3 camera, MaterialField? materials = null)
    {
        _volume = volume;
        _materials = materials;
        _stream = WorldStream.OriginFor(camera);
        FocusHills();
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

        _stream = WorldStream.OriginFor(camera);
        FocusHills();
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

    public void Update(Vector3 camera, Vector3? brush = null)
    {
        if (_volume is null)
            return;

        Params = Params.Clamp();
        if (WorldStream.TryRetarget(ref _stream, camera, out _))
        {
            FocusHills();
            _residency.MarkAll();
            _queue.Clear();
            _queued.Clear();
        }

        if (MathF.Abs(_meshedSkirt - Params.SkirtDepth) > 0.001f)
        {
            _meshedSkirt = Params.SkirtDepth;
            _residency.MarkAll();
        }

        Select(camera);
        Prioritize(camera, brush);
        LastRemeshBudget = RemeshBudget.ForQueue(_queue.Count);
        Drain(LastRemeshBudget);
        Recount();
    }

    void Drain(int budget)
    {
        int built = 0;
        while (built < budget && RemeshOne())
            built++;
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
        OctreeSelector.Select(_surface, camera, Params, _leaves, _stream);
        _leaves.Sort((a, b) => LeafDistance(a, camera).CompareTo(LeafDistance(b, camera)));
        byte skirt = Params.SkirtQuantized;
        for (int i = 0; i < _leaves.Count; i++)
        {
            NodeKey key = _leaves[i].Key(skirt);
            bool known = _residency.IsCached(key);
            _residency.Remember(key);
            if (!known || _residency.IsDirty(key))
                Enqueue(key);
        }

        EvictHidden(skirt);
    }

    void FocusHills()
    {
        _volume?.FocusHills(_stream.X, _stream.Z, WorldStream.Window + 1);
    }

    void Prioritize(Vector3 camera, Vector3? brush)
    {
        if (_queue.Count <= 1)
            return;

        _order.Clear();
        for (int i = 0; i < _queue.Count; i++)
        {
            NodeKey key = _queue[i];
            _order.Add((key, RemeshScore(key, camera, brush)));
        }

        _order.Sort(static (a, b) => a.Score.CompareTo(b.Score));
        _queue.Clear();
        for (int i = 0; i < _order.Count; i++)
            _queue.Add(_order[i].Key);
    }

    static float RemeshScore(NodeKey key, Vector3 camera, Vector3? brush)
    {
        if (brush is Vector3 point && Contains(key, point))
            return -1f;

        float dx = Outside(camera.X, key.X, key.X + key.Size);
        float dy = Outside(camera.Y, key.Y, key.Y + key.Size);
        float dz = Outside(camera.Z, key.Z, key.Z + key.Size);
        return dx * dx + dy * dy + dz * dz;
    }

    static bool Contains(NodeKey key, Vector3 point) =>
        point.X >= key.X && point.X < key.X + key.Size
        && point.Y >= key.Y && point.Y < key.Y + key.Size
        && point.Z >= key.Z && point.Z < key.Z + key.Size;

    static float LeafDistance(OctreeLeaf leaf, Vector3 camera)
    {
        float dx = Outside(camera.X, leaf.X, leaf.X + leaf.Size);
        float dy = Outside(camera.Y, leaf.Y, leaf.Y + leaf.Size);
        float dz = Outside(camera.Z, leaf.Z, leaf.Z + leaf.Size);
        return dx * dx + dy * dy + dz * dz;
    }

    void EvictHidden(byte skirt)
    {
        _live.Clear();
        for (int i = 0; i < _leaves.Count; i++)
            _live.Add(_leaves[i].Key(skirt));

        _drop.Clear();
        foreach (NodeKey key in _meshes.Keys)
        {
            if (!_live.Contains(key))
                _drop.Add(key);
        }

        for (int i = 0; i < _drop.Count; i++)
        {
            NodeKey key = _drop[i];
            _meshes[key].Dispose();
            _meshes.Remove(key);
            _residency.Forget(key);
            _queued.Remove(key);
        }

        if (_drop.Count > 0)
            RetainQueued();
    }

    void RetainQueued()
    {
        int write = 0;
        for (int i = 0; i < _queue.Count; i++)
        {
            NodeKey key = _queue[i];
            if (_queued.Contains(key))
                _queue[write++] = key;
        }

        if (write < _queue.Count)
            _queue.RemoveRange(write, _queue.Count - write);
    }

    bool RemeshOne()
    {
        while (_volume is not null && _queue.Count > 0)
        {
            NodeKey key = _queue[0];
            _queue.RemoveAt(0);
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
                continue;

            MeshData data = _mesher.Polygonize(
                _volume,
                leaf.Value.X,
                leaf.Value.Y,
                leaf.Value.Z,
                leaf.Value.Stride,
                Params.SkirtDepth,
                leaf.Value.Skirts,
                _materials);

            if (!_meshes.TryGetValue(key, out GpuMesh? mesh))
            {
                mesh = new GpuMesh();
                _meshes.Add(key, mesh);
            }

            mesh.Upload(data);
            return true;
        }

        return false;
    }

    void Enqueue(NodeKey key)
    {
        if (_queued.Add(key))
            _queue.Add(key);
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
