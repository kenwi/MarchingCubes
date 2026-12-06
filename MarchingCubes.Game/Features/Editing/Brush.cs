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
        SampleAabb bounds = BrushBounds(center, radius);
        int x0 = bounds.X0;
        int y0 = bounds.Y0;
        int z0 = bounds.Z0;
        int x1 = bounds.X1;
        int y1 = bounds.Y1;
        int z1 = bounds.Z1;
        float radiusSq = radius * radius;

        if (tool == SculptTool.Smooth)
            Smooth(volume, center, radius, radiusSq, strength, falloff, dt, x0, y0, z0, x1, y1, z1);
        else
            Stamp(volume, tool, center, radius, radiusSq, strength, falloff, dt, planePoint, planeNormal, x0, y0, z0, x1, y1, z1);

        return bounds;
    }

    public const float SphereBlend = 0.35f;

    public static bool IsInstant(SculptTool tool) => tool is SculptTool.Sphere or SculptTool.Box;

    public static bool IsPaint(SculptTool tool) => tool == SculptTool.Paint;

    /// <summary>
    /// Writes a surface material into samples inside the brush sphere.
    /// Density is left alone; only the paint layer changes.
    /// </summary>
    public static SampleAabb Paint(
        MaterialField materials,
        SurfaceMaterial material,
        Vector3 center,
        float radius,
        float falloff)
    {
        SampleAabb bounds = BrushBounds(center, radius);
        int x0 = bounds.X0;
        int y0 = bounds.Y0;
        int z0 = bounds.Z0;
        int x1 = bounds.X1;
        int y1 = bounds.Y1;
        int z1 = bounds.Z1;
        float radiusSq = radius * radius;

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
                    if (weight < 0.35f)
                        continue;

                    materials.Set(x, y, z, material);
                }
            }
        }

        return bounds;
    }

    public static SampleAabb BrushBounds(Vector3 center, float radius)
    {
        int x0 = Math.Clamp((int)MathF.Floor(center.X - radius), 0, DensityVolume.Extent);
        int y0 = Math.Clamp((int)MathF.Floor(center.Y - radius), 0, DensityVolume.Extent);
        int z0 = Math.Clamp((int)MathF.Floor(center.Z - radius), 0, DensityVolume.Extent);
        int x1 = Math.Clamp((int)MathF.Ceiling(center.X + radius), 0, DensityVolume.Extent);
        int y1 = Math.Clamp((int)MathF.Ceiling(center.Y + radius), 0, DensityVolume.Extent);
        int z1 = Math.Clamp((int)MathF.Ceiling(center.Z + radius), 0, DensityVolume.Extent);
        return new SampleAabb(x0, y0, z0, x1, y1, z1);
    }

    public static SampleAabb StampBounds(SculptTool tool, Vector3 center, float radius)
    {
        float blend = tool == SculptTool.Sphere ? radius * SphereBlend : 0f;
        float reach = radius + blend;
        int x0 = Math.Clamp((int)MathF.Floor(center.X - reach), 0, DensityVolume.Extent);
        int y0 = Math.Clamp((int)MathF.Floor(center.Y - reach), 0, DensityVolume.Extent);
        int z0 = Math.Clamp((int)MathF.Floor(center.Z - reach), 0, DensityVolume.Extent);
        int x1 = Math.Clamp((int)MathF.Ceiling(center.X + reach), 0, DensityVolume.Extent);
        int y1 = Math.Clamp((int)MathF.Ceiling(center.Y + reach), 0, DensityVolume.Extent);
        int z1 = Math.Clamp((int)MathF.Ceiling(center.Z + reach), 0, DensityVolume.Extent);
        return new SampleAabb(x0, y0, z0, x1, y1, z1);
    }

    public static SampleAabb StampShape(DensityVolume volume, SculptTool tool, Vector3 center, float radius, bool remove)
    {
        SampleAabb bounds = StampBounds(tool, center, radius);
        int x0 = bounds.X0;
        int y0 = bounds.Y0;
        int z0 = bounds.Z0;
        int x1 = bounds.X1;
        int y1 = bounds.Y1;
        int z1 = bounds.Z1;
        float blend = tool == SculptTool.Sphere ? radius * SphereBlend : 0f;

        for (int z = z0; z <= z1; z++)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    var point = new Vector3(x, y, z);
                    float shape = tool == SculptTool.Box
                        ? BoxSigned(point, center, radius)
                        : radius - Vector3.Distance(point, center);
                    if (shape < -blend)
                        continue;

                    float current = volume.Get(x, y, z) / DensityVolume.DensityPerVoxel;
                    float next = remove
                        ? SmoothMin(current, -shape, blend)
                        : SmoothMax(current, shape, blend);
                    volume.Set(x, y, z, Math.Clamp(next, -Band, Band) * DensityVolume.DensityPerVoxel);
                }
            }
        }

        return new SampleAabb(x0, y0, z0, x1, y1, z1);
    }

    public static SampleAabb HemisphereBounds(HemisphereSite site)
    {
        Vector3 center = site.Center;
        float radius = MathF.Max(site.Radius, 0f);
        float reach = radius + radius * SphereBlend;
        int x0 = Math.Clamp((int)MathF.Floor(center.X - reach), 0, DensityVolume.Extent);
        int y0 = Math.Clamp((int)MathF.Floor(center.Y - reach), 0, DensityVolume.Extent);
        int z0 = Math.Clamp((int)MathF.Floor(center.Z - reach), 0, DensityVolume.Extent);
        int x1 = Math.Clamp((int)MathF.Ceiling(center.X + reach), 0, DensityVolume.Extent);
        int y1 = Math.Clamp((int)MathF.Ceiling(center.Y + reach), 0, DensityVolume.Extent);
        int z1 = Math.Clamp((int)MathF.Ceiling(center.Z + reach), 0, DensityVolume.Extent);
        return new SampleAabb(x0, y0, z0, x1, y1, z1);
    }

    public static SampleAabb CarveHemisphere(DensityVolume volume, HemisphereSite site)
    {
        Vector3 center = site.Center;
        Vector3 axis = site.Axis;
        axis = axis.LengthSquared() < 1e-8f ? Vector3.UnitY : Vector3.Normalize(axis);
        float radius = MathF.Max(site.Radius, 0f);
        float blend = radius * SphereBlend;
        SampleAabb bounds = HemisphereBounds(site);
        int x0 = bounds.X0;
        int y0 = bounds.Y0;
        int z0 = bounds.Z0;
        int x1 = bounds.X1;
        int y1 = bounds.Y1;
        int z1 = bounds.Z1;

        for (int z = z0; z <= z1; z++)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    var point = new Vector3(x, y, z);
                    float sphere = radius - Vector3.Distance(point, center);
                    float half = -Vector3.Dot(point - center, axis);
                    float shape = SmoothMin(sphere, half, blend);
                    if (shape < -blend)
                        continue;

                    float current = volume.Get(x, y, z) / DensityVolume.DensityPerVoxel;
                    float next = SmoothMin(current, -shape, blend);
                    volume.Set(x, y, z, Math.Clamp(next, -Band, Band) * DensityVolume.DensityPerVoxel);
                }
            }
        }

        return new SampleAabb(x0, y0, z0, x1, y1, z1);
    }

    static float BoxSigned(Vector3 point, Vector3 center, float half)
    {
        Vector3 q = Vector3.Abs(point - center) - new Vector3(half);
        float outside = new Vector3(MathF.Max(q.X, 0f), MathF.Max(q.Y, 0f), MathF.Max(q.Z, 0f)).Length();
        float inside = MathF.Min(MathF.Max(q.X, MathF.Max(q.Y, q.Z)), 0f);
        return -(outside + inside);
    }

    static float SmoothMax(float a, float b, float k)
    {
        if (k <= 0.001f)
            return MathF.Max(a, b);
        float h = Math.Clamp(0.5f + 0.5f * (b - a) / k, 0f, 1f);
        return a + (b - a) * h + k * h * (1f - h);
    }

    static float SmoothMin(float a, float b, float k) => -SmoothMax(-a, -b, k);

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
                    float signed = volume.Get(x, y, z) / DensityVolume.DensityPerVoxel;
                    float next = tool switch
                    {
                        SculptTool.Add => signed + weight * strength * 4f * dt,
                        SculptTool.Subtract => signed - weight * strength * 4f * dt,
                        _ => Flatten(signed, x, y, z, planePoint, planeNormal, weight, strength, dt),
                    };
                    volume.Set(x, y, z, Math.Clamp(next, -Band, Band) * DensityVolume.DensityPerVoxel);
                }
            }
        }
    }

    const float Band = 120f / DensityVolume.DensityPerVoxel;

    static float Flatten(
        float signed, int x, int y, int z,
        Vector3 planePoint, Vector3 planeNormal,
        float weight, float strength, float dt)
    {
        float distance = Vector3.Dot(new Vector3(x, y, z) - planePoint, planeNormal);
        float target = Math.Clamp(-distance, -Band, Band);
        float amount = Math.Clamp(weight * strength * dt * 4f, 0f, 1f);
        return signed + (target - signed) * amount;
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
        float[] copy = System.Buffers.ArrayPool<float>.Shared.Rent(count);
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
                        volume.Set(x, y, z, Math.Clamp(next, -120f, 120f));
                    }
                }
            }
        }
        finally
        {
            System.Buffers.ArrayPool<float>.Shared.Return(copy);
        }

        float Sample(int x, int y, int z)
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
