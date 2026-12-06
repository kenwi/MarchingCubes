using MarchingCubes.Features.Terrain;

namespace MarchingCubes.Features.Map;

/// <summary>
/// One map file. Save writes the seed and the edited chunks, and Load reads
/// that same file back. Unedited ground is rebuilt from the seed.
/// </summary>
public static class MapFile
{
    public const int Version = 3;
    public const string FileName = "map.mcubes";

    static readonly byte[] Magic = [(byte)'M', (byte)'C', (byte)'U', (byte)'B'];

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, FileName);

    public static bool Save(DensityVolume volume, string? path = null)
    {
        path ??= DefaultPath;
        var edits = new List<DensityEdit>();
        volume.CopyEdits(edits, out byte kind, out float plane, out DigCounts finds);

        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write(Magic.AsSpan());
        writer.Write(Version);
        writer.Write(DensityVolume.Extent);
        writer.Write(kind);
        writer.Write(plane);
        writer.Write(finds.Gold);
        writer.Write(finds.Silver);
        writer.Write(finds.Coal);
        writer.Write(finds.Clay);
        writer.Write(finds.Crystal);
        writer.Write(edits.Count);
        foreach (DensityEdit edit in edits)
        {
            writer.Write(edit.X);
            writer.Write(edit.Y);
            writer.Write(edit.Z);
            for (int i = 0; i < edit.Samples.Length; i++)
                writer.Write(edit.Samples[i]);
        }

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
        catch (Exception ex) when (ex is EndOfStreamException or IOException or ArgumentException)
        {
            return false;
        }
    }

    static bool Read(DensityVolume volume, string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        byte[] magic = reader.ReadBytes(Magic.Length);
        if (magic.Length != Magic.Length || !magic.AsSpan().SequenceEqual(Magic))
            return false;

        int version = reader.ReadInt32();
        if (reader.ReadInt32() != DensityVolume.Extent)
            return false;
        if (version is not (2 or 3))
            return false;

        byte kind = reader.ReadByte();
        float plane = reader.ReadSingle();
        int gold = reader.ReadInt32();
        int silver = reader.ReadInt32();
        int coal = 0;
        int clay = 0;
        int crystal = 0;
        if (version >= 3)
        {
            coal = reader.ReadInt32();
            clay = reader.ReadInt32();
            crystal = reader.ReadInt32();
        }

        int count = reader.ReadInt32();
        if (count < 0)
            return false;

        int samples = DensityVolume.Chunk * DensityVolume.Chunk * DensityVolume.Chunk;
        var edits = new List<DensityEdit>(count);
        for (int i = 0; i < count; i++)
        {
            int x = reader.ReadInt32();
            int y = reader.ReadInt32();
            int z = reader.ReadInt32();
            var buffer = new short[samples];
            for (int s = 0; s < buffer.Length; s++)
                buffer[s] = reader.ReadInt16();
            edits.Add(new DensityEdit(x, y, z, buffer));
        }

        volume.RestoreEdits(kind, plane, new DigCounts(gold, silver, coal, clay, crystal), edits);
        return true;
    }
}
