using MarchingCubes.Features.Terrain;

namespace MarchingCubes.Features.Editing;

/// <summary>
/// Stroke-scoped undo/redo over sparse density chunks. A gradual brush is one
/// entry from press to release; stamps and blasts commit on the spot.
/// </summary>
public sealed class EditHistory
{
    public const int MaxDepth = 32;

    readonly List<Entry> _entries = new();
    int _index;
    bool _open;
    int _beforeGold;
    int _beforeSilver;
    readonly Dictionary<int, short[]?> _before = new();

    public bool CanUndo => _index > 0;
    public bool CanRedo => _index < _entries.Count;
    public int Count => _entries.Count;
    public bool IsRecording => _open;

    public void Clear()
    {
        _entries.Clear();
        _index = 0;
        Cancel();
    }

    public void Begin(DensityVolume volume)
    {
        if (_open)
            return;

        _open = true;
        _beforeGold = volume.GoldCollected;
        _beforeSilver = volume.SilverCollected;
        _before.Clear();
    }

    public void Remember(DensityVolume volume, SampleAabb box) =>
        Remember(volume, box.X0, box.Y0, box.Z0, box.X1, box.Y1, box.Z1);

    public void Remember(DensityVolume volume, int x0, int y0, int z0, int x1, int y1, int z1)
    {
        if (!_open)
            return;

        volume.CaptureOverlapping(x0, y0, z0, x1, y1, z1, _before);
    }

    public void Cancel()
    {
        _open = false;
        _before.Clear();
    }

    public bool Commit(DensityVolume volume)
    {
        if (!_open)
            return false;

        _open = false;
        if (_before.Count == 0)
        {
            _before.Clear();
            return false;
        }

        var after = new Dictionary<int, short[]?>();
        volume.CaptureKeys(_before.Keys, after);
        if (Same(_before, after) && _beforeGold == volume.GoldCollected && _beforeSilver == volume.SilverCollected)
        {
            _before.Clear();
            return false;
        }

        if (_index < _entries.Count)
            _entries.RemoveRange(_index, _entries.Count - _index);

        _entries.Add(new Entry(
            Copy(_before),
            after,
            _beforeGold,
            _beforeSilver,
            volume.GoldCollected,
            volume.SilverCollected));
        _before.Clear();

        if (_entries.Count > MaxDepth)
        {
            int drop = _entries.Count - MaxDepth;
            _entries.RemoveRange(0, drop);
            _index = _entries.Count;
        }
        else
        {
            _index = _entries.Count;
        }

        return true;
    }

    public SampleAabb? Undo(DensityVolume volume)
    {
        if (_open)
            Commit(volume);

        if (!CanUndo)
            return null;

        _index--;
        Entry entry = _entries[_index];
        volume.RestoreChunks(entry.Before, entry.BeforeGold, entry.BeforeSilver);
        return Bounds(entry.Before.Keys, entry.After.Keys);
    }

    public SampleAabb? Redo(DensityVolume volume)
    {
        if (_open)
            Cancel();

        if (!CanRedo)
            return null;

        Entry entry = _entries[_index];
        _index++;
        volume.RestoreChunks(entry.After, entry.AfterGold, entry.AfterSilver);
        return Bounds(entry.Before.Keys, entry.After.Keys);
    }

    static Dictionary<int, short[]?> Copy(Dictionary<int, short[]?> source)
    {
        var copy = new Dictionary<int, short[]?>(source.Count);
        foreach ((int key, short[]? samples) in source)
        {
            if (samples is null)
            {
                copy[key] = null;
                continue;
            }

            var data = new short[samples.Length];
            samples.CopyTo(data);
            copy[key] = data;
        }

        return copy;
    }

    static bool Same(Dictionary<int, short[]?> a, Dictionary<int, short[]?> b)
    {
        if (a.Count != b.Count)
            return false;

        foreach ((int key, short[]? left) in a)
        {
            if (!b.TryGetValue(key, out short[]? right))
                return false;
            if (left is null != right is null)
                return false;
            if (left is null)
                continue;
            if (left.Length != right!.Length)
                return false;
            for (int i = 0; i < left.Length; i++)
            {
                if (left[i] != right[i])
                    return false;
            }
        }

        return true;
    }

    static SampleAabb Bounds(IEnumerable<int> first, IEnumerable<int> second)
    {
        int x0 = DensityVolume.Extent;
        int y0 = DensityVolume.Extent;
        int z0 = DensityVolume.Extent;
        int x1 = 0;
        int y1 = 0;
        int z1 = 0;
        bool any = false;

        void Include(int key)
        {
            DensityVolume.ChunkOrigin(key, out int ox, out int oy, out int oz);
            int hx = ox + DensityVolume.Chunk - 1;
            int hy = oy + DensityVolume.Chunk - 1;
            int hz = oz + DensityVolume.Chunk - 1;
            if (!any)
            {
                x0 = ox;
                y0 = oy;
                z0 = oz;
                x1 = hx;
                y1 = hy;
                z1 = hz;
                any = true;
                return;
            }

            if (ox < x0) x0 = ox;
            if (oy < y0) y0 = oy;
            if (oz < z0) z0 = oz;
            if (hx > x1) x1 = hx;
            if (hy > y1) y1 = hy;
            if (hz > z1) z1 = hz;
        }

        foreach (int key in first)
            Include(key);
        foreach (int key in second)
            Include(key);

        return any ? new SampleAabb(x0, y0, z0, x1, y1, z1) : new SampleAabb(0, 0, 0, 0, 0, 0);
    }

    sealed class Entry(
        Dictionary<int, short[]?> before,
        Dictionary<int, short[]?> after,
        int beforeGold,
        int beforeSilver,
        int afterGold,
        int afterSilver)
    {
        public Dictionary<int, short[]?> Before { get; } = before;
        public Dictionary<int, short[]?> After { get; } = after;
        public int BeforeGold { get; } = beforeGold;
        public int BeforeSilver { get; } = beforeSilver;
        public int AfterGold { get; } = afterGold;
        public int AfterSilver { get; } = afterSilver;
    }
}
