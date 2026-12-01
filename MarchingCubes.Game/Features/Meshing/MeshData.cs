namespace MarchingCubes.Features.Meshing;

public sealed class MeshData
{
    public float[] Positions { get; }
    public float[] Normals { get; }
    public byte[] Colors { get; }
    public ushort[] Indices { get; }
    public int VertexCount { get; }
    public int IndexCount { get; }

    public MeshData(float[] positions, float[] normals, byte[] colors, ushort[] indices, int vertexCount, int indexCount)
    {
        Positions = positions;
        Normals = normals;
        Colors = colors;
        Indices = indices;
        VertexCount = vertexCount;
        IndexCount = indexCount;
    }

    public static MeshData Empty { get; } = new([], [], [], [], 0, 0);
}
