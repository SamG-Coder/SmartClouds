# Smart Clouds

The sky of [Smart Core](../../README.md): a physically based atmosphere and dynamic volumetric
clouds. A module, not a program of its own: it draws a picture of the sky for a camera and works
out the light that reaches the ground through it. `SmartCore --no-lawn` shows the sky alone.

![Broken cloud under a midday sun](../../docs/images/broken.jpg)

## Highlights

- **Physically based sky.** Rayleigh and Mie scattering with ozone, so the blue of midday and the
  colours of a sunset come from the same model.
- **Volumetric clouds that read as vapour.** Ray-marched density built from layered noise, with
  edges that thin out gradually, tear at every scale and trail off into fine wisps.
- **A sky that moves.** Wind carries the clouds, they build and dissolve, weather blends from one
  preset to the next over ten seconds, and the sun follows the time of day.
- **Two renderers.** A fast one and a path-traced reference that follows light bounce by bounce,
  using hardware ray queries to skip empty sky.
- **Light for the ground.** Two maps of the sunlight and skylight arriving on the ground under the
  clouds, for whatever stands there to be lit by.

## Gallery

Every image here is an unedited screenshot of the sky alone (fast renderer, 1600x900).

| | |
| --- | --- |
| ![Clear](../../docs/images/clear.jpg) **Clear** | ![Scattered](../../docs/images/scattered.jpg) **Scattered** |
| ![Overcast](../../docs/images/overcast.jpg) **Overcast** | ![Towering](../../docs/images/towering.jpg) **Towering** |
| ![Sunset](../../docs/images/sunset.jpg) **Broken, towards sunset** | ![Looking up](../../docs/images/zenith.jpg) **Broken, looking up** |

## Two ways to render the clouds

| | Fast (default) | Path traced |
| --- | --- | --- |
| How light inside the cloud is computed | One ray-march per pixel; bounced light is a formula | Light is followed bounce by bounce through the cloud |
| Needs | Any Vulkan 1.3 GPU | A GPU with hardware ray tracing (`VK_KHR_ray_query`) |
| Image | Sharp, a little grain on thin edges | Noisy per frame, averaged over frames; softer, more so while things move |
| Speed, sky alone (RTX 5080, 1600x900) | about 296 fps | about 134 fps |

The two look nearly the same, which is the point: the path tracer is the reference that the fast
lighting formula is checked against. It draws the cloud layer at half resolution, and with the
simulation paused and the camera still it keeps refining. Switch with `R` or `--quality path`.

## How the sky is made

`CloudSky.Record` runs these each frame:

1. **`WeatherSystem`** (C#, updated by the application) eases the cloud settings towards the chosen
   preset and moves every noise field by the wind. The fields move at slightly different
   velocities, so clouds build, change shape and dissolve instead of just sliding past.
2. **`WeatherMapPass`** (`weather.comp`) redraws a top-down map of where clouds are and how tall they grow.
3. **`SkyViewPass`** (`skyview.frag`) computes the colour of the clear sky for every direction into a
   small lookup table (Rayleigh + Mie scattering, ozone). Sunsets come out of this for free.
4. **A cloud integrator** draws the main cloud layer into an off-screen image (`CloudTargets`):
   - **`CloudMarchPass`** (`cloud_march.frag`), the fast one, or
   - **`CloudPathTracePass`** (`cloud_pathtrace.frag`), which first needs **`CloudBoxScene`**: a compute
     shader (`cloud_boxes.comp`) wraps the cloudy parts of the weather map in boxes and they are
     rebuilt into a ray-tracing acceleration structure. Rays traced through it are told where cloud
     can be, so light paths skip clear sky in one jump. The result is blended with the previous
     frames (`TemporalAccumulation`), following each piece of cloud as it drifts.
5. **`CompositePass`** (`composite.frag`) puts the picture together: sky and sun, the high cloud
   sheet, the main cloud layer and sun glare. The picture is light, not screen colour: the
   application's camera applies exposure and tone mapping to it together with everything else.
6. **`GroundLightPass`** (`ground_light.comp`) follows the sun's rays from 512 x 512 spots on the
   ground up through the cloud layer, and writes two maps: the sunlight and the skylight arriving
   at each spot. The dark patches in the first are the clouds' shadows.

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
| `ground_light.comp` | Sunlight and skylight on the ground, cloud shadows included |
| `noise_*.comp` | The noise textures, generated once at start-up |

## Project layout

```
src/SmartClouds/
├─ CloudSky.cs                The module's front door: the picture of the sky and the light on the ground
├─ Clouds/                    The weather: cloud settings, presets, wind and evolution
├─ Rendering/                 Per-frame uniforms, frame-to-frame accumulation
│  ├─ Passes/                 One class per pass (see "How the sky is made")
│  └─ Resources/              What the passes share: noise textures, cloud targets, the ray-tracing box scene
└─ Shaders/                   GLSL sources
   └─ include/                Shared code, one topic per file (never compiled on its own)
```

## Extending it

- **A cloud parameter**: add it to `Clouds/CloudSettings.cs`, to `Rendering/SceneUniforms.cs` and to
  `Shaders/include/frame.glsl` (the last two must stay field-for-field identical). If the weather
  should drive it, add it to `WeatherPreset` and to `WeatherSystem.WeatherValues`.
- **A weather preset**: add it to `Clouds/WeatherPreset.cs`; it gets the next number key automatically.
- **A render pass**: add a class in `Rendering/Passes/` and call it from `CloudSky.Record`.

## Tuning against real skies

The look was tuned by overlaying renders on photographs of a real sky. The photographs are not part
of this repository; to do the same with your own, put them in `docs/reference/` (git-ignored), render
the sky alone with matching framing and compare:

```powershell
SmartCore --no-lawn --weather broken --eye-height 2 --paused --advance 2000 --width 554 --height 1200 --fov 72 --yaw 126 --pitch 60 --screenshot render.png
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
- One volumetric cloud layer plus a thin high sheet: no rain, and the high sheet casts no shadow.

## Notes

- **The fast formula is fitted to the path tracer.** The constants in `cloud_lighting.glsl` were
  adjusted until the fast renderer's cloud brightness matched the path-traced result. If the
  density model changes, re-check one against the other (currently fast is up to 10/255 darker).
- **Wisps cost nothing per frame.** They are the fourth channel of the detail noise texture, which
  is generated once at start-up and was being sampled anyway.

## References

- Sébastien Hillaire, *A Scalable and Production Ready Sky and Atmosphere Rendering Technique* (2020)
- Sébastien Hillaire, *Physically Based Sky, Atmosphere and Cloud Rendering in Frostbite* (2016)
- Andrew Schneider, *The Real-time Volumetric Cloudscapes of Horizon: Zero Dawn* (2015) and
  *Nubis: Authoring Real-Time Volumetric Cloudscapes with the Decima Engine* (2017)
- Magnus Wrenninge, Chris Kulla and Viktor Lundqvist, *Oz: The Great and Volumetric* (2013)
