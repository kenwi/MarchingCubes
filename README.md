# Marching Cubes

An editable landscape built with marching cubes. A 256³ density field is seeded from 2D Perlin noise, meshed on the CPU, and drawn with a distance-based octree. The same game runs in a native window and in the browser.

Play it at [kenwi.github.io/MarchingCubes](https://kenwi.github.io/MarchingCubes/).

## Prerequisites

- .NET SDK 11
- `wasm-tools` for the web host: `dotnet workload install wasm-tools`
- A display for the desktop host

Rayforge is consumed as packages. `NuGet.config` points at the `nuget-local` folder in this repo, which contains `Rayforge.Core` and `Rayforge.Web` `0.1.0-preview.2`. Raylib-cs comes from nuget.org.

## Run

```bash
dotnet restore MarchingCubes.slnx
dotnet test MarchingCubes.slnx
dotnet run --project MarchingCubes.Desktop
dotnet run --project MarchingCubes.Web
```

The desktop host opens a 1280x720 window. The web host prints its URL when the dev server starts.

## Controls

| Input | Action |
|---|---|
| Right mouse | Look in 6DOF fly mode |
| WASD, Space, C | Fly. Shift is faster, Ctrl is slower |
| Q, E | Roll. X levels the horizon |
| Tab | Switch between 6DOF and first person |
| Left mouse | Sculpt. In first person the first click also captures the pointer |
| Scroll, `[` `]` | Brush radius |
| `-` `=` | Brush strength |
| 1-4 | Add, Subtract, Smooth, Flatten |
| 5, 6 | Sphere and box. Click adds, Shift+click carves |
| V | Solid, wireframe, or overlay |
| H | Show or hide the panels |
| F | Fullscreen |
| Escape | Release the pointer, then quit. In fly mode it quits immediately |

The Tools panel holds the brush. The Settings panel holds the camera, octree LOD, skirt depth, sun elevation, and mesh view. The marker for the gradual brushes is painted on the surface. Sphere and box draw as 3D wireframes.

## How it is built

`MarchingCubes.Game` is the portable library. Hosts only choose `MarchingCubesGame` and window options.

```text
MarchingCubes.Game/Features/Terrain     density volume and 2D Perlin seed
MarchingCubes.Game/Features/Meshing     marching cubes, skirts, GPU upload
MarchingCubes.Game/Features/Octree      distance LOD over 16-cell chunks
MarchingCubes.Game/Features/Editing     brushes, sphere and box stamps
MarchingCubes.Game/Features/Camera      6DOF fly and first person
MarchingCubes.Game/Features/Rendering   terrain light, atmosphere, brush decal
MarchingCubes.Game/Features/Ui          raylib tool and settings panels
MarchingCubes.Desktop/                  desktop host
MarchingCubes.Web/                      Blazor WebAssembly host
MarchingCubes.Tests/                    mesher, LOD, and brush tests
```

The game project may reference Rayforge.Core and Raylib-cs. It does not reference Blazor or the host projects. Platform differences go through `Context.IsBrowser`.

Solid is density above 0. Samples keep a fraction of each density step, so strokes move the surface instead of flipping whole voxels. The octree keeps nearby chunks at full resolution and coarsens chunks farther away. Skirts hide cracks where neighboring chunks differ by one level.

## Pages

Pushes to `master` publish the web host when `MarchingCubes.Game` or `MarchingCubes.Web` changes. The workflow can also be started by hand from the Actions tab. GitHub Pages is served from that workflow, with `.nojekyll` so `_framework` is not dropped.
