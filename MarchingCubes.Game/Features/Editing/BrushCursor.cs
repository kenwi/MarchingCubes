using System.Numerics;
using Raylib_cs;

namespace MarchingCubes.Features.Editing;

/// <summary>Flat disc on the hit surface. Opacity follows strength, and the fill follows falloff.</summary>
public static class BrushCursor
{
    public static void Draw(Vector3 center, Vector3 normal, float radius, float strength, float falloff)
    {
        const int segments = 28;
        const int rings = 8;
        Vector3 n = normal.LengthSquared() < 1e-6f ? Vector3.UnitY : Vector3.Normalize(normal);
        Vector3 helper = MathF.Abs(n.Y) > 0.92f ? Vector3.UnitX : Vector3.UnitY;
        Vector3 tangent = Vector3.Normalize(Vector3.Cross(helper, n));
        Vector3 bitangent = Vector3.Normalize(Vector3.Cross(n, tangent));
        Vector3 origin = center + n * 0.08f;

        Rlgl.DisableDepthMask();
        Rlgl.DisableBackfaceCulling();

        for (int ring = 0; ring < rings; ring++)
        {
            float r0 = radius * ring / rings;
            float r1 = radius * (ring + 1) / rings;
            float weight = Brush.Weight((r0 + r1) * 0.5f, radius, falloff);
            var color = new Color((byte)255, (byte)214, (byte)96, Alpha(strength, weight));
            for (int i = 0; i < segments; i++)
            {
                float a0 = MathF.Tau * i / segments;
                float a1 = MathF.Tau * (i + 1) / segments;
                Vector3 inner0 = Point(origin, tangent, bitangent, r0, a0);
                Vector3 inner1 = Point(origin, tangent, bitangent, r0, a1);
                Vector3 outer0 = Point(origin, tangent, bitangent, r1, a0);
                Vector3 outer1 = Point(origin, tangent, bitangent, r1, a1);
                Raylib.DrawTriangle3D(inner0, outer0, outer1, color);
                Raylib.DrawTriangle3D(inner0, outer1, inner1, color);
            }
        }

        float rimInner = radius * 0.94f;
        var rim = new Color((byte)255, (byte)236, (byte)180, Alpha(strength, 1f));
        for (int i = 0; i < segments; i++)
        {
            float a0 = MathF.Tau * i / segments;
            float a1 = MathF.Tau * (i + 1) / segments;
            Vector3 inner0 = Point(origin, tangent, bitangent, rimInner, a0);
            Vector3 inner1 = Point(origin, tangent, bitangent, rimInner, a1);
            Vector3 outer0 = Point(origin, tangent, bitangent, radius, a0);
            Vector3 outer1 = Point(origin, tangent, bitangent, radius, a1);
            Raylib.DrawTriangle3D(inner0, outer0, outer1, rim);
            Raylib.DrawTriangle3D(inner0, outer1, inner1, rim);
        }

        Rlgl.EnableBackfaceCulling();
        Rlgl.EnableDepthMask();
    }

    static Vector3 Point(Vector3 origin, Vector3 tangent, Vector3 bitangent, float radius, float angle) =>
        origin + tangent * (MathF.Cos(angle) * radius) + bitangent * (MathF.Sin(angle) * radius);

    static byte Alpha(float strength, float weight)
    {
        float alpha = Math.Clamp(strength, 0f, 1f) * Math.Clamp(weight, 0f, 1f) * 210f;
        return (byte)alpha;
    }
}
