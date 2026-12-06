using System.Numerics;
using MarchingCubes.Features.Editing;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Octree;
using MarchingCubes.Features.Terrain;
using Xunit;

namespace MarchingCubes.Tests;

public class LandscapeTests
{
    [Fact]
    public void SeededWorldStoresOnlyEdits()
    {
        var volume = new DensityVolume();
        volume.SeedTerrain();
        Assert.Equal(0, volume.EditedChunkCount);
        float buried = volume.Get(200, 10, 200);
        Assert.True(buried > 0f);

        volume.Set(100, 100, 100, -4f);
        Assert.Equal(1, volume.EditedChunkCount);
        Assert.Equal(-4f, volume.Get(100, 100, 100));
        Assert.Equal(buried, volume.Get(200, 10, 200));
    }

    [Fact]
    public void FarFaceEditDoesNotThrow()
    {
        var volume = new DensityVolume();
        volume.SeedTerrain();
        int edge = DensityVolume.Extent;

        volume.Set(10, 100, edge, -4f);
        volume.Set(edge, 100, 10, -4f);
        volume.Set(10, edge, 10, -4f);
        volume.Set(edge, edge, edge, -4f);

        Assert.Equal(-4f, volume.Get(10, 100, edge));
        Assert.Equal(-4f, volume.Get(edge, 100, 10));
        Assert.Equal(-4f, volume.Get(10, edge, 10));
        Assert.Equal(-4f, volume.Get(edge, edge, edge));
    }

    [Fact]
    public void HillsContainASurface()
    {
        var volume = new DensityVolume();
        volume.SeedTerrain();
        var map = new SurfaceMap();
        map.Rebuild(volume);

        Assert.True(map.ContainsSurface(0, 0, 0, WorldStream.Window));
        int column = 96;
        volume.FocusHills(0, 0, WorldStream.Window + 1);
        int surface = 16;
        for (int y = 1; y < WorldStream.Window; y++)
        {
            if (volume.Get(column, y - 1, column) > 0 && volume.Get(column, y, column) <= 0)
                surface = y;
        }

        int originY = Math.Clamp(surface - 8, 0, WorldStream.Window - 16);
        MeshData mesh = new MarchingCubesMesher().Polygonize(volume, column - 8, originY, column - 8, 1, 0f, SkirtMask.None);
        Assert.True(mesh.IndexCount >= 3);
    }

    [Fact]
    public void SinglePositiveCornerEmitsOneTriangle()
    {
        var volume = new DensityVolume();
        volume.Set(0, 0, 0, 127);
        MeshData mesh = new MarchingCubesMesher().Polygonize(volume, 0, 0, 0, 1, 0f, SkirtMask.None);

        Assert.Equal(3, mesh.IndexCount);
        Assert.Equal(3, mesh.VertexCount);
    }

    [Fact]
    public void NarrowBandKeepsAFractionalSurfaceOffTheGrid()
    {
        var volume = new DensityVolume();
        const float surface = 40.35f;
        for (int z = 0; z < 20; z++)
        {
            for (int y = 0; y < 50; y++)
            {
                float value = (surface - y) * DensityVolume.DensityPerVoxel;
                for (int x = 0; x < 20; x++)
                    volume.Set(x, y, z, value);
            }
        }

        MeshData mesh = new MarchingCubesMesher().Polygonize(volume, 0, 32, 0, 1, 0f, SkirtMask.None);
        Assert.InRange(MeanY(mesh), 40.2f, 40.5f);
    }

    [Fact]
    public void PlaneStaysOnTheSameIsoSurfaceAtBothStrides()
    {
        var volume = new DensityVolume();
        volume.FillPlane(8f);
        var mesher = new MarchingCubesMesher();

        float fine = MeanY(mesher.Polygonize(volume, 0, 0, 0, 1, 0f, SkirtMask.None));
        float coarse = MeanY(mesher.Polygonize(volume, 0, 0, 0, 2, 0f, SkirtMask.None));

        Assert.InRange(fine, 7.5f, 8.5f);
        Assert.InRange(coarse, 7.5f, 8.5f);
    }

    [Fact]
    public void AdjacentNodesShareTheSeam()
    {
        var volume = new DensityVolume();
        volume.FillPlane(8f);
        var mesher = new MarchingCubesMesher();
        MeshData left = mesher.Polygonize(volume, 0, 0, 0, 1, 0f, SkirtMask.None);
        MeshData right = mesher.Polygonize(volume, 16, 0, 0, 1, 0f, SkirtMask.None);

        List<Vector3> leftSeam = Seam(left, 16f);
        List<Vector3> rightSeam = Seam(right, 16f);
        Assert.NotEmpty(leftSeam);
        Assert.Equal(leftSeam.Count, rightSeam.Count);
        for (int i = 0; i < leftSeam.Count; i++)
        {
            Assert.InRange(Vector3.Distance(leftSeam[i], rightSeam[i]), 0f, 0.02f);
        }
    }

    [Fact]
    public void LodKeepsNearLeavesFinerAndNeighborsWithinOneLevel()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        var map = new SurfaceMap();
        map.Rebuild(volume);

        var leaves = new List<OctreeLeaf>();
        var camera = new Vector3(2f, 40f, 2f);
        OctreeSelector.Select(map, camera, OctreeParams.Default, leaves);

        Assert.Contains(leaves, leaf => leaf.Size == 16 && CenterDistance(leaf, camera) < 30f);
        Assert.Contains(leaves, leaf => leaf.Size >= 32 && CenterDistance(leaf, camera) > 70f);
        AssertNeighbors(leaves);
    }

    [Fact]
    public void DisabledLodSelectsOnlyFinestLeaves()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        var map = new SurfaceMap();
        map.Rebuild(volume);

        var leaves = new List<OctreeLeaf>();
        OctreeSelector.Select(map, new Vector3(64f, 50f, 64f), OctreeParams.Default with { Enabled = false }, leaves);

        Assert.NotEmpty(leaves);
        Assert.All(leaves, leaf => Assert.Equal(16, leaf.Size));
    }

    [Fact]
    public void AddAndSubtractStayInsideTheRadiusAndDirtyOverlappingNodes()
    {
        var volume = new DensityVolume();
        var center = new Vector3(64f, 64f, 64f);
        Brush.Apply(volume, SculptTool.Add, center, 3f, 1f, 1f, 1f, center, Vector3.UnitY);

        Assert.True(volume.Get(64, 64, 64) > 0);
        Assert.Equal(0, volume.Get(64, 64, 70));

        var carved = new DensityVolume();
        carved.Set(64, 64, 64, 40);
        Brush.Apply(carved, SculptTool.Subtract, center, 3f, 1f, 1f, 1f, center, Vector3.UnitY);
        Assert.True(carved.Get(64, 64, 64) < 40);
        Assert.Equal(0, carved.Get(70, 64, 64));

        var residency = new NodeResidency();
        var near = new NodeKey(48, 48, 48, 16, 0, 0);
        var far = new NodeKey(0, 0, 0, 16, 0, 0);
        residency.Remember(near);
        residency.Remember(far);
        residency.MarkRegion(61, 61, 61, 67, 67, 67);

        Assert.True(residency.IsDirty(near));
        Assert.False(residency.IsDirty(far));
    }

    [Fact]
    public void HigherFalloffWeakensSamplesNearTheRim()
    {
        var hard = new DensityVolume();
        var soft = new DensityVolume();
        var center = new Vector3(20f, 20f, 20f);
        Brush.Apply(hard, SculptTool.Add, center, 6f, 1f, 0f, 1f, center, Vector3.UnitY);
        Brush.Apply(soft, SculptTool.Add, center, 6f, 1f, 1f, 1f, center, Vector3.UnitY);

        Assert.Equal(hard.Get(20, 20, 20), soft.Get(20, 20, 20));
        Assert.True(hard.Get(25, 20, 20) > soft.Get(25, 20, 20));
    }

    [Fact]
    public void SmallStrokesAccumulateAndLiftTheSurface()
    {
        var volume = new DensityVolume();
        volume.FillPlane(8f);
        var center = new Vector3(8f, 8f, 8f);
        Brush.Apply(volume, SculptTool.Add, center, 4f, 0.25f, 1f, 0.016f, center, Vector3.UnitY);
        float once = volume.Get(8, 8, 8);
        Brush.Apply(volume, SculptTool.Add, center, 4f, 0.25f, 1f, 0.016f, center, Vector3.UnitY);

        Assert.True(once > 0f);
        Assert.True(volume.Get(8, 8, 8) > once);
    }

    [Fact]
    public void SphereAndBoxStampSolidShapesImmediately()
    {
        var sphere = new DensityVolume();
        var center = new Vector3(30f, 30f, 30f);
        Brush.StampShape(sphere, SculptTool.Sphere, center, 4f, remove: false);

        Assert.True(sphere.Get(30, 30, 30) > 1f);
        Assert.True(sphere.Get(30, 30, 33) > 0f);
        Assert.Equal(0f, sphere.Get(30, 30, 40));

        Brush.StampShape(sphere, SculptTool.Sphere, center, 4f, remove: true);
        Assert.True(sphere.Get(30, 30, 30) <= 0f);

        var box = new DensityVolume();
        Brush.StampShape(box, SculptTool.Box, center, 4f, remove: false);
        Assert.True(box.Get(30, 30, 30) > 1f);
        Assert.True(box.Get(33, 30, 30) > 1f);
        Assert.Equal(0f, box.Get(36, 30, 30));
    }

    [Fact]
    public void SmoothSphereBlendsIntoANearbySurface()
    {
        var volume = new DensityVolume();
        volume.FillPlane(8f);
        Brush.StampShape(volume, SculptTool.Sphere, new Vector3(8f, 8f, 8f), 3f, remove: false);

        Assert.True(volume.Get(8, 10, 8) > 0f);
        Assert.True(volume.Get(10, 8, 8) > 0f);
        Assert.Equal(0f, volume.Get(8, 8, 20));
    }

    [Fact]
    public void CoveredFloorsStayRock()
    {
        var open = new DensityVolume();
        open.FillPlane(8f);
        MeshData openMesh = new MarchingCubesMesher().Polygonize(open, 0, 0, 0, 1, 0f, SkirtMask.None);

        var buried = new DensityVolume();
        buried.FillPlane(8f);
        for (int z = 0; z <= 16; z++)
        {
            for (int y = 14; y <= 20; y++)
            {
                for (int x = 0; x <= 16; x++)
                    buried.Set(x, y, z, (20f - y) * DensityVolume.DensityPerVoxel);
            }
        }

        MeshData cave = new MarchingCubesMesher().Polygonize(buried, 0, 0, 0, 1, 0f, SkirtMask.None);
        Assert.True(UpwardGreen(openMesh, 12f) > 120f);
        Assert.InRange(UpwardGreen(cave, 12f), 60f, 90f);
    }

    [Fact]
    public void DiggingShowsSoilThenRock()
    {
        MeshData shallow = CutFloor(cutY: 19);
        MeshData deep = CutFloor(cutY: 12);

        Assert.InRange(UpwardGreen(shallow, 30f), 60f, 90f);
        Assert.InRange(UpwardGreen(deep, 30f), 95f, 120f);
    }

    static MeshData CutFloor(int cutY)
    {
        var volume = new DensityVolume();
        volume.FillPlane(20f);
        int top = Math.Min(DensityVolume.Extent, cutY + 24);
        for (int z = 0; z <= 16; z++)
        {
            for (int y = cutY; y <= top; y++)
            {
                for (int x = 0; x <= 16; x++)
                    volume.Set(x, y, z, -80f);
            }
        }

        int originY = Math.Clamp((cutY - 2) / 16 * 16, 0, DensityVolume.Extent - 16);
        return new MarchingCubesMesher().Polygonize(volume, 0, originY, 0, 1, 0f, SkirtMask.None);
    }

    static float UpwardGreen(MeshData mesh, float maxY)
    {
        int count = 0;
        int green = 0;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            if (mesh.Positions[i * 3 + 1] >= maxY || mesh.Normals[i * 3 + 1] < 0.7f)
                continue;
            if (mesh.Colors[i * 4] > 170)
                continue;
            green += mesh.Colors[i * 4 + 1];
            count++;
        }

        Assert.True(count > 0);
        return green / (float)count;
    }

    static float MeanY(MeshData mesh)
    {
        Assert.True(mesh.VertexCount > 0);
        double sum = 0;
        for (int i = 0; i < mesh.VertexCount; i++)
            sum += mesh.Positions[i * 3 + 1];
        return (float)(sum / mesh.VertexCount);
    }

    static List<Vector3> Seam(MeshData mesh, float x)
    {
        var found = new List<Vector3>();
        var seen = new HashSet<(int X, int Y, int Z)>();
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            var p = new Vector3(mesh.Positions[i * 3], mesh.Positions[i * 3 + 1], mesh.Positions[i * 3 + 2]);
            if (MathF.Abs(p.X - x) > 0.02f)
                continue;
            var key = ((int)MathF.Round(p.X * 50f), (int)MathF.Round(p.Y * 50f), (int)MathF.Round(p.Z * 50f));
            if (seen.Add(key))
                found.Add(p);
        }

        found.Sort(static (a, b) =>
        {
            int y = a.Y.CompareTo(b.Y);
            return y != 0 ? y : a.Z.CompareTo(b.Z);
        });
        return found;
    }

    static float CenterDistance(OctreeLeaf leaf, Vector3 camera)
    {
        var center = new Vector3(leaf.X + leaf.Size * 0.5f, leaf.Y + leaf.Size * 0.5f, leaf.Z + leaf.Size * 0.5f);
        return Vector3.Distance(center, camera);
    }

    static void AssertNeighbors(List<OctreeLeaf> leaves)
    {
        for (int i = 0; i < leaves.Count; i++)
        {
            for (int j = i + 1; j < leaves.Count; j++)
            {
                if (!ShareFace(leaves[i], leaves[j]))
                    continue;
                int a = leaves[i].Size;
                int b = leaves[j].Size;
                int ratio = Math.Max(a, b) / Math.Min(a, b);
                Assert.True(ratio <= 2, $"Neighbor sizes {a} and {b} differ by more than one level.");
            }
        }
    }

    static bool ShareFace(OctreeLeaf a, OctreeLeaf b)
    {
        bool touchX = a.X + a.Size == b.X || b.X + b.Size == a.X;
        bool touchY = a.Y + a.Size == b.Y || b.Y + b.Size == a.Y;
        bool touchZ = a.Z + a.Size == b.Z || b.Z + b.Size == a.Z;
        bool overlapX = a.X < b.X + b.Size && b.X < a.X + a.Size;
        bool overlapY = a.Y < b.Y + b.Size && b.Y < a.Y + a.Size;
        bool overlapZ = a.Z < b.Z + b.Size && b.Z < a.Z + a.Size;
        int touches = (touchX ? 1 : 0) + (touchY ? 1 : 0) + (touchZ ? 1 : 0);
        return touches == 1 && (!touchX || true) && (touchX ? overlapY && overlapZ : touchY ? overlapX && overlapZ : overlapX && overlapY);
    }
}
