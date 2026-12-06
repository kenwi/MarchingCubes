using System.Numerics;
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
        queue.Add(ghost);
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
        queue.Add(ghost);
        queue.Add(live);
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
        queue.Add(ghost);
        queue.Add(live);
        queued.Add(ghost);
        queued.Add(live);

        Invoke(octree, "EvictHidden", skirt);

        Assert.Equal(new[] { live }, queue.ToArray());
        Assert.False(meshes.ContainsKey(ghost));
    }

    [Fact]
    public void RemeshBudgetGrowsWithQueueDepth()
    {
        Assert.Equal(RemeshBudget.Base, RemeshBudget.ForQueue(0));
        Assert.Equal(RemeshBudget.Base, RemeshBudget.ForQueue(3));
        Assert.Equal(6, RemeshBudget.ForQueue(8));
        Assert.Equal(8, RemeshBudget.ForQueue(16));
        Assert.Equal(RemeshBudget.Max, RemeshBudget.ForQueue(40));
        Assert.Equal(RemeshBudget.Max, RemeshBudget.ForQueue(100));
    }

    [Fact]
    public void RemeshQueueOrdersCloserLeavesBeforeFartherOnes()
    {
        using var octree = new OctreeFeature();
        var queue = QueueOf(octree);
        byte skirt = octree.Params.SkirtQuantized;
        var near = new NodeKey(0, 0, 0, 16, 0, skirt);
        var far = new NodeKey(64, 0, 64, 16, 0, skirt);
        queue.Add(far);
        queue.Add(near);

        Prioritize(octree, new Vector3(2f, 2f, 2f), brush: null);

        Assert.Equal(new[] { near, far }, queue.ToArray());
    }

    [Fact]
    public void RemeshQueuePrefersLeafUnderBrush()
    {
        using var octree = new OctreeFeature();
        var queue = QueueOf(octree);
        byte skirt = octree.Params.SkirtQuantized;
        var near = new NodeKey(0, 0, 0, 16, 0, skirt);
        var brushLeaf = new NodeKey(48, 0, 48, 16, 0, skirt);
        queue.Add(near);
        queue.Add(brushLeaf);

        var camera = new Vector3(2f, 2f, 2f);
        var brush = new Vector3(50f, 4f, 50f);
        Prioritize(octree, camera, brush);

        Assert.Equal(brushLeaf, queue[0]);
        Assert.Equal(near, queue[1]);
    }

    [Fact]
    public void DrainStopsAtAdaptiveBudget()
    {
        using var octree = new OctreeFeature();
        Set(octree, "_volume", new DensityVolume());
        var queue = QueueOf(octree);
        var queued = QueuedOf(octree);
        var leaves = LeavesOf(octree);
        byte skirt = octree.Params.SkirtQuantized;
        for (int i = 0; i < 16; i++)
        {
            var leaf = new OctreeLeaf(i * 16, 0, 0, 16, 1, SkirtMask.None);
            leaves.Add(leaf);
            NodeKey key = leaf.Key(skirt);
            queue.Add(key);
            queued.Add(key);
        }

        int budget = RemeshBudget.ForQueue(queue.Count);
        Drain(octree, budget);

        Assert.Equal(8, budget);
        Assert.Equal(16 - budget, queue.Count);
    }

    static bool Remesh(OctreeFeature octree)
    {
        MethodInfo method = typeof(OctreeFeature).GetMethod("RemeshOne", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (bool)method.Invoke(octree, null)!;
    }

    static void Prioritize(OctreeFeature octree, Vector3 camera, Vector3? brush)
    {
        MethodInfo method = typeof(OctreeFeature).GetMethod("Prioritize", BindingFlags.Instance | BindingFlags.NonPublic)!;
        method.Invoke(octree, [camera, brush]);
    }

    static void Drain(OctreeFeature octree, int budget)
    {
        MethodInfo method = typeof(OctreeFeature).GetMethod("Drain", BindingFlags.Instance | BindingFlags.NonPublic)!;
        method.Invoke(octree, [budget]);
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

    static List<NodeKey> QueueOf(OctreeFeature octree) =>
        (List<NodeKey>)typeof(OctreeFeature).GetField("_queue", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(octree)!;

    static HashSet<NodeKey> QueuedOf(OctreeFeature octree) =>
        (HashSet<NodeKey>)typeof(OctreeFeature).GetField("_queued", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(octree)!;

    static List<OctreeLeaf> LeavesOf(OctreeFeature octree) =>
        (List<OctreeLeaf>)typeof(OctreeFeature).GetField("_leaves", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(octree)!;

    static Dictionary<NodeKey, GpuMesh> MeshesOf(OctreeFeature octree) =>
        (Dictionary<NodeKey, GpuMesh>)typeof(OctreeFeature).GetField("_meshes", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(octree)!;
}
