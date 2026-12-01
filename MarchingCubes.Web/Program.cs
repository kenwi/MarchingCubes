using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Rayforge;
using Rayforge.Web;
using MarchingCubes.App;
using MarchingCubes.Web;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// The web host is only configuration. Game rules, assets and rendering belong in MarchingCubes.Game.
builder.Services.AddRayforge<MarchingCubesGame>(options =>
{
    options.Title = "Marching Cubes";
    options.Width = 1280;
    options.Height = 720;
    options.ScaleMode = CanvasScaleMode.Fill;
    options.AssetMode = AssetMode.Bundled;

    // No audio asset in the template: start immediately, without a click-to-play gesture.
    options.EnableAudio = false;
    options.RequireUserGesture = false;
});

await builder.Build().RunAsync();
