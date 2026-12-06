using System.Numerics;

namespace MarchingCubes.Features.Terrain;

/// <summary>
/// Sparse painted surface materials. Unpainted samples stay
/// <see cref="SurfaceMaterial.None"/> and the mesher falls back to height.
/// Stored separately from density so sculpting does not rewrite authoring.
/// </summary>
public sealed class MaterialField
{
    public const int Chunk = DensityVolume.Chunk;
    const int ChunkMask = Chunk - 1;
    const int KeyBits = 10;
    const int SamplesPerChunk = Chunk * Chunk * Chunk;

    readonly Dictionary<int, byte[]> _chunks = new();
    int _cacheKey = int.MinValue;
    byte[]? _cache;

    public int EditedChunkCount => _chunks.Count;

    public SurfaceMaterial Get(int x, int y, int z)
    {
        if ((uint)x > DensityVolume.Extent || (uint)y > DensityVolume.Extent || (uint)z > DensityVolume.Extent)
            return SurfaceMaterial.None;

        if (_chunks.Count == 0)
            return SurfaceMaterial.None;

        int key = Key(x, y, z);
        if (key != _cacheKey)
        {
            _cacheKey = key;
            _chunks.TryGetValue(key, out _cache);
        }

        return _cache is null ? SurfaceMaterial.None : (SurfaceMaterial)_cache[Local(x, y, z)];
    }

    public SurfaceMaterial Sample(Vector3 position)
    {
        int x = Math.Clamp((int)MathF.Floor(position.X + 0.5f), 0, DensityVolume.Extent);
        int y = Math.Clamp((int)MathF.Floor(position.Y + 0.5f), 0, DensityVolume.Extent);
        int z = Math.Clamp((int)MathF.Floor(position.Z + 0.5f), 0, DensityVolume.Extent);
        return Get(x, y, z);
    }

    public void Set(int x, int y, int z, SurfaceMaterial material)
    {
        if ((uint)x > DensityVolume.Extent || (uint)y > DensityVolume.Extent || (uint)z > DensityVolume.Extent)
            return;

        SurfaceMaterial previous = Get(x, y, z);
        if (previous == material)
            return;

        if (!_chunks.TryGetValue(Key(x, y, z), out byte[]? chunk))
        {
            if (material == SurfaceMaterial.None)
                return;

            chunk = Materialize(x, y, z);
        }

        chunk[Local(x, y, z)] = (byte)material;
    }

    public void Clear()
    {
        _chunks.Clear();
        _cache = null;
        _cacheKey = int.MinValue;
    }

    public void CopyEdits(List<MaterialEdit> edits)
    {
        edits.Clear();
        foreach ((int key, byte[] samples) in _chunks)
        {
            var copy = new byte[samples.Length];
            samples.CopyTo(copy);
            edits.Add(new MaterialEdit(
                (key & 1023) * Chunk,
                ((key >> KeyBits) & 1023) * Chunk,
                ((key >> (KeyBits * 2)) & 1023) * Chunk,
                copy));
        }
    }

    public void RestoreEdits(IReadOnlyList<MaterialEdit> edits)
    {
        Clear();
        foreach (MaterialEdit edit in edits)
        {
            if (edit.Samples.Length != SamplesPerChunk)
                throw new ArgumentException("Painted chunk has the wrong size.");

            _chunks[Key(edit.X, edit.Y, edit.Z)] = edit.Samples;
        }
    }

    byte[] Materialize(int x, int y, int z)
    {
        int ox = x & ~ChunkMask;
        int oy = y & ~ChunkMask;
        int oz = z & ~ChunkMask;
        var samples = new byte[SamplesPerChunk];
        int key = Key(ox, oy, oz);
        _chunks[key] = samples;
        _cacheKey = key;
        _cache = samples;
        return samples;
    }

    static int Key(int x, int y, int z) =>
        (x >> 4) | ((y >> 4) << KeyBits) | ((z >> 4) << (KeyBits * 2));

    static int Local(int x, int y, int z)
    {
        int lx = x & ChunkMask;
        int ly = y & ChunkMask;
        int lz = z & ChunkMask;
        return lx + Chunk * (ly + Chunk * lz);
    }
}

public readonly struct MaterialEdit(int x, int y, int z, byte[] samples)
{
    public int X { get; } = x;
    public int Y { get; } = y;
    public int Z { get; } = z;
    public byte[] Samples { get; } = samples;
}
