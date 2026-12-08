# Smart Core

A procedural outdoors in C# / .NET 11, compiled ahead of time (Native AOT) and drawn with Vulkan 1.3:
a lawn grown blade by blade and a street laid stone by stone, under a sky of volumetric clouds, lit
by that sky. Nothing in it is a stored mesh or a painted texture.

![.NET 11](https://img.shields.io/badge/.NET-11-512BD4)
![Vulkan 1.3](https://img.shields.io/badge/Vulkan-1.3-AC162C)
![Native AOT](https://img.shields.io/badge/Native-AOT-2EA44F)
![Windows](https://img.shields.io/badge/platform-Windows-0078D6)
![MIT licence](https://img.shields.io/badge/licence-MIT-blue)

![A dry lawn under scattered cloud](docs/images/core.jpg)

## What is in it

One application, `SmartCore`, built from seven modules that know nothing of each other:

| Module | What it makes | Read more |
| --- | --- | --- |
| **Smart Clouds** | The sky: atmosphere, volumetric clouds, weather. It also works out how much sunlight and skylight reaches the ground through the clouds | [src/SmartClouds](src/SmartClouds/README.md) |
| **Smart Grass** | The lawn: tufts, thatch and weeds, grown on the GPU from a recipe, lit by whatever light it is told reaches the ground | [src/SmartGrass](src/SmartGrass/README.md) |
| **Smart Roads** | The street: every chip of the asphalt, its wear, tar, seams, patches, cracks and painted lines; kerbs, footpaths and brick edging | [src/SmartRoads](src/SmartRoads/README.md) |
| **Smart Buildings** | Walls, piers, slabs and the houses made of them, set out in whole bricks; every brick and joint worked out where it lies. What it builds is solid: it stops the camera and casts shadows | [src/SmartBuildings](src/SmartBuildings/README.md) |

| **Smart Earth** | Ground that can be worked: dug with a spade, heaped up, raked. Topsoil and the gravelly earth under it, every clod and stone a lump of its own; the lawn gives way where it has been | [src/SmartEarth](src/SmartEarth/README.md) |
| **Smart World** | The maps a game is played on: level ground for ever, or an endless land made from a seed - seas, mountains, rivers that run down to the sea, kinds of country from ice cap to jungle - with the ground every 5 cm. Walked on with `--map biomes`, each biome with its own grass and bare ground | [src/SmartWorld](src/SmartWorld/README.md) |
| **Smart DLSS** | NVIDIA DLSS Super Resolution as an upscaler, in C# alone: the driver's own NGX library called directly. The scene drawn smaller (or at full size, DLAA) and rebuilt at the window's size from this frame and the ones before | [src/SmartDlss](src/SmartDlss/README.md) |

They share `SmartEngine`, a thin layer over Vulkan.

## Highlights

- **One light for everything.** The lawn is lit by the same sun and sky that are drawn above it.
  When a cloud drifts in front of the sun its shadow crosses the grass, the hard little shadows
  of the blades fade, and the light turns soft and grey.
- **A sky that moves.** Wind carries the clouds, they build and dissolve, weather blends from one
  preset to the next, and the sun follows the time of day.
- **A lawn, blade by blade.** About 60,000 strands to the square metre up close, each a curved
  ribbon with its own colour, sheen, translucency and shadow, on a lawn that runs to the horizon.
- **A street, stone by stone.** Chips of crushed rock set in bitumen, each with its own outline,
  from a new seal to a road worn flat and pale, with everything that happens to a street on top.
- **One wind.** What moves the clouds also sways the grass, more gently and the same way.
- **Tuned against photographs.** Sky, lawn and road were each set by measuring renders against
  photos of the real thing. Tuned separately, sky and lawn turned out to need the same camera
  exposure.
- **Small and fast.** A 4 MB executable that needs no .NET runtime; about 120 fps standing on the
  lawn with the street ahead, under moving cloud (1600x900, eight samples per pixel, RTX 5080).

## Gallery

Every image here is an unedited screenshot from the application (1600x900).

| | |
| --- | --- |
| ![Under broken cloud](docs/images/core-shadows.jpg) **Broken cloud, the lawn in a cloud's shadow** | ![Overcast](docs/images/core-overcast.jpg) **A mown lawn under an overcast sky** |
| ![Meadow](docs/images/core-meadow.jpg) **Meadow in a breeze under towering cloud** | ![Evening](docs/images/core-evening.jpg) **Towards the evening sun** |
| ![Looking down](docs/grass/images/parched-down.jpg) **Looking straight down** | ![Looking up](docs/images/zenith.jpg) **Looking straight up** |

| ![The street](docs/road/images/street.jpg) **A worn street** | ![Footpath](docs/road/images/footpath.jpg) **Footpath and brick edging** |
| ![A brick wall](docs/buildings/images/corner.jpg) **Brick walls, bonded round the corner** | ![One brick](docs/buildings/images/one-brick.jpg) **One brick and its joints** |
| ![A garden](docs/earth/images/garden.jpg) **Heaps, a hole and a raked bed** | ![A heap](docs/earth/images/heap.jpg) **A heap of topsoil** |
| ![A land](docs/world/images/world-far.jpg) **A land made from a seed, 24 km of it** | ![Rivers](docs/world/images/world-near.jpg) **4 km of the same: streams run together and reach the sea** |

More of the sky in the [Smart Clouds README](src/SmartClouds/README.md), more of the lawn in the
[Smart Grass README](src/SmartGrass/README.md), more of the street in the
[Smart Roads README](src/SmartRoads/README.md), more of the walls in the
[Smart Buildings README](src/SmartBuildings/README.md).

## Getting started

### Requirements

| Tool | Why |
| --- | --- |
| .NET 11 SDK | Build (pinned in `global.json`) |
| Vulkan SDK | `glslc` compiles the shaders at build time (`VULKAN_SDK` must be set) |
| Visual Studio C++ build tools ("Desktop development with C++") | Linker for Native AOT publish |
| GPU and driver with Vulkan 1.3 | Dynamic rendering and synchronization2 are required |

Hardware ray tracing (`VK_KHR_ray_query`) is optional and only used by the path-traced cloud renderer.
Developed and tested on Windows 11 with an NVIDIA RTX 5080.

### Build and run

```powershell
dotnet run --project src/SmartCore                   # Debug, JIT, validation layers on
dotnet publish src/SmartCore -c Release              # Native AOT -> artifacts/publish/SmartCore/release/SmartCore.exe
```

`SmartCore --help` lists every option. A few places to start:

```powershell
SmartCore --weather broken --lawn patchy                           # cloud shadows crossing a half-dry lawn
SmartCore --lawn meadow --weather towering --eye-height 0.3 --pitch 6 --wind 6   # lying in long grass
SmartCore --no-lawn --pitch 42 --quality path                      # the sky alone, clouds path traced
SmartCore --south -12.2 --east -6 --yaw 90 --road tired             # standing on a tired street
SmartCore --buildings yard --time 15 --east -2.6 --south -1.2 --yaw 40   # a step from a brick wall in afternoon sun
SmartCore --build --plan my-house.plan                               # the hammer in hand: build mode; what is built is kept in the file
SmartCore --time 18.3 --yaw 255 --paused --screenshot evening.png  # a still, saved to a file
SmartCore --map biomes --seed 7                                     # walk a land made from a seed: hills, rivers, each biome's ground
SmartCore --map biomes --seed 7 --world-picture map.png            # the same land drawn from above (no window)
```

### Controls

| Input | Action |
| --- | --- |
| Click in the window | Give the mouse to the camera and look around (`Esc` gives it back); or just hold the right button |
| `W` `A` `S` `D` | Walk; `Shift` runs, `Ctrl` crouches, `Space` jumps |
| `F` | Fly / walk. Flying: `Space` or `E` up, `Q` down, `Shift` fast, `Ctrl` slow, mouse wheel = speed |
| `V` | Next view: standing, looking up, looking down, blade level |
| `1` - `8` | The hand's eight slots: a number takes its slot in hand, or puts it away again. On foot the mouse wheel goes through them. Slot 1 holds the hammer |
| `B`, or `1` | The hammer: build mode, in the first person. Look where a piece should go and it shows there, see-through, on the grid; left click puts it down and right click takes one up - hold either and look along to lay or lift a row. A wall goes on the nearest line of the grid; two doors, or two windows, side by side are one opening twice as wide. The houses that are there to begin with are made of the same pieces, on the same grid, and can be altered. Looking up from inside, a floor goes across the tops of the walls: a roof, and the floor of the next storey - where it has a wall to rest on or a slab to join. Stairs start on a slab; look where the flight ends for the next piece. A roof goes over what is looked at, on the tops of its walls: the cells of roof that touch become one tiled roof, hipped all round. What something else rests on cannot be taken away, and says so |
| Hold `Tab` | The build wheel, with the hammer in hand: push the mouse towards a choice and let go - floor, path, stairs, roof, wall, low wall, pier, and three that open a wheel of their own: *Openings* (door, doorway, window), *Finishes* (wallpaper - a wall lined and painted - skirting along its foot and cornice along its top) and *Brickwork* (the kinds of brick). A tap of `Tab` leaves the wheel up to be clicked on; right click goes back |
| `2` | The brush: left click paints the door, its frame, the window, the skirting, the cornice, the lined wall, the slab, the ceiling or the stairs looked at (stairs a square at a time: the four steps in one cell); right click takes the colour looked at onto the brush; hold `Tab` for the wheel of paints |
| `5` | The flooring tool: left click lays carpet on the square looked at - one cell of a floor, or the four steps of a stair in one cell - and right click takes it up; hold either and look along to go on from square to square. Hold `Tab` for the wheel of carpets, which has its own colours; `R` takes the carpet looked at onto the tool |
| `3` | The spade: left click digs a spadeful out of the ground looked at - the earth goes into the pack, topsoil first and under it gravel - and right click tips a spadeful back out; hold either to go on. `R` changes which earth is tipped. Nothing is dug from under a road, a path or a slab |
| `4` | The rake: hold left click and it rakes where you look - lawn comes off and leaves the earth bare, heaps are pulled level; hold right click to rake wide |
| `I` | The pack: 24 places besides the hand's eight. Click picks a thing up and click puts it down; earth of one kind runs together into stacks of up to 120 litres, `Shift` + click takes half. A stack of earth put in a slot of the hand is tipped out with left click |
| `E` | Opens the door looked at, or shuts it |
| `Z` / `X` | Weather, previous / next: Clear, Scattered, Broken, Overcast, Towering (blends over ten seconds) |
| `F1` - `F5` | Lawn: Parched, Patchy, Mown, Meadow, Bare (blends over eight seconds) |
| `F6` - `F8` | Road: Worn, Fresh, Tired (blends over six seconds) |
| `N` | Buildings on / off |
| `L` | Lawn on / off (the sky alone) |
| `[` / `]` | Wind over the lawn weaker / stronger |
| `T` / `G` | Later / earlier in the day |
| `P`, `-` / `=` | Pause, sky slower / faster |
| `C` | Clouds: fast / path traced |
| `F12`, `Esc` | Screenshot; give the mouse back, or quit |

## How a frame is made

1. **`CloudSky`** (Smart Clouds) draws a picture of the sky for the camera, as light rather than
   as screen colours, and two top-down maps of the ground around it: the sunlight arriving at each
   spot through the air and the clouds, and the light arriving from the rest of the sky.
2. **`SolidShadows`** (the engine) takes the sun's view of everything solid, in depth only: the
   buildings draw themselves into it. Whatever is drawn after asks it whether the sun gets there.
3. **`LawnRenderer`** (Smart Grass) starts the scene: the ground and every blade in view in front
   of that picture. It takes all of its light from the two maps, so a spot under a cloud is in
   shade. Where it is told the ground is paved it grows nothing.
4. **`RoadRenderer`** (Smart Roads) adds the street to the same scene, on those strips - the road,
   its footpaths, the rows of bricks - lit from the same two maps.
5. **`BuildingRenderer`** (Smart Buildings) adds the buildings: every face of every wall and slab
   in view, lit from the same two maps.
6. **`PresentPass`** (the application) is the camera: it meters the light on the lawn, then applies
   exposure, white balance, a tone curve and a trace of lens glare, and puts the result on screen.

The modules never call each other. `Renderer` in the application owns the window's Vulkan objects
and the scene they draw into, hands the sky's three images and the shade of solid things to the
lawn, the road and the buildings, tells the lawn what ground the road and the slabs cover, and
gives the walking camera the buildings to run into; that hand-over is the whole interface between them:

```
CloudSky ──► sky picture ─────────────┐
         ──► sunlight on the ground ──┼──► LawnRenderer ──► RoadRenderer ──► BuildingRenderer ──► scene ──► PresentPass ──► screen
         ──► skylight on the ground ──┘
```

Each module's own passes are described in its README.

## Performance

Native AOT on an RTX 5080, 1600x900, eight samples per pixel, clouds moving, vsync off.

| View | Clouds fast | Clouds path traced |
| --- | --- | --- |
| Standing on the lawn, the street ahead, a third of the picture sky | 120 fps | |
| The same without the street | 103 fps | 77 fps |
| Standing on the street, looking along it | 174 fps | |
| Standing in a meadow (long grass) | 78 fps | |
| Looking up at the sky | 296 fps | 134 fps |
| Looking straight down at the lawn | 610 fps | |

The frame rate is set by the GPU: in a view over the lawn, mostly by how many blades are in sight.

## Project layout

```
SmartCore/
├─ SmartCore.slnx                Solution
├─ global.json                   Pins the .NET SDK
├─ Directory.Build.props         Settings shared by all projects (target framework, artifacts output)
├─ Directory.Packages.props      NuGet package versions (central package management)
├─ build/Shaders.targets         GLSL -> SPIR-V -> embedded resource, for every project with a Shaders folder
├─ tools/                        compare_reference.py (sky), compare_grass.py (lawn), compare_road.py (road) and
│                                compare_wall.py (brick walls): render against photo; make_ui_font.py bakes the
│                                user interface's font
├─ docs/images/, docs/grass/images/, docs/road/images/, docs/buildings/images/, docs/earth/images/, docs/world/images/
│                                Screenshots used in the READMEs
├─ artifacts/                    All build output (bin, obj, publish) - not checked in
└─ src/
   ├─ SmartCore/                 The application
   │  ├─ App/                    Window, main loop, key bindings, command-line options, view presets, what is
   │  │                          built around the street
   │  ├─ Rendering/              Renderer (puts the modules together) and PresentPass (the camera)
   │  └─ Shaders/                present.frag and include/tonemap.glsl
   ├─ SmartClouds/               The sky module   - CloudSky.cs is its front door
   ├─ SmartGrass/                The lawn module  - LawnRenderer.cs is its front door
   ├─ SmartRoads/                The road module  - RoadRenderer.cs is its front door
   ├─ SmartBuildings/            The buildings module - BuildingRenderer.cs is its front door, Structure/ the
   │                             core every kind of building shares, Brick/ and Slabs/ the kinds, Finishes/ paint
   │                             and joinery, Build/ the tools for building by hand
   ├─ SmartEarth/                The earth module - EarthRenderer.cs is its front door, Ground/ the ground as it
   │                             has been worked, Tools/ the spade, the rake and earth that is carried
   ├─ SmartWorld/                The world module - Maps/ the two maps (BiomeMap.cs is the land made from a seed),
   │                             Generation/ its layers: land and sea, water, climate; Biomes/ the kinds of country
   ├─ SmartDlss/                 NVIDIA DLSS as an upscaler - DlssUpscaler.cs is its front door, Ngx/ the
   │                             driver's NGX library called from C#
   └─ SmartEngine/               What all eight are built on. Knows nothing about clouds, grass, roads or walls
      ├─ Graphics/Vulkan/        HOW to talk to the GPU: device, swapchain, images, buffers, pipelines,
      │                          uniform blocks, acceleration structures, the frame loop; SolidShadows, the
      │                          shade of solid things on everything else
      ├─ Graphics/Upscaling/     How the picture is made from the scene: the upscaler interface, the built-in
      │                          ones, and each pixel's depth and motion for one that gathers frames
      ├─ Shaders/shared/         GLSL every module can include: concrete and its slabs, what a hard surface
      │                          mirrors, sampling the shade
      ├─ Ui/                     The user interface: a list of shapes drawn in one call, a baked font, and an
      │                          interface declared afresh each frame, one small function to a widget
      ├─ Items/                  What the player carries: a hand of eight slots, a pack, stacks of stuff, the
      │                          screen they are moved about on, and what an item has to be
      ├─ Scene/                  Camera, the ground underfoot, sun (position from time of day)
      │  ├─ Collision/           What is solid: obstacles, and a field of them a walker is moved through
      │  └─ FirstPerson/         The first-person camera in parts: mouse look, walking, flying, key bindings
      └─ *.cs                    Log, PNG writer, simulation clock, command-line values
```

Dependencies point one way: `SmartCore -> SmartClouds, SmartGrass, SmartRoads, SmartBuildings ->
SmartEngine`. The four modules do not reference each other.

## Extending it

- **Another module** (water, trees, terrain): a class library next to the four that are there,
  with its own `Shaders` folder and one public class that records its passes into a `Frame`. If
  it stands on the ground, light it from `CloudSky.GroundLight` and draw it into the scene after
  the lawn has started it, as the road does. Then call it from `Renderer.DrawFrame`.
- **A shader**: put `name.vert` / `name.frag` / `name.comp` in a project's `Shaders/` folder; it is
  compiled and embedded automatically.
- **Something solid**: hand `WalkMotion.Obstacles` an `ObstacleField` of boxes (`Scene/Collision`)
  and the camera slides along them, steps onto the low ones and bumps its head on the ones
  overhead. To cast shadows, draw into `SolidShadows` between `Begin` and `End` with a depth-only
  pipeline; to be shaded, include `shared/solid_shade.glsl`. `BuildingRenderer` does both.
- **A piece of user interface**: between `UiContext.Begin` and `End`, call widgets -
  `ui.BeginPanel`, `ui.Button("Undo")`, `ui.Slider("Height", ref h, 0, 1)`, `ui.Label($"{n} built")` -
  and hand `ui.Draw` to `Renderer.DrawFrame`. A widget is a function in `SmartEngine/Ui/Widgets`
  written against three things: where the next thing goes (`Next`), what the pointer is doing to
  it (`Press`), and something to draw with (`Draw`). Nothing is kept between frames and a frame
  allocates nothing.
- **A piece to build with**: a `BuildPiece` (`SmartBuildings/Build`): its name on the build wheel,
  where it would go for a spot that is aimed at, the room it takes up, what it would look like
  there, and how it puts itself into the plan. Floors, walls, openings and piers are three such
  classes; a roof would be a fourth.
- **Something to hold**: an `IItem` (`SmartEngine/Items`) put into a slot of the `Hand`. Each frame
  it is in hand it is given what the player asks - two buttons, a menu key, the mouse's travel -
  as a `HandInput`, and does what it does, in the world and on the screen; it says when it wants
  the mouse for a menu of its own, and draws its own picture for its slot. The hammer
  (`SmartBuildings/Build/Hammer.cs`) is twenty lines round build mode.
- **How the camera moves**: `src/SmartEngine/Scene/FirstPerson`. `WalkSettings` and `FlySettings`
  hold every number (speeds, eye height, jump, head bob), `CameraBindings` the keys, and another
  way of moving - a bicycle, a car - is another `ICameraMotion`. What it walks on is an `IGround`;
  the street's layout is one, which is why the camera steps down a kerb.
- **Camera behaviour**: exposure, white balance, the tone curve and glare are all in
  `src/SmartCore/Shaders/include/tonemap.glsl` and `Rendering/PresentPass.cs`.
- Weather presets, cloud parameters, lawn presets, kinds of plant, road presets and what happens to
  a road, how to draw up a building and how to add a kind of building: see the module READMEs.

## Known limitations

- On the flat map the ground is level and holds a lawn, one straight street with its footpaths, and
  brick walls on concrete slabs. On the land made from a seed (`--map biomes`) there are hills,
  rivers, seas and each biome's own ground, but no trees, street, buildings or tools yet.
- Solid things shade everything within 60 m of the camera at 3 cm to a texel of the shade map;
  further off they cast nothing, and close up the edge of a shadow is a few centimetres soft.
- Lawn and road were tuned separately. Under cloud they are as bright relative to each other as a
  photograph of both says; in full sun that was not checked.
- Cloud shadows are worked out for a square of ground 12 km across; beyond it the nearest value
  is used. The thin high cloud sheet casts no shadow.
- Skylight under a cloud is an estimate (part of the blue sky plus a share of the sunlight the
  cloud passes on), not a measurement of the sky above the spot.
- The camera meters the light where it stands, so a picture that is half in sun and half in
  shade is exposed for whichever half the camera is in.
- Only built and tested on Windows with one GPU.

Each module's README lists its own.

## Notes

- **Ray tracing is optional.** Without `VK_KHR_ray_query` (or with `--no-raytracing`) the clouds
  are drawn by the fast renderer; nothing else changes.
- **Native AOT.** Windowing and input use Silk.NET's GLFW backend, registered explicitly in
  `Application` (AOT has no reflection-based plugin discovery). `glfw3.dll` ships next to the
  executable. Publishing prints trim warnings (`IL2104`, `IL3000`, `IL3002`) that originate inside
  Silk.NET's native-library lookup; they are expected, and the published executable is verified to run.
- **The reference photographs are not in the repository.** `docs/reference/`,
  `docs/grass/reference/` and `docs/road/reference/` are git-ignored; every image here comes from
  the application.

## Licence

Released under the [MIT licence](LICENSE).
