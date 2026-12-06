namespace MarchingCubes.Features.Map;

/// <summary>
/// Durable bytes for a map slot. Desktop uses files; the web host installs
/// browser storage (download / upload or local host storage).
/// </summary>
public interface IMapStorage
{
    bool TrySave(int slot, ReadOnlySpan<byte> bytes, out string error);

    bool TryLoad(int slot, out byte[] bytes, out string error);

    bool Exists(int slot);
}
