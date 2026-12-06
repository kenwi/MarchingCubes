namespace MarchingCubes.Features.Octree;

/// <summary>
/// How many dirty leaves may remesh in one Update. Profiled fixed-leaf polygonize
/// is about 2 ms, so the base of 4 stays under a frame while a deep queue can
/// climb toward Max without spending a whole hitch on catch-up.
/// </summary>
public static class RemeshBudget
{
    public const int Base = 4;
    public const int Max = 12;

    public static int ForQueue(int queued) =>
        Math.Clamp(Base + queued / 4, Base, Max);
}
