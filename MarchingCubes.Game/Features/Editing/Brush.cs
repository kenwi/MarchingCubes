using System.Numerics;
using MarchingCubes.Features.Terrain;

namespace MarchingCubes.Features.Editing;

public static class Brush
{
    public static SampleAabb Apply(
        DensityVolume volume,
        SculptTool tool,
        Vector3 center,
        float radius,
        float strength,
        float falloff,
        float deltaTime,
        Vector3 planePoint,
        Vector3 planeNormal)
    {
        float dt = Math.Clamp(deltaTime, 0f, 0.05f);
        int x0 = Math.Clamp((int)MathF.Floor(center.X - radius), 0, DensityVolume.Extent);
        int y0 = Math.Clamp((int)MathF.Floor(center.Y - radius), 0, DensityVolume.Extent);
        int z0 = Math.Clamp((int)MathF.Floor(center.Z - radius), 0, DensityVolume.Extent);
        int x1 = Math.Clamp((int)MathF.Ceiling(center.X + radius), 0, DensityVolume.Extent);
        int y1 = Math.Clamp((int)MathF.Ceiling(center.Y + radius), 0, DensityVolume.Extent);
        int z1 = Math.Clamp((int)MathF.Ceiling(center.Z + radius), 0, DensityVolume.Extent);
        float radiusSq = radius * radius;

        if (tool == SculptTool.Smooth)
            Smooth(volume, center, radius, radiusSq, strength, falloff, dt, x0, y0, z0, x1, y1, z1);
        else
            Stamp(volume, tool, center, radius, radiusSq, strength, falloff, dt, planePoint, planeNormal, x0, y0, z0, x1, y1, z1);

        return new SampleAabb(x0, y0, z0, x1, y1, z1);
    }

    static void Stamp(
        DensityVolume volume,
        SculptTool tool,
        Vector3 center,
        float radius,
        float radiusSq,
        float strength,
        float falloff,
        float dt,
        Vector3 planePoint,
        Vector3 planeNormal,
        int x0, int y0, int z0, int x1, int y1, int z1)
    {
        for (int z = z0; z <= z1; z++)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x - center.X;
                    float dy = y - center.Y;
                    float dz = z - center.Z;
                    float distSq = dx * dx + dy * dy + dz * dz;
                    if (distSq > radiusSq)
                        continue;

                    float weight = Weight(MathF.Sqrt(distSq), radius, falloff);
                    float current = volume.Get(x, y, z);
                    float next = tool switch
                    {
                        SculptTool.Add => current + weight * strength * 48f * dt,
                        SculptTool.Subtract => current - weight * strength * 48f * dt,
                        _ => Flatten(current, x, y, z, planePoint, planeNormal, weight, strength, dt),
                    };
                    volume.Set(x, y, z, (sbyte)Math.Clamp(next, -128f, 127f));
                }
            }
        }
    }

    static float Flatten(
        float current, int x, int y, int z,
        Vector3 planePoint, Vector3 planeNormal,
        float falloff, float strength, float dt)
    {
        float signed = Vector3.Dot(new Vector3(x, y, z) - planePoint, planeNormal);
        float target = Math.Clamp(-signed * 18f, -128f, 127f);
        float amount = Math.Clamp(falloff * strength * dt * 4f, 0f, 1f);
        return current + (target - current) * amount;
    }

    static void Smooth(
        DensityVolume volume,
        Vector3 center,
        float radius,
        float radiusSq,
        float strength,
        float falloff,
        float dt,
        int x0, int y0, int z0, int x1, int y1, int z1)
    {
        int width = x1 - x0 + 1;
        int height = y1 - y0 + 1;
        int depth = z1 - z0 + 1;
        int count = width * height * depth;
        int[] copy = System.Buffers.ArrayPool<int>.Shared.Rent(count);
        try
        {
            for (int z = z0; z <= z1; z++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                        copy[Local(x, y, z, x0, y0, z0, width, height)] = volume.Get(x, y, z);
                }
            }

            for (int z = z0; z <= z1; z++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x - center.X;
                        float dy = y - center.Y;
                        float dz = z - center.Z;
                        float distSq = dx * dx + dy * dy + dz * dz;
                        if (distSq > radiusSq)
                            continue;

                        float average = (
                            Sample(x - 1, y, z) + Sample(x + 1, y, z)
                            + Sample(x, y - 1, z) + Sample(x, y + 1, z)
                            + Sample(x, y, z - 1) + Sample(x, y, z + 1)) / 6f;
                        float current = copy[Local(x, y, z, x0, y0, z0, width, height)];
                        float weight = Weight(MathF.Sqrt(distSq), radius, falloff);
                        float amount = Math.Clamp(weight * strength * dt * 6f, 0f, 1f);
                        float next = current + (average - current) * amount;
                        volume.Set(x, y, z, (sbyte)Math.Clamp(next, -128f, 127f));
                    }
                }
            }
        }
        finally
        {
            System.Buffers.ArrayPool<int>.Shared.Return(copy);
        }

        int Sample(int x, int y, int z)
        {
            if (x < x0 || y < y0 || z < z0 || x > x1 || y > y1 || z > z1)
                return volume.Get(x, y, z);
            return copy[Local(x, y, z, x0, y0, z0, width, height)];
        }
    }

    static int Local(int x, int y, int z, int x0, int y0, int z0, int width, int height) =>
        (x - x0) + width * ((y - y0) + height * (z - z0));

    public static float Weight(float distance, float radius, float falloff)
    {
        if (radius <= 0.001f || distance >= radius)
            return 0f;
        float t = 1f - distance / radius;
        float soft = t * t * (3f - 2f * t);
        float amount = Math.Clamp(falloff, 0f, 1f);
        return 1f + (soft - 1f) * amount;
    }
}
