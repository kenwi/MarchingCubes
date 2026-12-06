using System.Numerics;
using MarchingCubes.Features.Editing;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Physics;
using MarchingCubes.Features.Terrain;
using Raylib_cs;

namespace MarchingCubes.Features.Debris;

public enum DebrisKind
{
    Dirt = 0,
    Rock = 1,
    Gold = 2,
    Silver = 3,
    Grass = 4,
    Coal = 5,
    Clay = 6,
    Crystal = 7,
}

public readonly struct ChunkLook
{
    public const int KindCount = 8;

    public byte R { get; }
    public byte G { get; }
    public byte B { get; }
    public float Rock { get; }
    public float Dirt { get; }
    public float Find { get; }
    public float FindId { get; }
    public float Grass { get; }

    ChunkLook(byte r, byte g, byte b, float rock, float dirt, float find, float findId, float grass)
    {
        R = r;
        G = g;
        B = b;
        Rock = rock;
        Dirt = dirt;
        Find = find;
        FindId = findId;
        Grass = grass;
    }

    public static ChunkLook For(DebrisKind kind) => kind switch
    {
        DebrisKind.Dirt => new ChunkLook(107, 71, 41, 0f, 1f, 0f, 0f, 0f),
        DebrisKind.Gold => new ChunkLook(235, 191, 71, 0f, 0f, 1f, OreField.FindId(OreKind.Gold), 0f),
        DebrisKind.Silver => new ChunkLook(194, 199, 209, 0f, 0f, 1f, OreField.FindId(OreKind.Silver), 0f),
        DebrisKind.Coal => new ChunkLook(36, 33, 31, 0f, 0f, 1f, OreField.FindId(OreKind.Coal), 0f),
        DebrisKind.Clay => new ChunkLook(168, 107, 71, 0f, 0f, 1f, OreField.FindId(OreKind.Clay), 0f),
        DebrisKind.Crystal => new ChunkLook(115, 158, 224, 0f, 0f, 1f, OreField.FindId(OreKind.Crystal), 0f),
        DebrisKind.Grass => new ChunkLook(77, 133, 61, 0f, 0f, 0f, 0f, 1f),
        _ => new ChunkLook(117, 107, 97, 1f, 0f, 0f, 0f, 0f),
    };

    public static DebrisKind Dominant(
        int dirt,
        int rock,
        int gold,
        int silver,
        int grass = 0,
        int coal = 0,
        int clay = 0,
        int crystal = 0)
    {
        if (dirt + rock + gold + silver + grass + coal + clay + crystal == 0)
            return DebrisKind.Rock;

        int best = gold;
        DebrisKind kind = DebrisKind.Gold;
        Consider(silver, DebrisKind.Silver, ref best, ref kind);
        Consider(coal, DebrisKind.Coal, ref best, ref kind);
        Consider(clay, DebrisKind.Clay, ref best, ref kind);
        Consider(crystal, DebrisKind.Crystal, ref best, ref kind);
        Consider(rock, DebrisKind.Rock, ref best, ref kind);
        Consider(dirt, DebrisKind.Dirt, ref best, ref kind);
        Consider(grass, DebrisKind.Grass, ref best, ref kind);
        return kind;
    }

    static void Consider(int count, DebrisKind candidate, ref int best, ref DebrisKind kind)
    {
        if (count > best)
        {
            best = count;
            kind = candidate;
        }
    }
}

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

    internal bool Advance(float dt, DensityVolume volume)
    {
        if (_body >= 0)
            return true;
        if (!IsSimulating)
            return true;

        const float gravity = 28f;
        const float restSpeed = 0.35f;
        const float groundFriction = 0.82f;
        const float bounce = 0.12f;
        _age += dt;
        Velocity = new Vector3(Velocity.X, Velocity.Y - gravity * dt, Velocity.Z);
        Vector3 next = Position + Velocity * dt;

        if (Solid(volume, next))
        {
            if (Velocity.Y <= 0f && TrySupport(volume, next, out float supportY))
            {
                next = new Vector3(next.X, supportY, next.Z);
                Velocity = new Vector3(Velocity.X * groundFriction, 0f, Velocity.Z * groundFriction);
                if (Velocity.LengthSquared() <= restSpeed * restSpeed)
                {
                    Velocity = Vector3.Zero;
                    IsSimulating = false;
                    Position = next;
                    return true;
                }
            }
            else
            {
                // Wall or ceiling: kill the blocked axis and keep the chunk alive.
                if (Solid(volume, new Vector3(next.X, Position.Y, Position.Z)))
                    Velocity = new Vector3(0f, Velocity.Y, Velocity.Z);
                if (Solid(volume, new Vector3(Position.X, Position.Y, next.Z)))
                    Velocity = new Vector3(Velocity.X, Velocity.Y, 0f);
                if (Solid(volume, new Vector3(Position.X, next.Y, Position.Z)) && Velocity.Y > 0f)
                    Velocity = new Vector3(Velocity.X, -Velocity.Y * bounce, Velocity.Z);
                next = Position + Velocity * dt;
                if (Solid(volume, next))
                    next = Position;
            }
        }

        Position = next;
        _angle += _spinSpeed * dt;
        Rotation = Quaternion.CreateFromAxisAngle(_spinAxis, _angle);
        return Position.Y > -30f;
    }

    static bool Solid(DensityVolume volume, Vector3 point)
    {
        int x = (int)MathF.Floor(point.X);
        int y = (int)MathF.Floor(point.Y);
        int z = (int)MathF.Floor(point.Z);
        return volume.Get(x, y, z) > 0f;
    }

    static bool TrySupport(DensityVolume volume, Vector3 point, out float supportY)
    {
        supportY = point.Y;
        int x = (int)MathF.Floor(point.X);
        int z = (int)MathF.Floor(point.Z);
        int start = Math.Clamp((int)MathF.Floor(point.Y) + 2, 0, DensityVolume.Extent);
        for (int y = start; y >= 0; y--)
        {
            if (volume.Get(x, y, z) <= 0f)
                continue;
            supportY = y + 1.05f;
            return MathF.Abs(supportY - point.Y) <= 1.25f;
        }

        return false;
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

    public SampleAabb? Explode(DensityVolume volume, HemisphereSite site, int chunkCount = 48) =>
        Explode(volume, new[] { site }, chunkCount);

    public SampleAabb? Explode(DensityVolume volume, IReadOnlyList<HemisphereSite> sites, int chunkCount = 48)
    {
        var domes = new List<HemisphereSite>(sites.Count);
        foreach (HemisphereSite site in sites)
        {
            if (site.Radius > 0.05f)
                domes.Add(site);
        }

        if (domes.Count == 0)
            return null;

        List<Vector3>[] owned = Partition(volume, domes);
        bool any = false;
        foreach (List<Vector3> group in owned)
        {
            if (group.Count > 0)
                any = true;
        }

        if (!any)
            return null;

        var launches = new List<(Vector3 Origin, Vector3 Velocity, MeshData Mesh)>();
        for (int dome = 0; dome < domes.Count; dome++)
        {
            if (owned[dome].Count == 0)
                continue;

            HemisphereSite site = domes[dome];
            List<Vector3> seeds = PickSites(volume, site, owned[dome], chunkCount);
            ChunkLook[] looks = Vote(volume, owned[dome], seeds);
            var local = new List<(Vector3 Origin, Vector3 Velocity, MeshData Mesh)>();
            for (int i = 0; i < seeds.Count; i++)
            {
                MeshData? mesh = BuildCell(site, domes, seeds, i, looks[i]);
                if (mesh is null)
                    continue;

                Vector3 origin = seeds[i];
                local.Add((origin, Outward(volume, site, origin) * LaunchSpeed, mesh));
            }

            float hemisphere = 2f / 3f * MathF.PI * site.Radius * site.Radius * site.Radius;
            FitToHemisphere(local, MathF.Min(hemisphere, owned[dome].Count));
            launches.AddRange(local);
        }

        SampleAabb? bounds = null;
        foreach (HemisphereSite site in domes)
        {
            SampleAabb carved = Brush.CarveHemisphere(volume, site);
            bounds = bounds is null ? carved : Union(bounds.Value, carved);
        }

        for (int i = 0; i < launches.Count; i++)
            _chunks.Add(new DebrisChunk(launches[i].Mesh, launches[i].Origin, launches[i].Velocity, SpinAxis(i), SpinSpeed(i)));

        return bounds;
    }

    public void Tick(float dt, PhysicsFeature physics, DensityVolume volume)
    {
        for (int i = 0; i < _chunks.Count; i++)
            _chunks[i].Bind(physics);

        if (physics.IsActive)
            return;

        float step = Math.Clamp(dt, 0f, 0.05f);
        for (int i = _chunks.Count - 1; i >= 0; i--)
        {
            if (_chunks[i].Advance(step, volume))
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

    public void Clear()
    {
        foreach (DebrisChunk chunk in _chunks)
            chunk.Release();
        _chunks.Clear();
    }

    public void Dispose() => Clear();

    static List<Vector3>[] Partition(DensityVolume volume, List<HemisphereSite> domes)
    {
        int x0 = int.MaxValue;
        int y0 = int.MaxValue;
        int z0 = int.MaxValue;
        int x1 = int.MinValue;
        int y1 = int.MinValue;
        int z1 = int.MinValue;
        foreach (HemisphereSite site in domes)
        {
            float reach = site.Radius;
            x0 = Math.Min(x0, (int)MathF.Floor(site.Center.X - reach));
            y0 = Math.Min(y0, (int)MathF.Floor(site.Center.Y - reach));
            z0 = Math.Min(z0, (int)MathF.Floor(site.Center.Z - reach));
            x1 = Math.Max(x1, (int)MathF.Ceiling(site.Center.X + reach));
            y1 = Math.Max(y1, (int)MathF.Ceiling(site.Center.Y + reach));
            z1 = Math.Max(z1, (int)MathF.Ceiling(site.Center.Z + reach));
        }

        x0 = Math.Clamp(x0, 0, DensityVolume.Extent);
        y0 = Math.Clamp(y0, 0, DensityVolume.Extent);
        z0 = Math.Clamp(z0, 0, DensityVolume.Extent);
        x1 = Math.Clamp(x1, 0, DensityVolume.Extent);
        y1 = Math.Clamp(y1, 0, DensityVolume.Extent);
        z1 = Math.Clamp(z1, 0, DensityVolume.Extent);

        var groups = new List<Vector3>[domes.Count];
        for (int i = 0; i < groups.Length; i++)
            groups[i] = new List<Vector3>();

        for (int z = z0; z <= z1; z++)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (volume.Get(x, y, z) <= 0f)
                        continue;

                    var point = new Vector3(x, y, z);
                    int owner = -1;
                    float best = float.MaxValue;
                    for (int i = 0; i < domes.Count; i++)
                    {
                        if (!domes[i].Contains(point))
                            continue;
                        float distance = Vector3.DistanceSquared(point, domes[i].Center);
                        if (distance >= best)
                            continue;
                        best = distance;
                        owner = i;
                    }

                    if (owner >= 0)
                        groups[owner].Add(point);
                }
            }
        }

        return groups;
    }

    static SampleAabb Union(SampleAabb a, SampleAabb b) => new(
        Math.Min(a.X0, b.X0),
        Math.Min(a.Y0, b.Y0),
        Math.Min(a.Z0, b.Z0),
        Math.Max(a.X1, b.X1),
        Math.Max(a.Y1, b.Y1),
        Math.Max(a.Z1, b.Z1));

    static List<Vector3> PickSites(DensityVolume volume, HemisphereSite site, List<Vector3> solid, int chunkCount)
    {
        Vector3 center = site.Center;
        Vector3 axis = site.Axis.LengthSquared() < 1e-8f ? Vector3.UnitY : Vector3.Normalize(site.Axis);
        var candidates = new List<Vector3>(solid);
        int attempts = Math.Max(chunkCount * 16, 64);
        for (int i = 0; i < attempts; i++)
        {
            Vector3 point = SampleHemisphere(center, axis, site.Radius, i + 1);
            int x = (int)MathF.Round(point.X);
            int y = (int)MathF.Round(point.Y);
            int z = (int)MathF.Round(point.Z);
            if (volume.Get(x, y, z) <= 0f)
                continue;
            candidates.Add(point);
        }

        int wanted = Math.Clamp(chunkCount, 1, candidates.Count);
        var chosen = new List<Vector3>(wanted);
        var used = new bool[candidates.Count];
        int first = 0;
        float nearest = float.MaxValue;
        for (int i = 0; i < candidates.Count; i++)
        {
            float distance = Vector3.DistanceSquared(candidates[i], center);
            if (distance >= nearest)
                continue;
            nearest = distance;
            first = i;
        }

        chosen.Add(candidates[first]);
        used[first] = true;
        while (chosen.Count < wanted)
        {
            int best = -1;
            float bestDistance = -1f;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (used[i])
                    continue;

                float distance = float.MaxValue;
                foreach (Vector3 picked in chosen)
                    distance = MathF.Min(distance, Vector3.DistanceSquared(candidates[i], picked));
                if (distance <= bestDistance)
                    continue;
                bestDistance = distance;
                best = i;
            }

            if (best < 0)
                break;
            chosen.Add(candidates[best]);
            used[best] = true;
        }

        return chosen;
    }

    static Vector3 SampleHemisphere(Vector3 center, Vector3 axis, float radius, int index)
    {
        float along = Hash(index * 3 + 1) * 2f - 1f;
        float theta = Hash(index * 3 + 2) * MathF.Tau;
        float ring = MathF.Sqrt(MathF.Max(0f, 1f - along * along));
        var direction = new Vector3(ring * MathF.Cos(theta), along, ring * MathF.Sin(theta));
        if (Vector3.Dot(direction, axis) > 0f)
            direction = -direction;
        float distance = radius * MathF.Cbrt(Hash(index * 3 + 3)) * 0.96f;
        return center + direction * distance;
    }

    static ChunkLook[] Vote(DensityVolume volume, List<Vector3> solid, List<Vector3> sites)
    {
        var counts = new int[sites.Count * ChunkLook.KindCount];
        foreach (Vector3 point in solid)
        {
            int site = Nearest(point, sites);
            DebrisKind kind = KindAt(volume, point);
            counts[site * ChunkLook.KindCount + (int)kind]++;
        }

        var looks = new ChunkLook[sites.Count];
        for (int i = 0; i < sites.Count; i++)
        {
            int dirt = counts[i * ChunkLook.KindCount + (int)DebrisKind.Dirt];
            int rock = counts[i * ChunkLook.KindCount + (int)DebrisKind.Rock];
            int gold = counts[i * ChunkLook.KindCount + (int)DebrisKind.Gold];
            int silver = counts[i * ChunkLook.KindCount + (int)DebrisKind.Silver];
            int grass = counts[i * ChunkLook.KindCount + (int)DebrisKind.Grass];
            int coal = counts[i * ChunkLook.KindCount + (int)DebrisKind.Coal];
            int clay = counts[i * ChunkLook.KindCount + (int)DebrisKind.Clay];
            int crystal = counts[i * ChunkLook.KindCount + (int)DebrisKind.Crystal];
            DebrisKind kind = dirt + rock + gold + silver + grass + coal + clay + crystal == 0
                ? KindAt(volume, sites[i])
                : ChunkLook.Dominant(dirt, rock, gold, silver, grass, coal, clay, crystal);
            looks[i] = ChunkLook.For(kind);
        }

        return looks;
    }

    static int Nearest(Vector3 point, List<Vector3> sites)
    {
        int best = 0;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < sites.Count; i++)
        {
            float distance = Vector3.DistanceSquared(point, sites[i]);
            if (distance >= bestDistance)
                continue;
            bestDistance = distance;
            best = i;
        }

        return best;
    }

    static DebrisKind KindAt(DensityVolume volume, Vector3 point)
    {
        int x = (int)MathF.Round(point.X);
        int z = (int)MathF.Round(point.Z);
        if (!volume.TryGetGroundHeight(x, z, out float ground))
            return DebrisKind.Rock;

        float depth = ground - point.Y;
        OreKind ore = OreField.At(point, ground);
        if (ore == OreKind.Gold)
            return DebrisKind.Gold;
        if (ore == OreKind.Silver)
            return DebrisKind.Silver;
        if (ore == OreKind.Coal)
            return DebrisKind.Coal;
        if (ore == OreKind.Clay)
            return DebrisKind.Clay;
        if (ore == OreKind.Crystal)
            return DebrisKind.Crystal;
        if (depth < 0.55f)
            return DebrisKind.Grass;
        return depth < 2f ? DebrisKind.Dirt : DebrisKind.Rock;
    }

    static void FitToHemisphere(List<(Vector3 Origin, Vector3 Velocity, MeshData Mesh)> launches, float target)
    {
        float solid = 0f;
        float boxes = 0f;
        foreach ((Vector3 _, Vector3 _, MeshData mesh) in launches)
        {
            solid += MeshVolume(mesh);
            boxes += BoxVolume(mesh);
        }

        // The wedges are much bulkier than the material inside them. Fit the outer
        // boxes into the half sphere, and never let the solid material exceed it either.
        float measured = MathF.Max(solid, boxes);
        if (measured <= target || measured < 1e-4f)
            return;

        float scale = MathF.Cbrt(target / measured);
        foreach ((Vector3 _, Vector3 _, MeshData mesh) in launches)
            ScaleAboutCentroid(mesh, scale);
    }

    static float BoxVolume(MeshData mesh)
    {
        if (mesh.VertexCount == 0)
            return 0f;

        Vector3 min = new(float.MaxValue);
        Vector3 max = new(float.MinValue);
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            var point = new Vector3(mesh.Positions[i * 3], mesh.Positions[i * 3 + 1], mesh.Positions[i * 3 + 2]);
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        Vector3 size = max - min;
        return size.X * size.Y * size.Z;
    }

    static float MeshVolume(MeshData mesh)
    {
        double sum = 0;
        for (int i = 0; i < mesh.IndexCount; i += 3)
        {
            int a = mesh.Indices[i] * 3;
            int b = mesh.Indices[i + 1] * 3;
            int c = mesh.Indices[i + 2] * 3;
            var va = new Vector3(mesh.Positions[a], mesh.Positions[a + 1], mesh.Positions[a + 2]);
            var vb = new Vector3(mesh.Positions[b], mesh.Positions[b + 1], mesh.Positions[b + 2]);
            var vc = new Vector3(mesh.Positions[c], mesh.Positions[c + 1], mesh.Positions[c + 2]);
            sum += Vector3.Dot(va, Vector3.Cross(vb, vc));
        }

        return MathF.Abs((float)(sum / 6.0));
    }

    static void ScaleAboutCentroid(MeshData mesh, float scale)
    {
        Vector3 centroid = Vector3.Zero;
        int count = mesh.VertexCount;
        if (count == 0)
            return;

        for (int i = 0; i < count; i++)
        {
            centroid.X += mesh.Positions[i * 3];
            centroid.Y += mesh.Positions[i * 3 + 1];
            centroid.Z += mesh.Positions[i * 3 + 2];
        }

        centroid /= count;
        for (int i = 0; i < count; i++)
        {
            int p = i * 3;
            mesh.Positions[p] = centroid.X + (mesh.Positions[p] - centroid.X) * scale;
            mesh.Positions[p + 1] = centroid.Y + (mesh.Positions[p + 1] - centroid.Y) * scale;
            mesh.Positions[p + 2] = centroid.Z + (mesh.Positions[p + 2] - centroid.Z) * scale;
        }
    }

    static MeshData? BuildCell(HemisphereSite site, List<HemisphereSite> domes, List<Vector3> sites, int index, ChunkLook look)
    {
        Vector3 axis = site.Axis.LengthSquared() < 1e-8f ? Vector3.UnitY : Vector3.Normalize(site.Axis);
        ConvexCell cell = ConvexCell.FromBox(site.Center, site.Radius * 1.05f);
        if (!ClipHemisphere(cell, site.Center, axis, site.Radius))
            return null;

        foreach (HemisphereSite other in domes)
        {
            Vector3 away = other.Center - site.Center;
            if (away.LengthSquared() < 1e-4f)
                continue;
            if (!cell.Clip((site.Center + other.Center) * 0.5f, away))
                return null;
        }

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

        return cell.Build(origin, look);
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
