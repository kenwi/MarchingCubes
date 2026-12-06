namespace MarchingCubes.Features.Terrain;

/// <summary>
/// Collected dig finds persisted with a map and restored with edits.
/// </summary>
public readonly record struct DigCounts(int Gold, int Silver, int Coal, int Clay, int Crystal);
