using System.Numerics;
using Box3D;
using Box3D.Interop;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Terrain;

namespace MarchingCubes.Features.Physics;

/// <summary>
/// Box3D world for the landscape. Terrain near the player is cooked into static
/// triangle meshes, and the first-person body moves as a capsule against them.
/// The browser host has no native library, so <see cref="IsActive"/> stays false there.
/// </summary>
public sealed class PhysicsFeature : IDisposable
{
    public const float BodyHeight = 1.7f;
    public const float BodyRadius = 0.32f;
    public const float WalkableNormalMinY = 0.5f;
    public const float StepHeight = 0.55f;
    const float MaxResolveUp = 0.12f;
    const float GroundSnap = 0.45f;
    const float StepProbeSkin = 0.08f;
    const int Chunk = MarchingCubesMesher.Cells;
    const float HorizontalReach = 24f;
    const float VerticalReach = 40f;

    readonly MarchingCubesMesher _mesher = new();
    readonly Dictionary<ChunkKey, CollisionChunk> _chunks = new();
    readonly HashSet<ChunkKey> _dirty = new();
    readonly List<ChunkKey> _scratch = new();
    readonly List<Box3DBody> _debris = new();
    readonly List<Vector3> _hullPoints = new();

    Box3DWorld? _world;
    B3QueryFilter _filter;
    B3Capsule _capsule;
    DensityVolume? _volume;

    public bool IsActive => _world is not null;

    public void Load(bool browser, DensityVolume volume)
    {
        _volume = volume;
        if (browser)
            return;

        try
        {
            _world = new Box3DWorld(new B3Vec3(0f, -9.8f, 0f));
            _world.EnableSleeping(true);
            _filter = Box3DWorld.DefaultQueryFilter();
            _capsule = MakeCapsule(BodyHeight, BodyRadius);
            if (!_world.IsValid)
            {
                _world.Dispose();
                _world = null;
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or TypeInitializationException)
        {
            _world?.Dispose();
            _world = null;
        }
    }

    public void ClearDebris()
    {
        foreach (Box3DBody body in _debris)
        {
            if (body.IsValid)
                body.Destroy();
        }

        _debris.Clear();
    }

    public void DiscardTerrain()
    {
        foreach (CollisionChunk chunk in _chunks.Values)
            chunk.Destroy();
        _chunks.Clear();
        _dirty.Clear();
    }

    public void MarkEdited(int x0, int y0, int z0, int x1, int y1, int z1)
    {
        if (!IsActive)
            return;

        int maxOrigin = DensityVolume.Extent - Chunk;
        int minX = Math.Clamp(x0 / Chunk * Chunk, 0, maxOrigin);
        int minY = Math.Clamp(y0 / Chunk * Chunk, 0, maxOrigin);
        int minZ = Math.Clamp(z0 / Chunk * Chunk, 0, maxOrigin);
        int maxX = Math.Clamp(x1 / Chunk * Chunk, 0, maxOrigin);
        int maxY = Math.Clamp(y1 / Chunk * Chunk, 0, maxOrigin);
        int maxZ = Math.Clamp(z1 / Chunk * Chunk, 0, maxOrigin);
        for (int z = minZ; z <= maxZ; z += Chunk)
        {
            for (int y = minY; y <= maxY; y += Chunk)
            {
                for (int x = minX; x <= maxX; x += Chunk)
                    _dirty.Add(new ChunkKey(x, y, z));
            }
        }
    }

    public void Prepare(Vector3 feet)
    {
        if (_world is null || _volume is null)
            return;

        int maxOrigin = DensityVolume.Extent - Chunk;
        int x0 = Origin(feet.X - HorizontalReach, maxOrigin);
        int x1 = Origin(feet.X + HorizontalReach, maxOrigin);
        int y0 = Origin(feet.Y - VerticalReach, maxOrigin);
        int y1 = Origin(feet.Y + BodyHeight + 4f, maxOrigin);
        int z0 = Origin(feet.Z - HorizontalReach, maxOrigin);
        int z1 = Origin(feet.Z + HorizontalReach, maxOrigin);

        for (int z = z0; z <= z1; z += Chunk)
        {
            for (int y = y0; y <= y1; y += Chunk)
            {
                for (int x = x0; x <= x1; x += Chunk)
                {
                    var key = new ChunkKey(x, y, z);
                    if (_dirty.Remove(key) || !_chunks.ContainsKey(key))
                        Build(key);
                }
            }
        }

        _scratch.Clear();
        foreach (ChunkKey key in _chunks.Keys)
        {
            if (key.X < x0 || key.X > x1 || key.Y < y0 || key.Y > y1 || key.Z < z0 || key.Z > z1)
                _scratch.Add(key);
        }

        for (int i = 0; i < _scratch.Count; i++)
        {
            ChunkKey key = _scratch[i];
            _chunks[key].Destroy();
            _chunks.Remove(key);
        }
    }

    public bool TryMove(
        Vector3 feet,
        Vector3 velocity,
        float dt,
        out Vector3 newFeet,
        out Vector3 newVelocity,
        out bool grounded)
    {
        newFeet = feet;
        newVelocity = velocity;
        grounded = false;
        if (_world is null)
            return false;

        Prepare(feet);
        var origin = new B3Pos(feet.X, feet.Y, feet.Z);
        float vx = velocity.X;
        float vy = velocity.Y;
        float vz = velocity.Z;
        B3Capsule capsule = _capsule;

        var horiz = new B3Vec3(vx * dt, 0f, vz * dt);
        if (horiz.X != 0f || horiz.Z != 0f)
        {
            float fraction = _world.CastMover(origin, in capsule, horiz, _filter);
            if (fraction < 1f && TryStepUp(origin, horiz, fraction, out B3Pos stepped))
                origin = stepped;
            else
            {
                origin = new B3Pos(
                    origin.X + horiz.X * fraction,
                    origin.Y + horiz.Y * fraction,
                    origin.Z + horiz.Z * fraction);
            }
        }

        Span<B3PlaneResult> contacts = stackalloc B3PlaneResult[16];
        Span<B3CollisionPlane> planes = stackalloc B3CollisionPlane[16];
        int contactCount = _world.CollideMover(origin, in capsule, _filter, contacts);
        int planeCount = BuildPlanes(contacts[..contactCount], planes, flattenSteep: true);
        if (planeCount > 0)
        {
            B3PlaneSolverResult solved = Box3DMover.SolvePlanes(default, planes[..planeCount]);
            float stepY = Math.Clamp(solved.Delta.Y, 0f, MaxResolveUp);
            origin = new B3Pos(origin.X + solved.Delta.X, origin.Y + stepY, origin.Z + solved.Delta.Z);
            B3Vec3 clipped = Box3DMover.ClipVector(new B3Vec3(vx, 0f, vz), planes[..planeCount]);
            vx = clipped.X;
            vz = clipped.Z;
        }

        var vert = new B3Vec3(0f, vy * dt, 0f);
        if (vert.Y != 0f)
        {
            float fraction = _world.CastMover(origin, in capsule, vert, _filter);
            origin = new B3Pos(
                origin.X + vert.X * fraction,
                origin.Y + vert.Y * fraction,
                origin.Z + vert.Z * fraction);
            if (fraction < 1f && vy < 0f)
                grounded = true;
        }

        contactCount = _world.CollideMover(origin, in capsule, _filter, contacts);
        planeCount = BuildPlanes(contacts[..contactCount], planes, flattenSteep: false);
        if (planeCount > 0)
        {
            B3PlaneSolverResult solved = Box3DMover.SolvePlanes(default, planes[..planeCount]);
            float dy = Math.Min(solved.Delta.Y, MaxResolveUp);
            origin = new B3Pos(origin.X + solved.Delta.X, origin.Y + dy, origin.Z + solved.Delta.Z);
            B3Vec3 clipped = Box3DMover.ClipVector(new B3Vec3(vx, vy, vz), planes[..planeCount]);
            vx = clipped.X;
            vy = clipped.Y;
            vz = clipped.Z;
            if (vy > 0f && !HasWalkableContact(contacts[..contactCount]))
                vy = 0f;
            if (vy <= 0.01f && HasWalkableContact(contacts[..contactCount]))
                grounded = true;
        }

        // Keep the feet stuck to walkable ground after horizontal moves (downhill
        // especially). Marking grounded without snapping left a visible float gap.
        if (!grounded && vy <= 0.05f)
        {
            float probe = _world.CastMover(origin, in capsule, new B3Vec3(0f, -GroundSnap, 0f), _filter);
            if (probe < 1f)
            {
                origin = new B3Pos(origin.X, origin.Y - GroundSnap * probe, origin.Z);
                grounded = true;
                if (vy < 0f)
                    vy = 0f;
            }
        }

        newFeet = new Vector3((float)origin.X, (float)origin.Y, (float)origin.Z);
        newVelocity = new Vector3(vx, vy, vz);
        return true;
    }

    public void Step(float dt)
    {
        if (_world is null)
            return;

        float step = Math.Clamp(dt, 0f, 0.05f);
        if (step > 0f)
            _world.Step(step, 4);
    }

    public bool TryAddDebris(MeshData mesh, Vector3 position, Vector3 linearVelocity, Vector3 angularVelocity, out int id)
    {
        id = -1;
        if (_world is null || !CollectHull(mesh))
            return false;

        Vector3 spawn = position;
        float speedSq = linearVelocity.LengthSquared();
        if (speedSq > 1e-4f)
            spawn += linearVelocity / MathF.Sqrt(speedSq) * 0.2f;

        var def = B3Api.b3DefaultBodyDef();
        def.Type = B3BodyType.Dynamic;
        def.Position = new B3Pos(spawn.X, spawn.Y, spawn.Z);
        def.Rotation = B3Quat.Identity;
        def.LinearVelocity = new B3Vec3(linearVelocity.X, linearVelocity.Y, linearVelocity.Z);
        def.AngularVelocity = new B3Vec3(angularVelocity.X, angularVelocity.Y, angularVelocity.Z);
        def.EnableSleep = 1;
        def.IsAwake = 1;
        def.IsEnabled = 1;
        Box3DBody body = _world.CreateBody(in def);
        if (!body.IsValid)
            return false;

        var shape = B3Api.b3DefaultShapeDef();
        shape.Density = 1.5f;
        shape.UpdateBodyMass = 1;
        shape.BaseMaterial.Friction = 0.8f;
        shape.BaseMaterial.Restitution = 0.05f;
        var points = new B3Vec3[_hullPoints.Count];
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 point = _hullPoints[i];
            points[i] = new B3Vec3(point.X, point.Y, point.Z);
        }

        if (!body.AddHull(points, in shape).IsValid)
        {
            body.Destroy();
            return false;
        }

        id = _debris.Count;
        _debris.Add(body);
        return true;
    }

    public bool TryGetDebrisPose(int id, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.Identity;
        if ((uint)id >= (uint)_debris.Count || !_debris[id].IsValid)
            return false;

        B3Pos p = _debris[id].Position;
        B3Quat q = _debris[id].Rotation;
        position = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
        rotation = new Quaternion(q.V.X, q.V.Y, q.V.Z, q.S);
        return true;
    }

    public bool IsDebrisAwake(int id)
    {
        if ((uint)id >= (uint)_debris.Count || !_debris[id].IsValid)
            return false;
        return _debris[id].IsAwake;
    }

    public void Dispose()
    {
        ClearDebris();
        foreach (CollisionChunk chunk in _chunks.Values)
            chunk.Destroy();
        _chunks.Clear();
        _dirty.Clear();
        _world?.Dispose();
        _world = null;
    }

    bool CollectHull(MeshData mesh)
    {
        _hullPoints.Clear();
        int count = Math.Min(mesh.VertexCount, 255);
        for (int i = 0; i < count; i++)
        {
            int p = i * 3;
            var point = new Vector3(mesh.Positions[p], mesh.Positions[p + 1], mesh.Positions[p + 2]);
            bool seen = false;
            for (int j = 0; j < _hullPoints.Count; j++)
            {
                if (Vector3.DistanceSquared(_hullPoints[j], point) > 1e-4f)
                    continue;
                seen = true;
                break;
            }

            if (!seen)
                _hullPoints.Add(point);
            if (_hullPoints.Count == 64)
                break;
        }

        return _hullPoints.Count >= 4;
    }

    void Build(ChunkKey key)
    {
        if (_chunks.TryGetValue(key, out CollisionChunk? existing))
        {
            existing.Destroy();
            _chunks.Remove(key);
        }

        if (_world is null || _volume is null)
            return;

        MeshData data = _mesher.Polygonize(_volume, key.X, key.Y, key.Z, 1, 0f, SkirtMask.None);
        if (data.IndexCount < 3)
        {
            _chunks[key] = new CollisionChunk();
            return;
        }

        var vertices = new B3Vec3[data.VertexCount];
        for (int i = 0; i < data.VertexCount; i++)
        {
            int p = i * 3;
            vertices[i] = new B3Vec3(data.Positions[p], data.Positions[p + 1], data.Positions[p + 2]);
        }

        var indices = new int[data.IndexCount];
        for (int i = 0; i < data.IndexCount; i++)
            indices[i] = data.Indices[i];

        Box3DMesh mesh = Box3DMesh.Create(vertices, indices, weldVertices: true, identifyEdges: true);
        Box3DBody body = _world.CreateStaticBody(B3Pos.Zero);
        body.AddMesh(mesh, new B3Vec3(1f, 1f, 1f));
        _chunks[key] = new CollisionChunk { Mesh = mesh, Body = body, HasBody = true };
    }

    bool TryStepUp(B3Pos origin, B3Vec3 horiz, float blockedFraction, out B3Pos stepped)
    {
        stepped = origin;
        if (_world is null)
            return false;

        B3Capsule capsule = _capsule;
        float up = _world.CastMover(origin, in capsule, new B3Vec3(0f, StepHeight, 0f), _filter);
        if (up <= 0f)
            return false;

        float lift = StepHeight * up;
        var lifted = new B3Pos(origin.X, origin.Y + lift, origin.Z);
        float advancedFraction = _world.CastMover(lifted, in capsule, horiz, _filter);
        if (advancedFraction <= blockedFraction + 1e-3f)
            return false;

        var advanced = new B3Pos(
            lifted.X + horiz.X * advancedFraction,
            lifted.Y + horiz.Y * advancedFraction,
            lifted.Z + horiz.Z * advancedFraction);
        float drop = lift + StepProbeSkin;
        float dropFraction = _world.CastMover(advanced, in capsule, new B3Vec3(0f, -drop, 0f), _filter);
        if (dropFraction >= 1f)
            return false;

        var landed = new B3Pos(advanced.X, advanced.Y - drop * dropFraction, advanced.Z);
        float rise = (float)(landed.Y - origin.Y);
        if (rise > StepHeight + 1e-3f || rise < -StepProbeSkin)
            return false;

        stepped = landed;
        return true;
    }

    static int BuildPlanes(ReadOnlySpan<B3PlaneResult> contacts, Span<B3CollisionPlane> planes, bool flattenSteep)
    {
        int count = 0;
        for (int i = 0; i < contacts.Length && count < planes.Length; i++)
        {
            B3Plane plane = contacts[i].Plane;
            B3Vec3 normal = plane.Normal;
            if (normal.Y >= WalkableNormalMinY)
            {
                // Support the body from below. Keeping the real slope here turns
                // each depenetration into a downhill shove, so standing still slides.
                // CollideMover planes are relative to the feet origin: Offset is the
                // separation along the contact normal. Redirect the push straight up
                // but keep that separation - using the contact point as Offset invents
                // fake penetration and micro-jumps on slopes.
                plane = new B3Plane
                {
                    Normal = new B3Vec3(0f, 1f, 0f),
                    Offset = plane.Offset,
                };
            }
            else if (flattenSteep && normal.Y > -WalkableNormalMinY)
            {
                float xz = MathF.Sqrt(normal.X * normal.X + normal.Z * normal.Z);
                if (xz < 1e-4f)
                    continue;

                var flat = new B3Vec3(normal.X / xz, 0f, normal.Z / xz);
                plane = new B3Plane
                {
                    Normal = flat,
                    Offset = plane.Offset,
                };
            }

            planes[count++] = new B3CollisionPlane
            {
                Plane = plane,
                PushLimit = float.MaxValue,
                Push = 0f,
                ClipVelocity = 1,
            };
        }

        return count;
    }

    static bool HasWalkableContact(ReadOnlySpan<B3PlaneResult> contacts)
    {
        for (int i = 0; i < contacts.Length; i++)
        {
            if (contacts[i].Plane.Normal.Y >= WalkableNormalMinY)
                return true;
        }

        return false;
    }

    static B3Capsule MakeCapsule(float height, float radius)
    {
        float r = MathF.Min(radius, height * 0.45f);
        return new B3Capsule
        {
            Center1 = new B3Vec3(0f, r, 0f),
            Center2 = new B3Vec3(0f, height - r, 0f),
            Radius = r,
        };
    }

    static int Origin(float value, int maxOrigin)
    {
        int origin = (int)MathF.Floor(value / Chunk) * Chunk;
        return Math.Clamp(origin, 0, maxOrigin);
    }

    readonly record struct ChunkKey(int X, int Y, int Z);

    sealed class CollisionChunk
    {
        public Box3DMesh? Mesh;
        public Box3DBody Body;
        public bool HasBody;

        public void Destroy()
        {
            if (HasBody)
                Body.Destroy();
            Mesh?.Dispose();
            HasBody = false;
            Mesh = null;
        }
    }
}
