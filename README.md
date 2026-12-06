# Smart Clouds

Real-time, dynamic volumetric clouds and sky in C# / .NET 11, compiled ahead of time (Native AOT)
and drawn with Vulkan 1.3.

![.NET 11](https://img.shields.io/badge/.NET-11-512BD4)
![Vulkan 1.3](https://img.shields.io/badge/Vulkan-1.3-AC162C)
![Native AOT](https://img.shields.io/badge/Native-AOT-2EA44F)
![Windows](https://img.shields.io/badge/platform-Windows-0078D6)
![MIT licence](https://img.shields.io/badge/licence-MIT-blue)

![Broken cloud under a midday sun](docs/images/broken.jpg)

## Highlights

- **Physically based sky.** Rayleigh and Mie scattering with ozone, so the blue of midday and the
  colours of a sunset come from the same model.
- **Volumetric clouds that read as vapour.** Ray-marched density built from layered noise, with
  edges that thin out gradually, tear at every scale and trail off into fine wisps.
- **A sky that moves.** Wind carries the clouds, they build and dissolve, weather blends from one
  preset to the next over ten seconds, and the sun follows the time of day.
- **Two renderers.** A fast one (about 240 fps at 1600x900 on an RTX 5080) and a path-traced
  reference that follows light bounce by bounce, using hardware ray queries to skip empty sky.
- **Small and self-contained.** Native AOT produces a 3.5 MB executable that needs no .NET runtime.
- **Readable code.** One class per render pass, one topic per shader include, and dependencies
  that point one way.

## Gallery

Every image here is an unedited screenshot from the application (fast renderer, 1600x900).

| | |
| --- | --- |
| ![Clear](docs/images/clear.jpg) **Clear** | ![Scattered](docs/images/scattered.jpg) **Scattered** |
| ![Overcast](docs/images/overcast.jpg) **Overcast** | ![Towering](docs/images/towering.jpg) **Towering** |
| ![Sunset](docs/images/sunset.jpg) **Broken, towards sunset** | ![Looking up](docs/images/zenith.jpg) **Broken, looking up** |

## Getting started

### Requirements

| Tool | Why |
| --- | --- |
| .NET 11 SDK | Build (pinned in `global.json`) |
| Vulkan SDK | `glslc` compiles the shaders at build time (`VULKAN_SDK` must be set) |
| Visual Studio C++ build tools ("Desktop development with C++") | Linker for Native AOT publish |
| GPU and driver with Vulkan 1.3 | Dynamic rendering and synchronization2 are required |

Hardware ray tracing (`VK_KHR_ray_query`) is optional and only used by the path-traced renderer.
Developed and tested on Windows 11 with an NVIDIA RTX 5080.

### Build and run

```powershell
dotnet run --project src/SmartClouds                 # Debug, JIT, validation layers on
dotnet publish src/SmartClouds -c Release            # Native AOT -> artifacts/publish/SmartClouds/release/SmartClouds.exe
dotnet publish src/SmartClouds -c Release -p:PublishAot=false -o artifacts/jit   # ordinary Release build (JIT), needs the .NET runtime
```

`SmartClouds --help` lists every option (window, quality, weather, time of day, camera, screenshots).
For example, a paused sunset saved to a file:

```powershell
SmartClouds --weather broken --time 18.9 --yaw -80 --pitch 37 --paused --frames 6 --screenshot sunset.png
```

### Controls

| Key | Action |
| --- | --- |
| Hold right mouse, WASD, Q/E, Shift | Look, move, down/up, move fast |
| 1 - 5 | Weather: Clear, Scattered, Broken, Overcast, Towering (blends over ten seconds) |
| T / G | Later / earlier in the day |
| Space, - / = | Pause, slower / faster simulation |
| R | Switch between the fast and the path-traced renderer |
| F12, Esc | Screenshot, quit |

## Two ways to render the clouds

| | Fast (default) | Path traced |
| --- | --- | --- |
| How light inside the cloud is computed | One ray-march per pixel; bounced light is a formula | Light is followed bounce by bounce through the cloud |
| Needs | Any Vulkan 1.3 GPU | A GPU with hardware ray tracing (`VK_KHR_ray_query`) |
| Image | Sharp, a little grain on thin edges | Noisy per frame, averaged over frames; softer, more so while things move |
| Speed (RTX 5080, 1600x900) | about 240 fps | about 64 fps |

The two look nearly the same, which is the point: the path tracer is the reference that the fast
lighting formula is checked against. It draws the cloud layer at half resolution, and with the
simulation paused and the camera still it keeps refining.

## Performance

Measured on an RTX 5080 with clouds moving, vsync off.

| | Release (JIT) | Native AOT |
| --- | --- | --- |
| Fast renderer, 1600x900 | 241 fps | 236 fps |
| Path-traced renderer, 1600x900 | 64 fps | 64 fps |
| Fast renderer, 320x180 (CPU-bound) | 1,274 fps | 1,267 fps |
| Start-up to exit, one frame | 1.39 s | 1.23 s |
| Size on disk | 7.5 MB + .NET runtime | 3.6 MB |

The frame rate is set by the GPU, so the two builds are level. Native AOT starts sooner, is half
the size and needs nothing installed.

## How a frame is made

1. **`WeatherSystem`** (C#) eases the cloud settings towards the chosen preset and moves every noise
   field by the wind. The fields move at slightly different velocities, so clouds build, change shape
   and dissolve instead of just sliding past.
2. **`WeatherMapPass`** (`weather.comp`) redraws a top-down map of where clouds are and how tall they grow.
3. **`SkyViewPass`** (`skyview.frag`) computes the colour of the clear sky for every direction into a
   small lookup table (Rayleigh + Mie scattering, ozone). Sunsets come out of this for free.
4. **A cloud integrator** draws the main cloud layer into an off-screen HDR image (`CloudTargets`):
   - **`CloudMarchPass`** (`cloud_march.frag`), the fast one, or
   - **`CloudPathTracePass`** (`cloud_pathtrace.frag`), which first needs **`CloudBoxScene`**: a compute
     shader (`cloud_boxes.comp`) wraps the cloudy parts of the weather map in boxes and they are
     rebuilt into a ray-tracing acceleration structure. Rays traced through it are told where cloud
     can be, so light paths skip clear sky in one jump. The result is blended with the previous
     frames (`TemporalAccumulation`), following each piece of cloud as it drifts.
5. **`CompositePass`** (`composite.frag`) puts it together: sky and sun, the high cloud sheet, the
   main cloud layer, sun glare, then white balance, exposure and tone mapping.

Where to look in the shaders:

| File | Topic |
| --- | --- |
| `include/cloud_density.glsl` | Where there is cloud and how dense: shape noise, detail noise, coverage threshold, the wispy fringe |
| `include/cloud_profile.glsl` | Which altitudes a cloud type occupies |
| `include/cloud_lighting.glsl` | Fast lighting: shadowing towards the sun, a formula for multiple scattering, ambient |
| `include/cloud_scattering.glsl` | Path-traced lighting: following light from droplet to droplet |
| `include/cloud_boxes.glsl` | Hardware ray queries: finding where along a ray there can be cloud |
| `include/cloud_history.glsl` | Averaging the path-traced image over frames |
| `include/cloud_march.glsl` | Stepping a view ray through the curved cloud layer |
| `include/high_clouds.glsl` | Cirrus streaks and cirrocumulus ripples |
| `include/cloud_output.glsl` | The air in front of a cloud: the blue-grey tint of its shaded parts, the fade towards the horizon |
| `include/atmosphere.glsl` | The sky: scattering coefficients and integrals |
| `include/tonemap.glsl` | The camera: daylight white balance and the tone curve |
| `noise_*.comp` | The noise textures, generated once at start-up |

## Project layout

```
SmartClouds/
├─ SmartClouds.slnx              Solution
├─ global.json                   Pins the .NET SDK
├─ Directory.Build.props         Settings shared by all projects (target framework, artifacts output)
├─ Directory.Packages.props      NuGet package versions (central package management)
├─ build/Shaders.targets         GLSL -> SPIR-V -> embedded resource, runs on every build
├─ tools/compare_reference.py    Overlays a render on a photo of a real sky and measures the difference
├─ docs/images/                  Screenshots used in this README
├─ artifacts/                    All build output (bin, obj, publish) - not checked in
└─ src/SmartClouds/
   ├─ Program.cs                 Entry point
   ├─ App/                       Window, main loop, key bindings, command-line options
   ├─ Core/                      Utilities with no graphics dependency (log, PNG writer, simulation clock)
   ├─ Scene/                     Camera, camera controls, sun (position from time of day)
   ├─ Clouds/                    The weather: cloud settings, presets, wind and evolution
   ├─ Graphics/Vulkan/           HOW to talk to the GPU: device, swapchain, images, buffers, pipelines,
   │                             acceleration structures. Knows nothing about clouds
   ├─ Rendering/                 WHAT gets drawn: frame loop, per-frame uniforms, frame-to-frame accumulation
   │  ├─ Passes/                 One class per pass (see "How a frame is made")
   │  └─ Resources/              What the passes share: noise textures, cloud targets, the ray-tracing box scene
   └─ Shaders/                   GLSL sources
      └─ include/                Shared code, one topic per file (never compiled on its own)
```

Dependencies point one way: `App -> Rendering -> Graphics/Vulkan`, and `Rendering` only reads plain
data from `Scene` and `Clouds`.

## Extending it

- **A cloud parameter**: add it to `Clouds/CloudSettings.cs`, to `Rendering/SceneUniforms.cs` and to
  `Shaders/include/frame.glsl` (the last two must stay field-for-field identical). If the weather
  should drive it, add it to `WeatherPreset` and to `WeatherSystem.WeatherValues`.
- **A weather preset**: add it to `Clouds/WeatherPreset.cs`; it gets the next number key automatically.
- **A shader**: put `name.vert` / `name.frag` / `name.comp` in `Shaders/`; it is compiled and embedded
  automatically and loaded with `ShaderLibrary.Load("name.frag.spv")`.
- **A render pass**: add a class in `Rendering/Passes/` and call it from `Renderer.Record`.

## Tuning against real skies

The look was tuned by overlaying renders on photographs of a real sky. The photographs are not part
of this repository; to do the same with your own, put them in `docs/reference/` (git-ignored), render
a frame with matching framing and compare:

```powershell
SmartClouds --paused --advance 2000 --frames 6 --width 554 --height 1200 --fov 72 --yaw 126 --pitch 60 --screenshot render.png
python tools/compare_reference.py out.png docs/reference/photo.jpg render.png
```

The tool writes photo, render and a 50/50 blend side by side, and prints sky colour, cloud
brightness, the share of in-between pixels and how soft the cloud edges are, for both pictures.
A downscaled side-by-side hides whether an edge is torn or merely blurred, so also compare a crop
at the photo's own pixel scale. Add `--quality path --frames 400` to check the path-traced reference.

## Known limitations

- The grey, shaded parts of a cloud deck form smaller and blotchier lumps than in a real sky.
- The fast renderer shows a little grain on thin cloud edges seen up close.
- The path-traced renderer draws the cloud layer at half resolution and is softer while clouds or
  the camera move.
- One volumetric cloud layer plus a thin high sheet: no rain, no terrain, no clouds casting shadows
  on the ground.
- Only built and tested on Windows.

## Notes

- **Ray tracing is optional.** Without `VK_KHR_ray_query` (or with `--no-raytracing`) only the fast
  renderer is available; nothing else changes.
- **The fast formula is fitted to the path tracer.** The constants in `cloud_lighting.glsl` were
  adjusted until the fast renderer's cloud brightness matched the path-traced result. If the
  density model changes, re-check one against the other (currently fast is up to 10/255 darker).
- **Wisps cost nothing per frame.** They are the fourth channel of the detail noise texture, which
  is generated once at start-up and was being sampled anyway.
- **Native AOT.** Windowing and input use Silk.NET's GLFW backend, registered explicitly in
  `Application` (AOT has no reflection-based plugin discovery). `glfw3.dll` ships next to the
  executable. Publishing prints trim warnings (`IL2104`, `IL3000`, `IL3002`) that originate inside
  Silk.NET's native-library lookup; they are expected, and the published executable is verified to run.

## References

- Sébastien Hillaire, *A Scalable and Production Ready Sky and Atmosphere Rendering Technique* (2020)
- Sébastien Hillaire, *Physically Based Sky, Atmosphere and Cloud Rendering in Frostbite* (2016)
- Andrew Schneider, *The Real-time Volumetric Cloudscapes of Horizon: Zero Dawn* (2015) and
  *Nubis: Authoring Real-Time Volumetric Cloudscapes with the Decima Engine* (2017)
- Magnus Wrenninge, Chris Kulla and Viktor Lundqvist, *Oz: The Great and Volumetric* (2013)

## Licence

Released under the [MIT licence](LICENSE).
