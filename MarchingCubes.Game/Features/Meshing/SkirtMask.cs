namespace MarchingCubes.Features.Meshing;

[Flags]
public enum SkirtMask : byte
{
    None = 0,
    NegX = 1,
    PosX = 2,
    NegY = 4,
    PosY = 8,
    NegZ = 16,
    PosZ = 32,
}
