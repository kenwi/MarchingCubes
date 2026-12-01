using MarchingCubes.Features.Meshing;

namespace MarchingCubes.Features.Octree;

public enum MeshDebugView
{
    Solid = 0,
    Wireframe = 1,
    Overlay = 2,
}

public readonly record struct OctreeParams(
    bool Enabled,
    int MaxDepth,
    float LodFactor,
    float SkirtDepth,
    MeshDebugView DebugView)
{
    public const int MaxAllowedDepth = 4;

    public static OctreeParams Default => new(
        Enabled: true,
        MaxDepth: 4,
        LodFactor: 1.5f,
        SkirtDepth: 0.45f,
        DebugView: MeshDebugView.Solid);

    public OctreeParams Clamp() => this with
    {
        MaxDepth = Math.Clamp(MaxDepth, 0, MaxAllowedDepth),
        LodFactor = Math.Clamp(LodFactor, 0.4f, 8f),
        SkirtDepth = Math.Clamp(SkirtDepth, 0f, 2f),
    };

    public byte SkirtQuantized => (byte)Math.Clamp((int)MathF.Round(SkirtDepth * 100f), 0, 255);
}
