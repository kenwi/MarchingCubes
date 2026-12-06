namespace MarchingCubes.Features.Map;

/// <summary>
/// Fixed save slots shared by desktop files and browser host storage.
/// </summary>
public static class MapSlots
{
    public const int Count = 3;

    public static bool IsValid(int slot) => (uint)slot < Count;

    public static string Label(int slot) => $"Slot {slot + 1}";

    public static string FileName(int slot)
    {
        if (!IsValid(slot))
            throw new ArgumentOutOfRangeException(nameof(slot));
        return $"map-slot-{slot + 1}.mcubes";
    }
}
