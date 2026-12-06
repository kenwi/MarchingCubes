using System.Diagnostics;
using System.Numerics;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Octree;
using MarchingCubes.Features.Terrain;

// The eye CameraFeature.PlaceInitial uses. The game seeds, then meshes from here
// before the first frame. GPU upload is left out so this runs without a window.
var spawn = new Vector3(72f, 188f, 84f);
const int Runs = 3;

var construct = MeasureConstruct();
var seed = MeasureSeed();
DensityVolume volume = seed.Volume;

var map = new SurfaceMap();
double rebuildFirst = Time(() => map.Rebuild(volume));
Stats rebuild = Repeat(() => map.Rebuild(volume));

var leaves = new List<OctreeLeaf>();
OctreeParams parameters = OctreeParams.Default;
double selectFirst = Time(() => OctreeSelector.Select(map, spawn, parameters, leaves));
Stats select = Repeat(() => OctreeSelector.Select(map, spawn, parameters, leaves));
int leafCount = leaves.Count;

var mesher = new MarchingCubesMesher();
int triangles = 0;
double meshFirst = Time(() => triangles = Polygonize(mesher, volume, leaves, parameters));
Stats mesh = Repeat(() => triangles = Polygonize(mesher, volume, leaves, parameters));

(int leafX, int leafY, int leafZ) = SurfaceLeaf(volume);
int fixedTriangles = 0;
double fixedFirst = Time(() => fixedTriangles = Triangles(mesher.Polygonize(
    volume, leafX, leafY, leafZ, 1, parameters.SkirtDepth, SkirtMask.None)));
Stats fixedLeaf = Repeat(() => fixedTriangles = Triangles(mesher.Polygonize(
    volume, leafX, leafY, leafZ, 1, parameters.SkirtDepth, SkirtMask.None)));

float sampleSink = 0f;
double sampleFirst = Time(() => sampleSink = Sample(volume, leafX, leafY, leafZ));
Stats sample = Repeat(() => sampleSink = Sample(volume, leafX, leafY, leafZ));

Stats edit = MeasureEdit();
Edit(volume, leafX, leafY, leafZ);
float editedSink = 0f;
double editedFirst = Time(() => editedSink = Sample(volume, leafX, leafY, leafZ));
Stats edited = Repeat(() => editedSink = Sample(volume, leafX, leafY, leafZ));

Console.WriteLine("MarchingCubes profile");
Console.WriteLine("first includes JIT; median is the steady time over {0} runs", Runs);
var far = new Vector3(700f, 140f, 680f);
StreamOrigin farStream = WorldStream.OriginFor(far);
volume.FocusHills(farStream.X, farStream.Z, WorldStream.Window + 1);
var farLeaves = new List<OctreeLeaf>();
double farSelectFirst = Time(() => OctreeSelector.Select(map, far, parameters, farLeaves, farStream));
Stats farSelect = Repeat(() => OctreeSelector.Select(map, far, parameters, farLeaves, farStream));

Line("extent_m", DensityVolume.Extent.ToString());
Line("stream_window_m", WorldStream.Window.ToString());
Line("stream_snap_m", WorldStream.Snap.ToString());
Line("stream_origin", $"{WorldStream.OriginFor(spawn).X},{WorldStream.OriginFor(spawn).Y},{WorldStream.OriginFor(spawn).Z}");
Line("construct_kib", Kib(construct));
Line("seed", Ms(seed.FirstMs, seed.MedianMs));
Line("seed_heap_kib", Kib(seed.Bytes));
Line("surface_rebuild", Ms(rebuildFirst, rebuild.MedianMs));
Line("select", Ms(selectFirst, select.MedianMs));
Line("leaves", leafCount.ToString());
Line("far_select", Ms(farSelectFirst, farSelect.MedianMs));
Line("far_leaves", farLeaves.Count.ToString());
Line("far_stream_origin", $"{farStream.X},{farStream.Y},{farStream.Z}");
Line("polygonize", Ms(meshFirst, mesh.MedianMs));
Line("triangles", triangles.ToString());
Line("ms_per_leaf", (leafCount == 0 ? 0 : mesh.MedianMs / leafCount).ToString("0.000"));
Line("remesh_budget", $"{RemeshBudget.Base}..{RemeshBudget.Max} (q16={RemeshBudget.ForQueue(16)})");
Line("spawn_cpu", Ms(rebuildFirst + selectFirst + meshFirst, rebuild.MedianMs + select.MedianMs + mesh.MedianMs));
Line("fixed_leaf", $"{leafX},{leafY},{leafZ}");
Line("fixed_leaf_tris", fixedTriangles.ToString());
Line("fixed_leaf_mesh", Ms(fixedFirst, fixedLeaf.MedianMs));
Line("sample_17_cubed", Ms(sampleFirst, sample.MedianMs));
Line("edit_8_cubed", Ms(edit.FirstOfLaterMs, edit.MedianMs));
Line("sample_after_edit", Ms(editedFirst, edited.MedianMs));
Line("sample_sink", sampleSink.ToString("0"));
Line("edited_sink", editedSink.ToString("0"));

static long MeasureConstruct()
{
    _ = new DensityVolume();
    long before = Heap();
    _ = new DensityVolume();
    return GC.GetTotalMemory(false) - before;
}

static SeedResult MeasureSeed()
{
    var firstVolume = new DensityVolume();
    double first = Time(() => firstVolume.SeedTerrain());
    var later = new List<double>(Runs);
    for (int i = 0; i < Runs; i++)
    {
        var volume = new DensityVolume();
        later.Add(Time(() => volume.SeedTerrain()));
    }

    long before = Heap();
    var held = new DensityVolume();
    held.SeedTerrain();
    long bytes = GC.GetTotalMemory(false) - before;
    return new SeedResult(held, first, Median(later), bytes);
}

static Stats MeasureEdit()
{
    var firstVolume = new DensityVolume();
    firstVolume.SeedTerrain();
    (int x, int y, int z) = SurfaceLeaf(firstVolume);
    double first = Time(() => Edit(firstVolume, x, y, z));

    var later = new List<double>(Runs);
    for (int i = 0; i < Runs; i++)
    {
        var volume = new DensityVolume();
        volume.SeedTerrain();
        later.Add(Time(() => Edit(volume, x, y, z)));
    }

    return new Stats(first, Median(later));
}

static int Polygonize(MarchingCubesMesher mesher, DensityVolume volume, List<OctreeLeaf> leaves, OctreeParams parameters)
{
    int triangles = 0;
    for (int i = 0; i < leaves.Count; i++)
    {
        OctreeLeaf leaf = leaves[i];
        triangles += Triangles(mesher.Polygonize(
            volume, leaf.X, leaf.Y, leaf.Z, leaf.Stride, parameters.SkirtDepth, leaf.Skirts));
    }

    return triangles;
}

static int Triangles(MeshData mesh) => mesh.IndexCount / 3;

static float Sample(DensityVolume volume, int originX, int originY, int originZ)
{
    float sink = 0f;
    for (int n = 0; n < 200; n++)
    {
        for (int z = 0; z <= 16; z++)
        {
            for (int y = 0; y <= 16; y++)
            {
                for (int x = 0; x <= 16; x++)
                    sink += volume.Get(originX + x, originY + y, originZ + z);
            }
        }
    }

    return sink;
}

static void Edit(DensityVolume volume, int originX, int originY, int originZ)
{
    for (int z = 0; z < 8; z++)
    {
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
                volume.Set(originX + x, originY + y, originZ + z, -4f);
        }
    }
}

static (int X, int Y, int Z) SurfaceLeaf(DensityVolume volume)
{
    const int x = 64;
    const int z = 80;
    int y = 96;
    if (volume.TryGetGroundHeight(x, z, out float ground))
        y = (int)MathF.Floor(ground) / 16 * 16;
    if (y < 0)
        y = 0;
    if (y + 16 > DensityVolume.Extent)
        y = DensityVolume.Extent - 16;
    return (x, y, z);
}

static Stats Repeat(Action action)
{
    var samples = new List<double>(Runs);
    for (int i = 0; i < Runs; i++)
        samples.Add(Time(action));
    return new Stats(samples[0], Median(samples));
}

static double Median(List<double> samples)
{
    samples.Sort();
    int mid = samples.Count / 2;
    if (samples.Count % 2 == 1)
        return samples[mid];
    return (samples[mid - 1] + samples[mid]) / 2.0;
}

static double Time(Action action)
{
    long start = Stopwatch.GetTimestamp();
    action();
    long end = Stopwatch.GetTimestamp();
    return (end - start) * 1000.0 / Stopwatch.Frequency;
}

static long Heap()
{
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
    return GC.GetTotalMemory(true);
}

static string Kib(long bytes) => (bytes / 1024.0).ToString("0.0");

static string Ms(double first, double median) =>
    $"first {first,8:0.00} ms   median {median,8:0.00} ms";

static void Line(string name, string value) =>
    Console.WriteLine($"{name,-20} {value}");

readonly record struct Stats(double FirstOfLaterMs, double MedianMs);

readonly record struct SeedResult(DensityVolume Volume, double FirstMs, double MedianMs, long Bytes);
