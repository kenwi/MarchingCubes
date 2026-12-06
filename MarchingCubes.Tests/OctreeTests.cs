using System.Reflection;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Octree;
using MarchingCubes.Features.Terrain;
using Xunit;

namespace MarchingCubes.Tests;

public class OctreeTests
{
    [Fact]
    public void MissingLeafDoesNotCountAsARemesh()
    {
        using var octree = new OctreeFeature();
        Set(octree, "_volume", new DensityVolume());
        var queue = QueueOf(octree);
        var queued = QueuedOf(octree);
        byte skirt = octree.Params.SkirtQuantized;
        var ghost = new NodeKey(32, 0, 0, 16, 0, skirt);
        queue.Enqueue(ghost);
        queued.Add(ghost);

        Assert.False(Remesh(octree));
        Assert.Empty(queue);
    }

    [Fact]
    public void MissingLeafIsSkippedBeforeARealLeaf()
    {
        using var octree = new OctreeFeature();
        Set(octree, "_volume", new DensityVolume());
        var queue = QueueOf(octree);
        var queued = QueuedOf(octree);
        var leaves = LeavesOf(octree);
        byte skirt = octree.Params.SkirtQuantized;
        var liveLeaf = new OctreeLeaf(0, 0, 0, 16, 1, SkirtMask.None);
        NodeKey live = liveLeaf.Key(skirt);
        var ghost = new NodeKey(32, 0, 0, 16, 0, skirt);
        leaves.Add(liveLeaf);
        queue.Enqueue(ghost);
        queue.Enqueue(live);
        queued.Add(ghost);
        queued.Add(live);

        Assert.True(Remesh(octree));
        Assert.Empty(queue);
        Assert.True(MeshesOf(octree).ContainsKey(live));
    }

    [Fact]
    public void EvictingALeafDropsItFromTheRemeshQueue()
    {
        using var octree = new OctreeFeature();
        var queue = QueueOf(octree);
        var queued = QueuedOf(octree);
        var leaves = LeavesOf(octree);
        var meshes = MeshesOf(octree);
        byte skirt = octree.Params.SkirtQuantized;
        var liveLeaf = new OctreeLeaf(0, 0, 0, 16, 1, SkirtMask.None);
        NodeKey live = liveLeaf.Key(skirt);
        var ghost = new NodeKey(32, 0, 0, 16, 0, skirt);
        leaves.Add(liveLeaf);
        meshes.Add(ghost, new GpuMesh());
        queue.Enqueue(ghost);
        queue.Enqueue(live);
        queued.Add(ghost);
        queued.Add(live);

        Invoke(octree, "EvictHidden", skirt);

        Assert.Equal(new[] { live }, queue.ToArray());
        Assert.False(meshes.ContainsKey(ghost));
    }

    static bool Remesh(OctreeFeature octree)
    {
        MethodInfo method = typeof(OctreeFeature).GetMethod("RemeshOne", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (bool)method.Invoke(octree, null)!;
    }

    static void Invoke(OctreeFeature octree, string name, byte skirt)
    {
        MethodInfo method = typeof(OctreeFeature).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        method.Invoke(octree, [skirt]);
    }

    static void Set(OctreeFeature octree, string name, object value)
    {
        FieldInfo field = typeof(OctreeFeature).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        field.SetValue(octree, value);
    }

    static Queue<NodeKey> QueueOf(OctreeFeature octree) =>
        (Queue<NodeKey>)typeof(OctreeFeature).GetField("_queue", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(octree)!;

    static HashSet<NodeKey> QueuedOf(OctreeFeature octree) =>
        (HashSet<NodeKey>)typeof(OctreeFeature).GetField("_queued", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(octree)!;

    static List<OctreeLeaf> LeavesOf(OctreeFeature octree) =>
        (List<OctreeLeaf>)typeof(OctreeFeature).GetField("_leaves", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(octree)!;

    static Dictionary<NodeKey, GpuMesh> MeshesOf(OctreeFeature octree) =>
        (Dictionary<NodeKey, GpuMesh>)typeof(OctreeFeature).GetField("_meshes", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(octree)!;
}
