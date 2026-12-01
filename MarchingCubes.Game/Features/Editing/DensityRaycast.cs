using System.Numerics;
using MarchingCubes.Features.Terrain;

namespace MarchingCubes.Features.Editing;

public static class DensityRaycast
{
    public static bool TryHit(
        DensityVolume volume,
        Vector3 origin,
        Vector3 direction,
        float maxDistance,
        out Vector3 point,
        out Vector3 normal)
    {
        point = default;
        normal = Vector3.UnitY;
        if (direction.LengthSquared() < 1e-8f)
            return false;

        direction = Vector3.Normalize(direction);
        const float step = 0.35f;
        float previousT = 0f;
        float previous = volume.Sample(origin.X, origin.Y, origin.Z);
        bool previousSolid = previous > 0f;

        for (float t = step; t <= maxDistance; t += step)
        {
            Vector3 p = origin + direction * t;
            float density = volume.Sample(p.X, p.Y, p.Z);
            bool solid = density > 0f;
            if (solid != previousSolid)
            {
                float lo = previousT;
                float hi = t;
                for (int i = 0; i < 8; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    Vector3 m = origin + direction * mid;
                    bool midSolid = volume.Sample(m.X, m.Y, m.Z) > 0f;
                    if (midSolid == previousSolid)
                        lo = mid;
                    else
                        hi = mid;
                }

                point = origin + direction * hi;
                Vector3 gradient = volume.Gradient(point);
                normal = -gradient;
                return true;
            }

            previousT = t;
            previousSolid = solid;
        }

        return false;
    }
}
