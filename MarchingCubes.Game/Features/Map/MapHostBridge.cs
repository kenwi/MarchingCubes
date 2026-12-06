namespace MarchingCubes.Features.Map;

/// <summary>
/// The web host installs browser-safe storage here before the game runs.
/// Desktop leaves this empty and uses <see cref="DiskMapStorage"/>.
/// </summary>
public static class MapHostBridge
{
    public static IMapStorage? BrowserStorage { get; private set; }

    public static void InstallBrowserStorage(IMapStorage storage)
    {
        ArgumentNullException.ThrowIfNull(storage);
        BrowserStorage = storage;
    }

    public static void ClearBrowserStorage() => BrowserStorage = null;
}
