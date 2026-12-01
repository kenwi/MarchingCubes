using MarchingCubes.Features.Meshing;

namespace MarchingCubes.Features.Octree;

public readonly record struct NodeKey(int X, int Y, int Z, int Size, byte Skirts, byte SkirtQuantized);

public readonly record struct OctreeLeaf(int X, int Y, int Z, int Size, int Stride, SkirtMask Skirts)
{
    public NodeKey Key(byte skirtQuantized) => new(X, Y, Z, Size, (byte)Skirts, skirtQuantized);
}
