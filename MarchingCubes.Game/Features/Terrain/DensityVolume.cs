using System.Numerics;

namespace MarchingCubes.Features.Terrain;

/// <summary>
/// Scalar field for a large world. Unedited ground is a function of position.
/// A chunk of samples is stored only after a brush or a blast changes it.
/// Indices still run 0 through <see cref="Extent"/> so neighboring chunks share a face.
/// The octree meshes a <see cref="WorldStream.Window"/> tile around the camera.
/// </summary>
public sealed class DensityVolume
{
    public const int Extent = 1024;
    public const int Resolution = Extent + 1;
    public const int Chunk = 16;

    /// <summary>
    /// Density change per voxel near the surface. The stored field keeps a fraction
    /// of that step so a brush stroke can move the surface smoothly.
    /// </summary>
    public const float DensityPerVoxel = 18f;
    const float SampleScale = 32f;
    const int ChunkMask = Chunk - 1;
    const int KeyBits = 10;

    enum FieldKind : byte
    {
        Empty = 0,
        Plane = 1,
        Hills = 2,
    }

    readonly Dictionary<int, short[]> _chunks = new();
    float[]? _hillTile;
    int _hillOriginX;
    int _hillOriginZ;
    int _hillSpan;

    FieldKind _kind = FieldKind.Empty;
    float _plane;
    int _cacheKey = int.MinValue;
    short[]? _cache;

    public int EditedChunkCount => _chunks.Count;
    public int GoldCollected { get; private set; }
    public int SilverCollected { get; private set; }
    public int CoalCollected { get; private set; }
    public int ClayCollected { get; private set; }
    public int CrystalCollected { get; private set; }

    public DigCounts Collected =>
        new(GoldCollected, SilverCollected, CoalCollected, ClayCollected, CrystalCollected);

    public float Get(int x, int y, int z)
    {
        if ((uint)x > Extent || (uint)y > Extent || (uint)z > Extent)
            return -128f;

        if (_chunks.Count == 0)
            return Source(x, y, z);

        int key = Key(x, y, z);
        if (key != _cacheKey)
        {
            _cacheKey = key;
            _chunks.TryGetValue(key, out _cache);
        }

        if (_cache is not null)
            return _cache[Local(x, y, z)] / SampleScale;

        return Source(x, y, z);
    }

    public void Set(int x, int y, int z, float value)
    {
        if ((uint)x > Extent || (uint)y > Extent || (uint)z > Extent)
            return;

        float previous = Get(x, y, z);
        float clamped = Math.Clamp(value, -128f, 127f);
        short stored = (short)MathF.Round(clamped * SampleScale);
        if (!_chunks.TryGetValue(Key(x, y, z), out short[]? chunk))
        {
            if (stored / SampleScale == previous)
                return;

            chunk = Materialize(x, y, z);
        }

        chunk[Local(x, y, z)] = stored;
        if (previous > 0f && stored <= 0)
            Collect(x, y, z);
    }

    public void SeedTerrain()
    {
        _kind = FieldKind.Hills;
        _plane = 0f;
        ClearEdits();
        ClearHillTile();
        FocusHills(0, 0, WorldStream.Window + 1);
    }

    public void FillPlane(float isoY)
    {
        _kind = FieldKind.Plane;
        _plane = isoY;
        ClearEdits();
        ClearHillTile();
    }

    /// <summary>
    /// Cache hill heights for the active stream tile so remesh stays cheap while
    /// the world itself stays larger than the mesh window.
    /// </summary>
    public void FocusHills(int originX, int originZ, int span)
    {
        if (_kind != FieldKind.Hills)
            return;

        originX = Math.Clamp(originX, 0, Extent);
        originZ = Math.Clamp(originZ, 0, Extent);
        span = Math.Clamp(span, 1, Extent + 1);
        if (originX + span - 1 > Extent)
            span = Extent - originX + 1;
        if (originZ + span - 1 > Extent)
            span = Math.Min(span, Extent - originZ + 1);

        if (_hillTile is not null
            && originX == _hillOriginX
            && originZ == _hillOriginZ
            && span == _hillSpan)
            return;

        _hillOriginX = originX;
        _hillOriginZ = originZ;
        _hillSpan = span;
        _hillTile = new float[span * span];
        const float heightFreq = 0.008f;
        const float detailFreq = 0.028f;
        for (int z = 0; z < span; z++)
        {
            for (int x = 0; x < span; x++)
            {
                int wx = originX + x;
                int wz = originZ + z;
                float hills = PerlinNoise.Fbm(wx * heightFreq, wz * heightFreq, 5);
                float detail = PerlinNoise.Fbm(wx * detailFreq, wz * detailFreq, 3);
                _hillTile[x + span * z] = 108f + hills * 46f + detail * 8f;
            }
        }
    }

    /// <summary>
    /// Original ground height for this column. Digging does not move it, so a cut
    /// can show the soil layer under the surface and rock beneath that.
    /// </summary>
    public bool TryGetGroundHeight(int x, int z, out float height)
    {
        if (_kind == FieldKind.Empty || (uint)x > Extent || (uint)z > Extent)
        {
            height = 0f;
            return false;
        }

        height = _kind == FieldKind.Plane ? _plane : HillHeight(x, z);
        return true;
    }

    public bool SeedCrosses(int x, int y, int z, int size)
    {
        if (_kind == FieldKind.Empty)
            return false;

        if (_kind == FieldKind.Plane)
        {
            float top = Quantize((_plane - (y + size)) * DensityPerVoxel);
            float bottom = Quantize((_plane - y) * DensityPerVoxel);
            return top <= 0f && bottom > 0f;
        }

        GroundRange(x, z, size, out float minGround, out float maxGround);
        float lowest = Quantize((minGround - (y + size)) * DensityPerVoxel);
        float highest = Quantize((maxGround - y) * DensityPerVoxel);
        return lowest <= 0f && highest > 0f;
    }

    public bool EditsOverlap(int x, int y, int z, int size)
    {
        foreach (int key in _chunks.Keys)
        {
            int cx = (key & 1023) * Chunk;
            int cy = ((key >> KeyBits) & 1023) * Chunk;
            int cz = ((key >> (KeyBits * 2)) & 1023) * Chunk;
            if (cx <= x + size && cx + ChunkMask >= x
                && cy <= y + size && cy + ChunkMask >= y
                && cz <= z + size && cz + ChunkMask >= z)
                return true;
        }

        return false;
    }

    public void CopyEdits(List<DensityEdit> edits, out byte kind, out float plane, out DigCounts finds)
    {
        kind = (byte)_kind;
        plane = _plane;
        finds = Collected;
        edits.Clear();
        foreach ((int key, short[] samples) in _chunks)
        {
            var copy = new short[samples.Length];
            samples.CopyTo(copy);
            edits.Add(new DensityEdit(
                (key & 1023) * Chunk,
                ((key >> KeyBits) & 1023) * Chunk,
                ((key >> (KeyBits * 2)) & 1023) * Chunk,
                copy));
        }
    }

    public void RestoreEdits(byte kind, float plane, DigCounts finds, IReadOnlyList<DensityEdit> edits)
    {
        _kind = (FieldKind)kind;
        _plane = plane;
        ClearHillTile();
        ClearEdits();
        GoldCollected = finds.Gold;
        SilverCollected = finds.Silver;
        CoalCollected = finds.Coal;
        ClayCollected = finds.Clay;
        CrystalCollected = finds.Crystal;
        foreach (DensityEdit edit in edits)
        {
            if (edit.Samples.Length != Chunk * Chunk * Chunk)
                throw new ArgumentException("Edited chunk has the wrong size.");

            _chunks[Key(edit.X, edit.Y, edit.Z)] = edit.Samples;
        }

        if (_kind == FieldKind.Hills)
            FocusHills(0, 0, WorldStream.Window + 1);
    }

    /// <summary>
    /// Snapshot sparse chunks that overlap the AABB. Keys already in
    /// <paramref name="dest"/> stay as they are so a stroke can grow.
    /// A null samples array means the chunk was still seeded.
    /// </summary>
    public void CaptureOverlapping(int x0, int y0, int z0, int x1, int y1, int z1, Dictionary<int, short[]?> dest)
    {
        if (dest is null)
            throw new ArgumentNullException(nameof(dest));

        ChunkRange(x0, y0, z0, x1, y1, z1, out int cx0, out int cy0, out int cz0, out int cx1, out int cy1, out int cz1);
        for (int cz = cz0; cz <= cz1; cz++)
        {
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    int key = cx | (cy << KeyBits) | (cz << (KeyBits * 2));
                    if (dest.ContainsKey(key))
                        continue;

                    if (_chunks.TryGetValue(key, out short[]? samples))
                    {
                        var copy = new short[samples.Length];
                        samples.CopyTo(copy);
                        dest[key] = copy;
                    }
                    else
                    {
                        dest[key] = null;
                    }
                }
            }
        }
    }

    public void CaptureKeys(IEnumerable<int> keys, Dictionary<int, short[]?> dest)
    {
        if (dest is null)
            throw new ArgumentNullException(nameof(dest));

        foreach (int key in keys)
        {
            if (_chunks.TryGetValue(key, out short[]? samples))
            {
                var copy = new short[samples.Length];
                samples.CopyTo(copy);
                dest[key] = copy;
            }
            else
            {
                dest[key] = null;
            }
        }
    }

    /// <summary>
    /// Write sparse chunk snapshots back and restore ore counters.
    /// </summary>
    public void RestoreChunks(IReadOnlyDictionary<int, short[]?> chunks, int gold, int silver)
    {
        if (chunks is null)
            throw new ArgumentNullException(nameof(chunks));

        foreach ((int key, short[]? samples) in chunks)
        {
            if (samples is null)
            {
                _chunks.Remove(key);
                if (_cacheKey == key)
                {
                    _cache = null;
                    _cacheKey = int.MinValue;
                }
                continue;
            }

            if (samples.Length != Chunk * Chunk * Chunk)
                throw new ArgumentException("Edited chunk has the wrong size.");

            var copy = new short[samples.Length];
            samples.CopyTo(copy);
            _chunks[key] = copy;
            if (_cacheKey == key)
                _cache = copy;
        }

        GoldCollected = gold;
        SilverCollected = silver;
    }

    public static void ChunkOrigin(int key, out int x, out int y, out int z)
    {
        x = (key & 1023) * Chunk;
        y = ((key >> KeyBits) & 1023) * Chunk;
        z = ((key >> (KeyBits * 2)) & 1023) * Chunk;
    }

    static void ChunkRange(
        int x0, int y0, int z0, int x1, int y1, int z1,
        out int cx0, out int cy0, out int cz0, out int cx1, out int cy1, out int cz1)
    {
        int maxChunk = Extent >> 4;
        cx0 = Math.Clamp(Math.Min(x0, x1), 0, Extent) >> 4;
        cy0 = Math.Clamp(Math.Min(y0, y1), 0, Extent) >> 4;
        cz0 = Math.Clamp(Math.Min(z0, z1), 0, Extent) >> 4;
        cx1 = Math.Clamp(Math.Max(x0, x1), 0, Extent) >> 4;
        cy1 = Math.Clamp(Math.Max(y0, y1), 0, Extent) >> 4;
        cz1 = Math.Clamp(Math.Max(z0, z1), 0, Extent) >> 4;
        if (cx1 > maxChunk) cx1 = maxChunk;
        if (cy1 > maxChunk) cy1 = maxChunk;
        if (cz1 > maxChunk) cz1 = maxChunk;
    }

    public float Sample(float x, float y, float z)
    {
        if (x < 0f || y < 0f || z < 0f || x > Extent || y > Extent || z > Extent)
            return -128f;

        int x0 = (int)MathF.Floor(x);
        int y0 = (int)MathF.Floor(y);
        int z0 = (int)MathF.Floor(z);
        int x1 = Math.Min(x0 + 1, Extent);
        int y1 = Math.Min(y0 + 1, Extent);
        int z1 = Math.Min(z0 + 1, Extent);
        float tx = x - x0;
        float ty = y - y0;
        float tz = z - z0;

        float c000 = Get(x0, y0, z0);
        float c100 = Get(x1, y0, z0);
        float c010 = Get(x0, y1, z0);
        float c110 = Get(x1, y1, z0);
        float c001 = Get(x0, y0, z1);
        float c101 = Get(x1, y0, z1);
        float c011 = Get(x0, y1, z1);
        float c111 = Get(x1, y1, z1);

        float c00 = c000 + (c100 - c000) * tx;
        float c10 = c010 + (c110 - c010) * tx;
        float c01 = c001 + (c101 - c001) * tx;
        float c11 = c011 + (c111 - c011) * tx;
        float c0 = c00 + (c10 - c00) * ty;
        float c1 = c01 + (c11 - c01) * ty;
        return c0 + (c1 - c0) * tz;
    }

    public Vector3 Gradient(Vector3 p)
    {
        const float step = 0.5f;
        float dx = Sample(p.X + step, p.Y, p.Z) - Sample(p.X - step, p.Y, p.Z);
        float dy = Sample(p.X, p.Y + step, p.Z) - Sample(p.X, p.Y - step, p.Z);
        float dz = Sample(p.X, p.Y, p.Z + step) - Sample(p.X, p.Y, p.Z - step);
        var g = new Vector3(dx, dy, dz);
        if (g.LengthSquared() < 1e-6f)
            return Vector3.UnitY;
        return Vector3.Normalize(g);
    }

    void ClearEdits()
    {
        _chunks.Clear();
        _cache = null;
        _cacheKey = int.MinValue;
        GoldCollected = 0;
        SilverCollected = 0;
        CoalCollected = 0;
        ClayCollected = 0;
        CrystalCollected = 0;
    }

    short[] Materialize(int x, int y, int z)
    {
        int ox = x & ~ChunkMask;
        int oy = y & ~ChunkMask;
        int oz = z & ~ChunkMask;
        var samples = new short[Chunk * Chunk * Chunk];
        int i = 0;
        for (int lz = 0; lz < Chunk; lz++)
        {
            for (int ly = 0; ly < Chunk; ly++)
            {
                for (int lx = 0; lx < Chunk; lx++)
                    samples[i++] = (short)MathF.Round(Source(ox + lx, oy + ly, oz + lz) * SampleScale);
            }
        }

        int key = Key(ox, oy, oz);
        _chunks[key] = samples;
        _cacheKey = key;
        _cache = samples;
        return samples;
    }

    float Source(int x, int y, int z)
    {
        if (_kind == FieldKind.Empty)
            return 0f;

        float ground = _kind == FieldKind.Plane ? _plane : HillHeight(x, z);
        return Quantize((ground - y) * DensityPerVoxel);
    }

    void GroundRange(int x, int z, int size, out float minGround, out float maxGround)
    {
        if (size <= 32)
        {
            minGround = float.MaxValue;
            maxGround = float.MinValue;
            for (int zz = z; zz <= z + size; zz++)
            {
                for (int xx = x; xx <= x + size; xx++)
                {
                    float height = HillHeight(xx, zz);
                    if (height < minGround) minGround = height;
                    if (height > maxGround) maxGround = height;
                }
            }

            return;
        }

        int step = 8;
        minGround = float.MaxValue;
        maxGround = float.MinValue;
        for (int zz = z; zz <= z + size; zz += step)
        {
            for (int xx = x; xx <= x + size; xx += step)
            {
                float height = HillHeight(xx, zz);
                if (height < minGround) minGround = height;
                if (height > maxGround) maxGround = height;
            }
        }

        float corner = HillHeight(x + size, z + size);
        if (corner < minGround) minGround = corner;
        if (corner > maxGround) maxGround = corner;
        minGround -= 8f;
        maxGround += 8f;
    }

    void ClearHillTile()
    {
        _hillTile = null;
        _hillOriginX = 0;
        _hillOriginZ = 0;
        _hillSpan = 0;
    }

    float HillHeight(int x, int z)
    {
        x = Math.Clamp(x, 0, Extent);
        z = Math.Clamp(z, 0, Extent);
        if (_hillTile is not null
            && x >= _hillOriginX && x < _hillOriginX + _hillSpan
            && z >= _hillOriginZ && z < _hillOriginZ + _hillSpan)
            return _hillTile[(x - _hillOriginX) + _hillSpan * (z - _hillOriginZ)];

        return EvaluateHill(x, z);
    }

    static float EvaluateHill(int x, int z)
    {
        const float heightFreq = 0.008f;
        const float detailFreq = 0.028f;
        float hills = PerlinNoise.Fbm(x * heightFreq, z * heightFreq, 5);
        float detail = PerlinNoise.Fbm(x * detailFreq, z * detailFreq, 3);
        return 108f + hills * 46f + detail * 8f;
    }

    static float Quantize(float value)
    {
        float clamped = Math.Clamp(value, -128f, 127f);
        return (short)MathF.Round(clamped * SampleScale) / SampleScale;
    }

    void Collect(int x, int y, int z)
    {
        switch (OreField.At(this, x, y, z))
        {
            case OreKind.Gold:
                GoldCollected++;
                break;
            case OreKind.Silver:
                SilverCollected++;
                break;
            case OreKind.Coal:
                CoalCollected++;
                break;
            case OreKind.Clay:
                ClayCollected++;
                break;
            case OreKind.Crystal:
                CrystalCollected++;
                break;
        }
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

public readonly struct DensityEdit(int x, int y, int z, short[] samples)
{
    public int X { get; } = x;
    public int Y { get; } = y;
    public int Z { get; } = z;
    public short[] Samples { get; } = samples;
}
