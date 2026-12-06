namespace MarchingCubes.Features.Map;

/// <summary>
/// Optional web upload / download hooks. The browser host installs these; desktop leaves them null.
/// </summary>
public static class MapBrowserUpload
{
    public static Action? Begin { get; private set; }
    public static TryTakeUploadHandler? TryTake { get; private set; }
    public static DownloadHandler? Download { get; private set; }

    public delegate bool TryTakeUploadHandler(out byte[] bytes, out string error);
    public delegate void DownloadHandler(string fileName, ReadOnlySpan<byte> bytes);

    public static void Install(Action begin, TryTakeUploadHandler tryTake, DownloadHandler download)
    {
        Begin = begin ?? throw new ArgumentNullException(nameof(begin));
        TryTake = tryTake ?? throw new ArgumentNullException(nameof(tryTake));
        Download = download ?? throw new ArgumentNullException(nameof(download));
    }

    public static void Clear()
    {
        Begin = null;
        TryTake = null;
        Download = null;
    }
}
