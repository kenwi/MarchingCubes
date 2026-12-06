# Marching Cubes

An editable landscape built with marching cubes. A sparse 1024 m world is seeded from 2D Perlin noise; a 256 m tile streams around the camera for meshing while edits, dig finds, and paint stay at absolute coordinates. The same game runs in a native window and in the browser.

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
| Right mouse | Look in fly mode |
| WASD, arrows | Fly. Arrows yaw and pitch. Shift is faster, Ctrl is slower |
| Space, C | Up and down |
| Q, E | Roll while roll is enabled. X levels the horizon |
| Settings, Roll | Turn roll off for a level fly camera. WASD follows the look direction, arrows still look |
| Tab | Switch between fly and first person |
| Left mouse | Sculpt. In first person the first click also captures the pointer |
| Scroll, `[` `]` | Brush radius |
| `-` `=` | Brush strength |
| 1-4 | Add, Subtract, Smooth, Flatten |
| 5, 6 | Sphere and box. Click adds, Shift+click carves |
| Ctrl+Z, Ctrl+Y | Undo and redo the last density stroke, stamp, or blast |
| L | Toggle the headlamp on the active camera |
| O | Hide the ground and show only dig finds (gold, silver, coal, clay, crystal), with an estimate of each deposit |
| M | While veins are showing, mesh that ore with marching cubes instead of cubes |
| V | Solid, wireframe, or overlay |
| H | Show or hide the panels |
| F | Fullscreen |
| Escape | Release the pointer, then quit. In fly mode it quits immediately |

The Tools panel holds the brush plus Undo / Redo. The Settings panel holds the camera, octree LOD, skirt depth, sun elevation, mesh view, and map slots (Save / Load, plus Upload on the web host). A thin status strip at the top shows the active tool, remesh queue, planted hemisphere count, and last save or load result without growing those panels. The marker for the gradual brushes is painted on the surface. Sphere and box draw as 3D wireframes. Density undo is stroke-scoped: one gradual brush drag, one stamp, or one blast is a single history step, and dig-find counters roll back with it.

## How it is built

`MarchingCubes.Game` is the portable library. Hosts only choose `MarchingCubesGame` and window options.

```text
MarchingCubes.Game/Features/Terrain     sparse density, stream tile, 2D Perlin seed
MarchingCubes.Game/Features/Meshing     marching cubes, skirts, GPU upload
MarchingCubes.Game/Features/Octree      distance LOD over the streamed 256 m tile
MarchingCubes.Game/Features/Editing     brushes, sphere and box stamps
MarchingCubes.Game/Features/Camera      6DOF fly, optional roll, and first person
MarchingCubes.Game/Features/Physics     Box3D terrain meshes and the first-person capsule
MarchingCubes.Game/Features/Rendering   terrain light, atmosphere, brush decal
MarchingCubes.Game/Features/Map         map.mcubes v4, save slots, host storage
MarchingCubes.Game/Features/Ui          raylib tool and settings panels, editor status strip
MarchingCubes.Desktop/                  desktop host
MarchingCubes.Web/                      Blazor WebAssembly host
MarchingCubes.Tests/                    mesher, LOD, and brush tests
```

The game project may reference Rayforge.Core, Raylib-cs, and the vendored Box3D library. It does not reference Blazor or the host projects. Platform differences go through `Context.IsBrowser`.

Settings Save / Load use three map slots. Desktop writes `maps/map-slot-N.mcubes`. The web host keeps slots in browser storage, downloads a `.mcubes` file on save, and can upload a file into the selected slot. Save failures show in the status notice.

On the desktop host, first person walks a capsule on Box3D meshes cooked from the marching-cubes surface around the player. Edits rebuild the chunks they touch. The web host has no native Box3D library, so first person there uses the density-field walker with the same accel, step height, and ground snap. Hemisphere debris falls with a soft density settle when Box3D is absent. Settings shows which motion path is active. Roll defaults to on. Turning it off in Settings levels the fly camera and ignores Q and E.

Solid is density above 0. Samples keep a fraction of each density step, so strokes move the surface instead of flipping whole voxels. The octree keeps nearby chunks at full resolution and coarsens chunks farther away inside the streamed tile. When the camera leaves the tile margin, the stream reanchors and remeshes. Skirts hide cracks where neighboring chunks differ by one level. Map files store the world extent, so older 256 m maps do not load into the 1024 m world.

## Pages

Pushes to `master` publish the web host when `MarchingCubes.Game` or `MarchingCubes.Web` changes. The workflow can also be started by hand from the Actions tab. GitHub Pages is served from that workflow, with `.nojekyll` so `_framework` is not dropped.
