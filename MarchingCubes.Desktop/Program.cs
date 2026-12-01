using Rayforge;
using Rayforge.Desktop;
using MarchingCubes.App;

// The desktop host is only configuration. The same MarchingCubesGame class runs in the browser.
DesktopRunner.Run<MarchingCubesGame>(new GameOptions
{
    Title = "Rayforge Game",
    Width = 1280,
    Height = 720,
    ScaleMode = CanvasScaleMode.Fit,
    AssetMode = AssetMode.Bundled,
    EnableAudio = false,
});
