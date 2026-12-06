using MarchingCubes.Features.Terrain;

namespace MarchingCubes.Features.Map;

/// <summary>
/// Saves and loads density plus paint through a slot-backed <see cref="IMapStorage"/>.
/// </summary>
public sealed class MapStore
{
    readonly IMapStorage _storage;

    public MapStore(IMapStorage storage)
    {
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
    }

    public IMapStorage Storage => _storage;

    public static MapStore Create(bool browser)
    {
        if (browser)
        {
            IMapStorage? host = MapHostBridge.BrowserStorage;
            if (host is null)
                throw new InvalidOperationException("Browser map storage was not installed.");
            return new MapStore(host);
        }

        return new MapStore(new DiskMapStorage());
    }

    public bool TrySave(DensityVolume volume, MaterialField materials, int slot, out string error)
    {
        error = "";
        if (!MapSlots.IsValid(slot))
        {
            error = "Bad slot";
            return false;
        }

        try
        {
            byte[] bytes = MapFile.ToBytes(volume, materials);
            return _storage.TrySave(slot, bytes, out error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = ex.Message;
            return false;
        }
    }

    public bool TryLoad(DensityVolume volume, MaterialField materials, int slot, out string error)
    {
        error = "";
        if (!MapSlots.IsValid(slot))
        {
            error = "Bad slot";
            return false;
        }

        if (!_storage.TryLoad(slot, out byte[] bytes, out error))
            return false;

        if (!MapFile.TryLoad(volume, materials, bytes))
        {
            error = "Broken map";
            return false;
        }

        error = "";
        return true;
    }

    public bool Exists(int slot) => _storage.Exists(slot);
}
