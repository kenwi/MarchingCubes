using System.Numerics;
using MarchingCubes.Features.Debris;
using MarchingCubes.Features.Editing;
using MarchingCubes.Features.Terrain;
using Xunit;

namespace MarchingCubes.Tests;

public class UndoRedoTests
{
    [Fact]
    public void BrushStrokeUndoesAndRedoesAsOneStep()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        var history = new EditHistory();
        var center = new Vector3(40f, 40f, 40f);

        float before = volume.Get(40, 40, 40);
        history.Begin(volume);
        history.Remember(volume, Brush.BrushBounds(center, 4f));
        Brush.Apply(volume, SculptTool.Add, center, 4f, 1f, 1f, 0.05f, center, Vector3.UnitY);
        history.Remember(volume, Brush.BrushBounds(center + new Vector3(1f, 0f, 0f), 4f));
        Brush.Apply(volume, SculptTool.Add, center + new Vector3(1f, 0f, 0f), 4f, 1f, 1f, 0.05f, center, Vector3.UnitY);
        Assert.True(history.Commit(volume));

        float after = volume.Get(40, 40, 40);
        Assert.True(after > before);
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Equal(1, history.Count);

        Assert.NotNull(history.Undo(volume));
        Assert.Equal(before, volume.Get(40, 40, 40));
        Assert.False(history.CanUndo);
        Assert.True(history.CanRedo);

        Assert.NotNull(history.Redo(volume));
        Assert.Equal(after, volume.Get(40, 40, 40));
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void StampUndoesSparseChunkBackToSeed()
    {
        var volume = new DensityVolume();
        volume.SeedTerrain();
        Assert.Equal(0, volume.EditedChunkCount);

        var history = new EditHistory();
        var center = new Vector3(128f, 110f, 128f);
        history.Begin(volume);
        history.Remember(volume, Brush.StampBounds(SculptTool.Sphere, center, 5f));
        Brush.StampShape(volume, SculptTool.Sphere, center, 5f, remove: true);
        Assert.True(history.Commit(volume));
        Assert.True(volume.EditedChunkCount > 0);

        float carved = volume.Get(128, 110, 128);
        Assert.NotNull(history.Undo(volume));
        Assert.Equal(0, volume.EditedChunkCount);
        Assert.True(volume.Get(128, 110, 128) > carved);

        Assert.NotNull(history.Redo(volume));
        Assert.Equal(carved, volume.Get(128, 110, 128));
        Assert.True(volume.EditedChunkCount > 0);
    }

    [Fact]
    public void BlastUndoesCarvedDensity()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        var site = new HemisphereSite(new Vector3(30f, 40f, 30f), Vector3.UnitY, 4f);
        float before = volume.Get(30, 38, 30);

        var history = new EditHistory();
        history.Begin(volume);
        history.Remember(volume, Brush.HemisphereBounds(site));
        using var debris = new DebrisField();
        Assert.NotNull(debris.Explode(volume, site, 12));
        Assert.True(history.Commit(volume));

        float after = volume.Get(30, 38, 30);
        Assert.True(after < before);

        Assert.NotNull(history.Undo(volume));
        Assert.Equal(before, volume.Get(30, 38, 30));

        Assert.NotNull(history.Redo(volume));
        Assert.Equal(after, volume.Get(30, 38, 30));
    }

    [Fact]
    public void UndoRestoresOreCountersFromACarve()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        Assert.True(TryFindSolidOre(volume, OreKind.Gold, out int gx, out int gy, out int gz));
        Assert.True(TryFindSolidOre(volume, OreKind.Silver, out int sx, out int sy, out int sz));

        var history = new EditHistory();
        var center = new Vector3(gx, gy, gz);
        history.Begin(volume);
        history.Remember(volume, Brush.StampBounds(SculptTool.Sphere, center, 4f));
        history.Remember(volume, Brush.StampBounds(SculptTool.Sphere, new Vector3(sx, sy, sz), 4f));
        Brush.StampShape(volume, SculptTool.Sphere, center, 4f, remove: true);
        Brush.StampShape(volume, SculptTool.Sphere, new Vector3(sx, sy, sz), 4f, remove: true);
        Assert.True(history.Commit(volume));

        Assert.True(volume.GoldCollected > 0);
        Assert.True(volume.SilverCollected > 0);
        int gold = volume.GoldCollected;
        int silver = volume.SilverCollected;

        Assert.NotNull(history.Undo(volume));
        Assert.Equal(0, volume.GoldCollected);
        Assert.Equal(0, volume.SilverCollected);
        Assert.True(volume.Get(gx, gy, gz) > 0f);
        Assert.True(volume.Get(sx, sy, sz) > 0f);

        Assert.NotNull(history.Redo(volume));
        Assert.Equal(gold, volume.GoldCollected);
        Assert.Equal(silver, volume.SilverCollected);
        Assert.True(volume.Get(gx, gy, gz) <= 0f);
        Assert.True(volume.Get(sx, sy, sz) <= 0f);
    }

    [Fact]
    public void NewStrokeClearsRedoBranch()
    {
        var volume = new DensityVolume();
        volume.FillPlane(40f);
        var history = new EditHistory();
        var a = new Vector3(20f, 40f, 20f);
        var b = new Vector3(60f, 40f, 60f);

        history.Begin(volume);
        history.Remember(volume, Brush.StampBounds(SculptTool.Box, a, 3f));
        Brush.StampShape(volume, SculptTool.Box, a, 3f, remove: false);
        Assert.True(history.Commit(volume));

        history.Begin(volume);
        history.Remember(volume, Brush.StampBounds(SculptTool.Box, b, 3f));
        Brush.StampShape(volume, SculptTool.Box, b, 3f, remove: false);
        Assert.True(history.Commit(volume));

        Assert.NotNull(history.Undo(volume));
        Assert.True(history.CanRedo);

        history.Begin(volume);
        history.Remember(volume, Brush.StampBounds(SculptTool.Sphere, a, 2f));
        Brush.StampShape(volume, SculptTool.Sphere, a, 2f, remove: true);
        Assert.True(history.Commit(volume));

        Assert.False(history.CanRedo);
        Assert.Equal(2, history.Count);
    }

    static bool TryFindSolidOre(DensityVolume volume, OreKind kind, out int x, out int y, out int z)
    {
        for (int iz = 4; iz < 160; iz++)
        {
            for (int iy = 4; iy < 36; iy++)
            {
                for (int ix = 4; ix < 160; ix++)
                {
                    if (OreField.At(volume, ix, iy, iz) != kind)
                        continue;
                    if (OreField.At(new Vector3(ix, iy - 0.35f, iz), 40f) != kind)
                        continue;
                    if (volume.Get(ix, iy, iz) <= 0f)
                        continue;

                    x = ix;
                    y = iy;
                    z = iz;
                    return true;
                }
            }
        }

        x = y = z = 0;
        return false;
    }
}
