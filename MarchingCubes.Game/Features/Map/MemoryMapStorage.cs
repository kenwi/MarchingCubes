namespace MarchingCubes.Features.Map;

/// <summary>
/// In-memory slots for tests. Can be configured to fail saves.
/// </summary>
public sealed class MemoryMapStorage : IMapStorage
{
    readonly byte[]?[] _slots = new byte[MapSlots.Count][];
    public bool FailNextSave { get; set; }
    public string FailMessage { get; set; } = "Storage full";

    public bool TrySave(int slot, ReadOnlySpan<byte> bytes, out string error)
    {
        error = "";
        if (!MapSlots.IsValid(slot))
        {
            error = "Bad slot";
            return false;
        }

        if (FailNextSave)
        {
            FailNextSave = false;
            error = FailMessage;
            return false;
        }

        _slots[slot] = bytes.ToArray();
        return true;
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

        byte[]? data = _slots[slot];
        if (data is null)
        {
            error = "No map";
            return false;
        }

        bytes = data;
        return true;
    }

    public bool Exists(int slot) => MapSlots.IsValid(slot) && _slots[slot] is not null;
}
