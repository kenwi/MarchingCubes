namespace MarchingCubes.Features.Meshing;

public sealed class MeshData
{
    public float[] Positions { get; }
    public float[] Normals { get; }
    public byte[] Colors { get; }
    public ushort[] Indices { get; }
    public int VertexCount { get; }
    public int IndexCount { get; }

    public float[]? Texcoords { get; }
    public float[]? Texcoords2 { get; }

    public MeshData(float[] positions, float[] normals, byte[] colors, ushort[] indices, int vertexCount, int indexCount, float[]? texcoords = null, float[]? texcoords2 = null)
    {
        Positions = positions;
        Normals = normals;
        Colors = colors;
        Indices = indices;
        VertexCount = vertexCount;
        IndexCount = indexCount;
        Texcoords = texcoords;
        Texcoords2 = texcoords2;
    }

    public static MeshData Empty { get; } = new([], [], [], [], 0, 0);
}
