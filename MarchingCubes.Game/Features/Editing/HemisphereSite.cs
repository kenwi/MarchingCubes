using System.Numerics;

namespace MarchingCubes.Features.Editing;

/// <summary>
/// A dome planted on a surface. <see cref="Axis"/> points out of the solid,
/// and the kept half is the side facing into the surface.
/// </summary>
public readonly record struct HemisphereSite(Vector3 Center, Vector3 Axis, float Radius)
{
    public bool Contains(Vector3 point)
    {
        Vector3 axis = Axis;
        float lengthSq = axis.LengthSquared();
        if (lengthSq < 1e-8f)
            axis = Vector3.UnitY;
        else
            axis /= MathF.Sqrt(lengthSq);

        Vector3 delta = point - Center;
        if (Vector3.Dot(delta, axis) > 0f)
            return false;
        return delta.LengthSquared() <= Radius * Radius;
    }
}
