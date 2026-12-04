using System.Numerics;
using MarchingCubes.Features.Meshing;

namespace MarchingCubes.Features.Debris;

/// <summary>
/// Convex polyhedron clipped by planes. The kept side is the one facing against the plane normal.
/// </summary>
sealed class ConvexCell
{
    const float Epsilon = 1e-4f;
    readonly List<List<Vector3>> _faces = new();

    public static ConvexCell FromBox(Vector3 center, float half)
    {
        var min = center - new Vector3(half);
        var max = center + new Vector3(half);
        Vector3 p000 = new(min.X, min.Y, min.Z);
        Vector3 p100 = new(max.X, min.Y, min.Z);
        Vector3 p010 = new(min.X, max.Y, min.Z);
        Vector3 p110 = new(max.X, max.Y, min.Z);
        Vector3 p001 = new(min.X, min.Y, max.Z);
        Vector3 p101 = new(max.X, min.Y, max.Z);
        Vector3 p011 = new(min.X, max.Y, max.Z);
        Vector3 p111 = new(max.X, max.Y, max.Z);
        var cell = new ConvexCell();
        cell._faces.Add([p000, p010, p110, p100]);
        cell._faces.Add([p001, p101, p111, p011]);
        cell._faces.Add([p000, p100, p101, p001]);
        cell._faces.Add([p010, p011, p111, p110]);
        cell._faces.Add([p000, p001, p011, p010]);
        cell._faces.Add([p100, p110, p111, p101]);
        return cell;
    }

    public bool Clip(Vector3 planePoint, Vector3 planeNormal)
    {
        if (planeNormal.LengthSquared() < 1e-10f || _faces.Count == 0)
            return _faces.Count > 0;

        planeNormal = Vector3.Normalize(planeNormal);
        var next = new List<List<Vector3>>();
        var cap = new List<Vector3>();
        foreach (List<Vector3> face in _faces)
        {
            List<Vector3> clipped = ClipPolygon(face, planePoint, planeNormal, cap);
            if (clipped.Count >= 3)
                next.Add(clipped);
        }

        if (cap.Count >= 3)
        {
            List<Vector3> ordered = OrderCap(Unique(cap), planeNormal);
            if (ordered.Count >= 3)
                next.Add(ordered);
        }

        if (next.Count == 0)
        {
            _faces.Clear();
            return false;
        }

        _faces.Clear();
        _faces.AddRange(next);
        return true;
    }

    public MeshData? Build(Vector3 origin, ChunkLook look)
    {
        if (_faces.Count < 4)
            return null;

        Vector3 center = Centroid();
        var positions = new List<float>();
        var normals = new List<float>();
        var colors = new List<byte>();
        var texcoords = new List<float>();
        var texcoords2 = new List<float>();
        var indices = new List<ushort>();

        foreach (List<Vector3> face in _faces)
        {
            if (face.Count < 3)
                continue;

            Vector3 edgeA = face[1] - face[0];
            Vector3 edgeB = face[2] - face[0];
            Vector3 normal = Vector3.Cross(edgeA, edgeB);
            if (normal.LengthSquared() < 1e-10f)
                continue;

            normal = Vector3.Normalize(normal);
            bool flip = Vector3.Dot(Average(face) - center, normal) < 0f;
            if (flip)
                normal = -normal;

            int start = positions.Count / 3;
            if (start + face.Count > ushort.MaxValue)
                return null;

            for (int i = 0; i < face.Count; i++)
            {
                Vector3 point = face[flip ? face.Count - 1 - i : i] - origin;
                positions.Add(point.X);
                positions.Add(point.Y);
                positions.Add(point.Z);
                normals.Add(normal.X);
                normals.Add(normal.Y);
                normals.Add(normal.Z);
                colors.Add(look.R);
                colors.Add(look.G);
                colors.Add(look.B);
                colors.Add((byte)(look.Rock * 255f));
                texcoords.Add(look.Dirt);
                texcoords.Add(look.Gold);
                texcoords2.Add(look.Silver);
                texcoords2.Add(look.Grass);
            }

            for (int i = 1; i < face.Count - 1; i++)
            {
                indices.Add((ushort)start);
                indices.Add((ushort)(start + i));
                indices.Add((ushort)(start + i + 1));
            }
        }

        if (indices.Count < 3)
            return null;

        return new MeshData(
            positions.ToArray(),
            normals.ToArray(),
            colors.ToArray(),
            indices.ToArray(),
            positions.Count / 3,
            indices.Count,
            texcoords.ToArray(),
            texcoords2.ToArray());
    }

    static List<Vector3> ClipPolygon(List<Vector3> face, Vector3 planePoint, Vector3 planeNormal, List<Vector3> cap)
    {
        var output = new List<Vector3>();
        for (int i = 0; i < face.Count; i++)
        {
            Vector3 current = face[i];
            Vector3 next = face[(i + 1) % face.Count];
            bool currentIn = Inside(current, planePoint, planeNormal);
            bool nextIn = Inside(next, planePoint, planeNormal);
            if (currentIn && nextIn)
            {
                output.Add(next);
            }
            else if (currentIn && !nextIn)
            {
                Vector3 hit = Intersect(current, next, planePoint, planeNormal);
                output.Add(hit);
                cap.Add(hit);
            }
            else if (!currentIn && nextIn)
            {
                Vector3 hit = Intersect(current, next, planePoint, planeNormal);
                output.Add(hit);
                cap.Add(hit);
                output.Add(next);
            }
        }

        return Dedup(output);
    }

    static bool Inside(Vector3 point, Vector3 planePoint, Vector3 planeNormal) =>
        Vector3.Dot(point - planePoint, planeNormal) <= Epsilon;

    static Vector3 Intersect(Vector3 a, Vector3 b, Vector3 planePoint, Vector3 planeNormal)
    {
        float da = Vector3.Dot(a - planePoint, planeNormal);
        float db = Vector3.Dot(b - planePoint, planeNormal);
        float denom = da - db;
        float t = MathF.Abs(denom) < 1e-8f ? 0.5f : da / denom;
        return a + (b - a) * Math.Clamp(t, 0f, 1f);
    }

    static List<Vector3> Dedup(List<Vector3> poly)
    {
        var result = new List<Vector3>();
        foreach (Vector3 point in poly)
        {
            if (result.Count == 0 || Vector3.DistanceSquared(result[^1], point) > 1e-6f)
                result.Add(point);
        }

        if (result.Count > 1 && Vector3.DistanceSquared(result[0], result[^1]) <= 1e-6f)
            result.RemoveAt(result.Count - 1);
        return result;
    }

    static List<Vector3> Unique(List<Vector3> points)
    {
        var result = new List<Vector3>();
        foreach (Vector3 point in points)
        {
            bool seen = false;
            foreach (Vector3 kept in result)
            {
                if (Vector3.DistanceSquared(kept, point) <= 1e-5f)
                {
                    seen = true;
                    break;
                }
            }

            if (!seen)
                result.Add(point);
        }

        return result;
    }

    static List<Vector3> OrderCap(List<Vector3> points, Vector3 planeNormal)
    {
        if (points.Count < 3)
            return points;

        Vector3 center = Average(points);
        Vector3 tangent = MathF.Abs(planeNormal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 u = Vector3.Normalize(Vector3.Cross(planeNormal, tangent));
        Vector3 v = Vector3.Cross(planeNormal, u);
        points.Sort((a, b) =>
        {
            Vector3 da = a - center;
            Vector3 db = b - center;
            float angleA = MathF.Atan2(Vector3.Dot(da, v), Vector3.Dot(da, u));
            float angleB = MathF.Atan2(Vector3.Dot(db, v), Vector3.Dot(db, u));
            return angleA.CompareTo(angleB);
        });
        return points;
    }

    Vector3 Centroid()
    {
        Vector3 sum = Vector3.Zero;
        int count = 0;
        foreach (List<Vector3> face in _faces)
        {
            foreach (Vector3 point in face)
            {
                sum += point;
                count++;
            }
        }

        return count == 0 ? Vector3.Zero : sum / count;
    }

    static Vector3 Average(List<Vector3> points)
    {
        Vector3 sum = Vector3.Zero;
        foreach (Vector3 point in points)
            sum += point;
        return sum / points.Count;
    }
}
