namespace MarchingCubes.Features.Map;

/// <summary>
/// Slot files under a maps folder. Slot 1 also falls back to the legacy
/// single-file name beside the folder when loading.
/// </summary>
public sealed class DiskMapStorage : IMapStorage
{
    readonly string _directory;

    public DiskMapStorage(string? directory = null)
    {
        _directory = directory ?? Path.Combine(AppContext.BaseDirectory, "maps");
    }

    public string DirectoryPath => _directory;

    public bool TrySave(int slot, ReadOnlySpan<byte> bytes, out string error)
    {
        error = "";
        if (!MapSlots.IsValid(slot))
        {
            error = "Bad slot";
            return false;
        }

        try
        {
            Directory.CreateDirectory(_directory);
            string path = Path.Combine(_directory, MapSlots.FileName(slot));
            File.WriteAllBytes(path, bytes.ToArray());
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = ex.Message;
            return false;
        }
    }

    public bool TryLoad(int slot, out byte[] bytes, out string error)
    {
        bytes = [];
        error = "";
        if (!MapSlots.IsValid(slot))
        {
            error = "Bad slot";
            return false;
        }

        try
        {
            string path = Path.Combine(_directory, MapSlots.FileName(slot));
            if (!File.Exists(path) && slot == 0)
            {
                string legacy = Path.Combine(AppContext.BaseDirectory, MapFile.FileName);
                if (File.Exists(legacy))
                    path = legacy;
            }

            if (!File.Exists(path))
            {
                error = "No map";
                return false;
            }

            bytes = File.ReadAllBytes(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = ex.Message;
            return false;
        }
    }

    public bool Exists(int slot)
    {
        if (!MapSlots.IsValid(slot))
            return false;

        if (File.Exists(Path.Combine(_directory, MapSlots.FileName(slot))))
            return true;

        return slot == 0 && File.Exists(Path.Combine(AppContext.BaseDirectory, MapFile.FileName));
    }
}
