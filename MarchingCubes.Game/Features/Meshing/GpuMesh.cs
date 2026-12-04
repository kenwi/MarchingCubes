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
        if (data.Texcoords is { Length: > 0 })
            mesh.AllocTexCoords();
        if (data.Texcoords2 is { Length: > 0 })
            mesh.AllocTexCoords2();

        data.Positions.CopyTo(mesh.VerticesAs<float>());
        data.Normals.CopyTo(mesh.NormalsAs<float>());
        data.Colors.CopyTo(mesh.ColorsAs<byte>());
        data.Indices.CopyTo(mesh.IndicesAs<ushort>());
        if (data.Texcoords is { Length: > 0 })
            data.Texcoords.CopyTo(mesh.TexCoordsAs<float>());
        if (data.Texcoords2 is { Length: > 0 })
            data.Texcoords2.CopyTo(mesh.TexCoords2As<float>());

        Raylib.UploadMesh(ref mesh, false);
        _mesh = mesh;
        TriangleCount = mesh.TriangleCount;
        _uploaded = true;
    }

    public void Draw(Material material) => Draw(material, System.Numerics.Matrix4x4.Identity);

    public void Draw(Material material, System.Numerics.Matrix4x4 transform)
    {
        if (_uploaded)
            Raylib.DrawMesh(_mesh, material, transform);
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
