namespace MarchingCubes.Features.Octree;

/// <summary>
/// Tracks which node meshes have been built and which must be rebuilt after an edit.
/// Pure bookkeeping so tests can cover dirty propagation without a GPU.
/// </summary>
public sealed class NodeResidency
{
    readonly HashSet<NodeKey> _cached = new();
    readonly HashSet<NodeKey> _dirty = new();

    public int CachedCount => _cached.Count;
    public int DirtyCount => _dirty.Count;

    public void Remember(NodeKey key) => _cached.Add(key);

    public bool IsCached(NodeKey key) => _cached.Contains(key);

    public bool IsDirty(NodeKey key) => _dirty.Contains(key);

    public void MarkAll()
    {
        foreach (NodeKey key in _cached)
            _dirty.Add(key);
    }

    public void MarkRegion(int x0, int y0, int z0, int x1, int y1, int z1)
    {
        foreach (NodeKey key in _cached)
        {
            if (Overlaps(key, x0, y0, z0, x1, y1, z1))
                _dirty.Add(key);
        }
    }

    public bool Consume(NodeKey key) => _dirty.Remove(key);

    public void Forget(NodeKey key)
    {
        _cached.Remove(key);
        _dirty.Remove(key);
    }

    public static bool Overlaps(NodeKey key, int x0, int y0, int z0, int x1, int y1, int z1) =>
        key.X <= x1 && key.X + key.Size >= x0
        && key.Y <= y1 && key.Y + key.Size >= y0
        && key.Z <= z1 && key.Z + key.Size >= z0;
}
