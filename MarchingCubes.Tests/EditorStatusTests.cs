using MarchingCubes.Features.Editing;
using MarchingCubes.Features.Ui;
using Xunit;

namespace MarchingCubes.Tests;

public class EditorStatusTests
{
    [Theory]
    [InlineData(SculptTool.Add, "Tool  Add")]
    [InlineData(SculptTool.Hemisphere, "Tool  Hemisphere")]
    [InlineData(SculptTool.Box, "Tool  Box")]
    public void FormatToolNamesActiveBrush(SculptTool tool, string expected)
    {
        Assert.Equal(expected, EditorStatus.FormatTool(tool));
    }

    [Fact]
    public void FormatRemeshShowsIdleWhenQueueEmpty()
    {
        Assert.Equal("Remesh  idle", EditorStatus.FormatRemesh(0));
        Assert.Equal("Remesh  idle", EditorStatus.FormatRemesh(-1));
    }

    [Fact]
    public void FormatRemeshShowsQueueDepth()
    {
        Assert.Equal("Remesh  1", EditorStatus.FormatRemesh(1));
        Assert.Equal("Remesh  24", EditorStatus.FormatRemesh(24));
    }

    [Fact]
    public void FormatPlantedShowsCountAgainstCap()
    {
        Assert.Equal("Planted  0/12", EditorStatus.FormatPlanted(0, EditingFeature.MaxPlanted));
        Assert.Equal("Planted  3/12", EditorStatus.FormatPlanted(3, EditingFeature.MaxPlanted));
        Assert.Equal("Planted  12/12", EditorStatus.FormatPlanted(12, EditingFeature.MaxPlanted));
    }

    [Fact]
    public void FormatSaveKeepsNoticeAndDropsBlank()
    {
        Assert.Equal("", EditorStatus.FormatSave(""));
        Assert.Equal("", EditorStatus.FormatSave("   "));
        Assert.Equal("Saved  map.mcubes", EditorStatus.FormatSave("Saved  map.mcubes"));
        Assert.Equal("Save failed", EditorStatus.FormatSave("Save failed"));
    }

    [Fact]
    public void MapNoticeIsRetainedUntilCleared()
    {
        var status = new EditorStatus();
        Assert.Equal("", status.MapNotice);

        status.SetMapNotice("Saved  map.mcubes");
        Assert.Equal("Saved  map.mcubes", status.MapNotice);
        Assert.Equal("Saved  map.mcubes", EditorStatus.FormatSave(status.MapNotice));

        status.SetMapNotice("Loaded  map.mcubes");
        Assert.Equal("Loaded  map.mcubes", status.MapNotice);

        status.ClearMapNotice();
        Assert.Equal("", status.MapNotice);
    }
}
