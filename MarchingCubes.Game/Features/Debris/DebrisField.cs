using System.Numerics;
using MarchingCubes.Features.Editing;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Physics;
using MarchingCubes.Features.Terrain;
using Raylib_cs;

namespace MarchingCubes.Features.Debris;

public sealed class DebrisChunk
{
    public MeshData Mesh { get; }
    public Vector3 Position { get; private set; }
    public Vector3 Velocity { get; private set; }
    public Quaternion Rotation { get; private set; } = Quaternion.Identity;
    public bool IsSimulating { get; private set; } = true;

    readonly Vector3 _spinAxis;
    readonly float _spinSpeed;
    float _angle;
    float _age;
    int _body = -1;
    GpuMesh? _gpu;

    internal DebrisChunk(MeshData mesh, Vector3 position, Vector3 velocity, Vector3 spinAxis, float spinSpeed)
    {
        Mesh = mesh;
        Position = position;
        Velocity = velocity;
        _spinAxis = spinAxis;
        _spinSpeed = spinSpeed;
    }

    internal void Bind(PhysicsFeature physics)
    {
        if (_body >= 0 || !physics.IsActive)
            return;
        if (physics.TryAddDebris(Mesh, Position, Velocity, _spinAxis * _spinSpeed, out int id))
            _body = id;
    }

    internal void Pull(PhysicsFeature physics)
    {
        if (_body < 0)
            return;
        if (physics.TryGetDebrisPose(_body, out Vector3 position, out Quaternion rotation))
        {
            Position = position;
            Rotation = rotation;
            IsSimulating = physics.IsDebrisAwake(_body);
        }
    }

    internal bool Advance(float dt)
    {
        if (_body >= 0)
            return true;

        const float life = 6f;
        const float gravity = 28f;
        _age += dt;
        Velocity = new Vector3(Velocity.X, Velocity.Y - gravity * dt, Velocity.Z);
        Position += Velocity * dt;
        _angle += _spinSpeed * dt;
        Rotation = Quaternion.CreateFromAxisAngle(_spinAxis, _angle);
        return _age < life && Position.Y > -30f;
    }

    internal void Draw(Material material)
    {
        _gpu ??= new GpuMesh();
        if (!_gpu.IsUploaded)
            _gpu.Upload(Mesh);
        // Raylib stores matrices column-major. System.Numerics is row-major, so the
        // rigid transform has to be transposed or the chunks shear through the camera.
        Matrix4x4 transform = Matrix4x4.Transpose(
            Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position));
        _gpu.Draw(material, transform);
    }

    internal void Release() => _gpu?.Dispose();
}

public sealed class DebrisField : IDisposable
{
    const float LaunchSpeed = 14f;
    readonly List<DebrisChunk> _chunks = new();

    public IReadOnlyList<DebrisChunk> Chunks => _chunks;

    public SampleAabb? Explode(DensityVolume volume, HemisphereSite site)
    {
        if (site.Radius <= 0.05f)
            return null;

        List<Vector3> solid = CollectSolid(volume, site);
        if (solid.Count == 0)
            return null;

        List<Vector3> sites = PickSites(solid, site.Center, site.Radius);
        var launches = new List<(Vector3 Origin, Vector3 Velocity, MeshData Mesh)>();
        for (int i = 0; i < sites.Count; i++)
        {
            MeshData? mesh = BuildCell(site, sites, i);
            if (mesh is null)
                continue;

            Vector3 origin = sites[i];
            launches.Add((origin, Outward(volume, site, origin) * LaunchSpeed, mesh));
        }

        SampleAabb bounds = Brush.CarveHemisphere(volume, site);
        for (int i = 0; i < launches.Count; i++)
            _chunks.Add(new DebrisChunk(launches[i].Mesh, launches[i].Origin, launches[i].Velocity, SpinAxis(i), SpinSpeed(i)));

        return bounds;
    }

    public void Tick(float dt, PhysicsFeature physics)
    {
        for (int i = 0; i < _chunks.Count; i++)
            _chunks[i].Bind(physics);

        if (physics.IsActive)
            return;

        float step = Math.Clamp(dt, 0f, 0.05f);
        for (int i = _chunks.Count - 1; i >= 0; i--)
        {
            if (_chunks[i].Advance(step))
                continue;
            _chunks[i].Release();
            _chunks.RemoveAt(i);
        }
    }

    public void Sync(PhysicsFeature physics)
    {
        if (!physics.IsActive)
            return;
        for (int i = 0; i < _chunks.Count; i++)
            _chunks[i].Pull(physics);
    }

    public void Draw(Material material)
    {
        foreach (DebrisChunk chunk in _chunks)
            chunk.Draw(material);
    }

    public void Dispose()
    {
        foreach (DebrisChunk chunk in _chunks)
            chunk.Release();
        _chunks.Clear();
    }

    static List<Vector3> CollectSolid(DensityVolume volume, HemisphereSite site)
    {
        float reach = site.Radius;
        int x0 = Math.Clamp((int)MathF.Floor(site.Center.X - reach), 0, DensityVolume.Extent);
        int y0 = Math.Clamp((int)MathF.Floor(site.Center.Y - reach), 0, DensityVolume.Extent);
        int z0 = Math.Clamp((int)MathF.Floor(site.Center.Z - reach), 0, DensityVolume.Extent);
        int x1 = Math.Clamp((int)MathF.Ceiling(site.Center.X + reach), 0, DensityVolume.Extent);
        int y1 = Math.Clamp((int)MathF.Ceiling(site.Center.Y + reach), 0, DensityVolume.Extent);
        int z1 = Math.Clamp((int)MathF.Ceiling(site.Center.Z + reach), 0, DensityVolume.Extent);
        var solid = new List<Vector3>();
        for (int z = z0; z <= z1; z++)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    var point = new Vector3(x, y, z);
                    if (site.Contains(point) && volume.Get(x, y, z) > 0f)
                        solid.Add(point);
                }
            }
        }

        return solid;
    }

    static List<Vector3> PickSites(List<Vector3> solid, Vector3 center, float radius)
    {
        int wanted = Math.Clamp((int)MathF.Round(radius * 1.5f), 1, 24);
        wanted = Math.Min(wanted, solid.Count);
        var chosen = new List<Vector3>(wanted);
        var used = new bool[solid.Count];
        int first = 0;
        float nearest = float.MaxValue;
        for (int i = 0; i < solid.Count; i++)
        {
            float distance = Vector3.DistanceSquared(solid[i], center);
            if (distance >= nearest)
                continue;
            nearest = distance;
            first = i;
        }

        chosen.Add(solid[first]);
        used[first] = true;
        while (chosen.Count < wanted)
        {
            int best = -1;
            float bestDistance = -1f;
            for (int i = 0; i < solid.Count; i++)
            {
                if (used[i])
                    continue;

                float distance = float.MaxValue;
                foreach (Vector3 site in chosen)
                    distance = MathF.Min(distance, Vector3.DistanceSquared(solid[i], site));
                if (distance <= bestDistance)
                    continue;
                bestDistance = distance;
                best = i;
            }

            if (best < 0)
                break;
            chosen.Add(solid[best]);
            used[best] = true;
        }

        return chosen;
    }

    static MeshData? BuildCell(HemisphereSite site, List<Vector3> sites, int index)
    {
        Vector3 axis = site.Axis.LengthSquared() < 1e-8f ? Vector3.UnitY : Vector3.Normalize(site.Axis);
        ConvexCell cell = ConvexCell.FromBox(site.Center, site.Radius * 1.05f);
        if (!ClipHemisphere(cell, site.Center, axis, site.Radius))
            return null;

        Vector3 origin = sites[index];
        for (int other = 0; other < sites.Count; other++)
        {
            if (other == index)
                continue;
            Vector3 away = sites[other] - origin;
            if (away.LengthSquared() < 1e-4f)
                continue;
            if (!cell.Clip((origin + sites[other]) * 0.5f, away))
                return null;
        }

        return cell.Build(origin);
    }

    static bool ClipHemisphere(ConvexCell cell, Vector3 center, Vector3 axis, float radius)
    {
        if (!cell.Clip(center, axis))
            return false;

        Vector3 tangent = MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        tangent = Vector3.Normalize(Vector3.Cross(axis, tangent));
        Vector3 bitangent = Vector3.Cross(axis, tangent);
        const int slices = 8;
        const int stacks = 3;
        for (int stack = 0; stack < stacks; stack++)
        {
            float polar = MathF.PI * 0.5f + MathF.PI * 0.5f * stack / stacks;
            float sp = MathF.Sin(polar);
            float cp = MathF.Cos(polar);
            for (int slice = 0; slice < slices; slice++)
            {
                float azimuth = slice * MathF.Tau / slices;
                Vector3 dir = axis * cp + tangent * (MathF.Cos(azimuth) * sp) + bitangent * (MathF.Sin(azimuth) * sp);
                if (!cell.Clip(center + dir * radius, dir))
                    return false;
            }
        }

        return cell.Clip(center - axis * radius, -axis);
    }

    static Vector3 Outward(DensityVolume volume, HemisphereSite site, Vector3 origin)
    {
        Vector3 axis = site.Axis.LengthSquared() < 1e-8f ? Vector3.UnitY : Vector3.Normalize(site.Axis);
        const float step = 0.5f;
        float dx = volume.Sample(origin.X + step, origin.Y, origin.Z) - volume.Sample(origin.X - step, origin.Y, origin.Z);
        float dy = volume.Sample(origin.X, origin.Y + step, origin.Z) - volume.Sample(origin.X, origin.Y - step, origin.Z);
        float dz = volume.Sample(origin.X, origin.Y, origin.Z + step) - volume.Sample(origin.X, origin.Y, origin.Z - step);
        var gradient = new Vector3(dx, dy, dz);
        Vector3 outward = gradient.LengthSquared() < 1e-4f ? axis : -Vector3.Normalize(gradient);
        Vector3 radial = origin - site.Center;
        radial -= axis * Vector3.Dot(radial, axis);
        if (radial.LengthSquared() > 1e-4f)
            outward += Vector3.Normalize(radial) * 0.35f;
        if (outward.LengthSquared() < 1e-6f)
            return axis;
        return Vector3.Normalize(outward);
    }

    static Vector3 SpinAxis(int salt)
    {
        var axis = new Vector3(Hash(salt) * 2f - 1f, Hash(salt + 5) * 2f - 1f, Hash(salt + 11) * 2f - 1f);
        return axis.LengthSquared() < 1e-4f ? Vector3.UnitX : Vector3.Normalize(axis);
    }

    static float SpinSpeed(int salt) => 1.5f + Hash(salt + 19) * 3f;

    static float Hash(int salt)
    {
        uint n = (uint)salt * 747796405u + 2891336453u;
        n = ((n >> (int)(n >> 28)) + n) * 277803737u;
        return (n & 0xFFFFFF) / (float)0xFFFFFF;
    }
}
