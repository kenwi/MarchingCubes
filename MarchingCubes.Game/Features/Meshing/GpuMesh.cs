using Raylib_cs;

namespace MarchingCubes.Features.Meshing;

public sealed class GpuMesh : IDisposable
{
    Mesh _mesh;
    bool _uploaded;

    public int TriangleCount { get; private set; }
    public bool IsUploaded => _uploaded;

    public unsafe void Upload(MeshData data)
    {
        Dispose();
        if (data.VertexCount == 0 || data.IndexCount < 3)
            return;

        var mesh = new Mesh(data.VertexCount, data.IndexCount / 3);
        mesh.AllocVertices();
        mesh.AllocNormals();
        mesh.AllocColors();
        mesh.AllocIndices();

        data.Positions.CopyTo(mesh.VerticesAs<float>());
        data.Normals.CopyTo(mesh.NormalsAs<float>());
        data.Colors.CopyTo(mesh.ColorsAs<byte>());
        data.Indices.CopyTo(mesh.IndicesAs<ushort>());

        Raylib.UploadMesh(ref mesh, false);
        _mesh = mesh;
        TriangleCount = mesh.TriangleCount;
        _uploaded = true;
    }

    public void Draw(Material material)
    {
        if (_uploaded)
            Raylib.DrawMesh(_mesh, material, System.Numerics.Matrix4x4.Identity);
    }

    public void Dispose()
    {
        if (!_uploaded)
            return;
        Raylib.UnloadMesh(_mesh);
        _mesh = default;
        _uploaded = false;
        TriangleCount = 0;
    }
}
