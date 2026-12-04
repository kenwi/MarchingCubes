using System.Runtime.InteropServices;
using MarchingCubes.Features.Terrain;

namespace MarchingCubes.Features.Map;

/// <summary>
/// One map file. Save writes the edited density and the original ground, and
/// Load reads that same file back. There is no picker.
/// </summary>
public static class MapFile
{
    public const int Version = 1;
    public const string FileName = "map.mcubes";

    static readonly byte[] Magic = [(byte)'M', (byte)'C', (byte)'U', (byte)'B'];

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, FileName);

    public static bool Save(DensityVolume volume, string? path = null)
    {
        path ??= DefaultPath;
        int samples = DensityVolume.Resolution * DensityVolume.Resolution * DensityVolume.Resolution;
        int columns = DensityVolume.Resolution * DensityVolume.Resolution;
        var sampleBuffer = new short[samples];
        var groundBuffer = new float[columns];
        volume.CopyState(sampleBuffer, groundBuffer, out bool hasGround, out int gold, out int silver);

        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write(Magic.AsSpan());
        writer.Write(Version);
        writer.Write(DensityVolume.Extent);
        writer.Write(gold);
        writer.Write(silver);
        writer.Write(hasGround);
        writer.Write(MemoryMarshal.AsBytes(groundBuffer.AsSpan()));
        writer.Write(MemoryMarshal.AsBytes(sampleBuffer.AsSpan()));
        return true;
    }

    public static bool TryLoad(DensityVolume volume, string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path))
            return false;

        try
        {
            return Read(volume, path);
        }
        catch (Exception ex) when (ex is EndOfStreamException or IOException)
        {
            return false;
        }
    }

    static bool Read(DensityVolume volume, string path)
    {
        int samples = DensityVolume.Resolution * DensityVolume.Resolution * DensityVolume.Resolution;
        int columns = DensityVolume.Resolution * DensityVolume.Resolution;
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        byte[] magic = reader.ReadBytes(Magic.Length);
        if (magic.Length != Magic.Length || !magic.AsSpan().SequenceEqual(Magic))
            return false;
        if (reader.ReadInt32() != Version || reader.ReadInt32() != DensityVolume.Extent)
            return false;

        int gold = reader.ReadInt32();
        int silver = reader.ReadInt32();
        bool hasGround = reader.ReadBoolean();
        var groundBuffer = new float[columns];
        if (!ReadBlock(reader, MemoryMarshal.AsBytes(groundBuffer.AsSpan())))
            return false;
        var sampleBuffer = new short[samples];
        if (!ReadBlock(reader, MemoryMarshal.AsBytes(sampleBuffer.AsSpan())))
            return false;

        volume.Restore(sampleBuffer, groundBuffer, hasGround, gold, silver);
        return true;
    }

    static bool ReadBlock(BinaryReader reader, Span<byte> destination)
    {
        int read = 0;
        while (read < destination.Length)
        {
            int count = reader.Read(destination[read..]);
            if (count == 0)
                return false;
            read += count;
        }

        return true;
    }
}
