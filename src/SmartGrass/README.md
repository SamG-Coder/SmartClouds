# Smart Grass

The lawn of [Smart Core](../../README.md). Every blade is a piece of geometry grown on the GPU
from a recipe: there are no meshes, no textures painted by hand and no stored plants. A module,
not a program of its own: it draws the ground and everything on it in front of a picture of the
sky, lit by whatever light it is told reaches the ground.

![A parched lawn seen from standing height](../../docs/grass/images/parched.jpg)

## Highlights

- **A lawn, not a carpet.** Grass grows in tufts, living or dead; last year's dead grass lies in a
  mat of thatch over the soil; broad-leaved weeds push through. What a dry lawn looks like is the
  mix of the three.
- **Blade by blade.** Up close every strand is a curved, twisted ribbon with its own colour, sheen
  and translucency, casting its own shadow. The default lawn has about 60,000 of them to the
  square metre.
- **Endless and repeatable.** A plant depends only on where it stands, so the same lawn is there
  whenever you come back, and it runs to the horizon in every direction.
- **It moves and it changes.** Wind travels across the lawn in gusts, and the lawn blends from one
  state to another, greening up or drying out as you watch.
- **Lit from outside.** The lawn has no sun or sky of its own. It is handed a picture of the sky
  and two maps of the light on the ground, so cloud shadows and overcast light come for free.
- **Tuned against photographs.** Colours, sizes and densities were set by measuring renders against
  photos of a real lawn with `tools/compare_grass.py`.

## Gallery

Every image here is an unedited screenshot from the application (1600x900).

| | |
| --- | --- |
| ![Parched, looking down](../../docs/grass/images/parched-down.jpg) **Parched, looking straight down** | ![Close-up](../../docs/grass/images/closeup.jpg) **Parched, up close** |
| ![Patchy](../../docs/grass/images/patchy.jpg) **Patchy** | ![Mown](../../docs/grass/images/mown.jpg) **Mown** |
| ![Meadow](../../docs/images/core-meadow.jpg) **Meadow, in a breeze** | ![Bare](../../docs/grass/images/bare.jpg) **Bare** |

Lawn states are chosen with `--lawn <name>` or `F1` to `F5`; see the [main README](../../README.md)
for building, running and the other controls.

## How the lawn is made

Nothing about the lawn is stored. Three things describe it:

1. **The lawn map** says what grows where: a tiling texture with vitality, cover, vigour and thatch
   at every spot, redrawn each frame from the lawn's settings and a noise texture
   (`Shaders/lawn_map.comp`). It is what puts green patches next to dead ones.
2. **The recipe** says what one blade looks like. The ground is divided into cells, each cell has a
   fixed number of slots, and a slot's blade is worked out from random numbers seeded by the cell
   and the slot (`Shaders/include/plants.glsl`). Nothing else goes in, so the answer is always the same.
3. **The tile list** says which parts of the lawn to draw this frame. The ground is cut into
   40 cm tiles; the CPU lists the ones in view, sorted into four levels of detail by distance, and
   the ones that can cast a shadow into view (`Rendering/GrassField.cs`). That list is all the
   CPU sends.

A blade is then drawn without any vertex data at all: the vertex shader is told only "instance 5,731,
vertex 4", works out which slot of which cell of which tile that is, grows the blade, bends it in the
wind and returns one corner of its ribbon.

With distance each level of detail has half the blades of the one before, drawn wider so that they
cover the same ground. Thatch, whose strands are a millimetre or two wide, stops being drawn after
eight metres and the ground takes over its colour; beyond 32 metres the ground takes over the whole
lawn. The colours it takes over with were measured from the blades themselves, so no seam shows.

## On land

Handed land (`ILawnLand`: from [Smart World](../SmartWorld/README.md) in the game) the lawn is no
longer the plane y = 0 and no longer the same everywhere:

- The backdrop follows each pixel's ray over the land until it passes under it, then narrows the
  crossing down to a fraction of a millimetre; water on the ground is drawn where it stands, with
  the sky in it and its bed seen through it.
- Every tile of the list carries the ground under it, taken as flat, and what covers it there, so a
  blade stands on the slope and grows as that place says (`include/land.glsl`, `Cover`).
- What covers the ground sets what the lawn map only varied before, sorted as the world sorts it:
  - **grass** - how much is alive and how much of the ground it covers, how long it grows, and
    tussocks: clumps a hand or two across, fuller, longer and greener than the grass round them;
  - **litter** - dead grass, fallen gum leaves lying in drifts, bark chips and bits of twig, gravel,
    and stones of a few centimetres (lumps, not ribbons: each a small uneven dome sitting in the ground);
  - **herbs** - weeds, and creeping groundcover: a mat of small oval leaves with white flower heads;
  - **soil** - loam, a cracked crust, grey sandy soil, sand, stone or snow, or two of them mixed.
- Each kind is drawn only on the tiles where there is some of it (a tile list of its own), and as
  it fades out with distance the ground takes over its colour, as much of the ground as it hides.
- Without land everything is as before: the same lawn, measured the same.

## The passes

`LawnRenderer.Record` runs these each frame, after the sky's:

| Pass | What it does |
| --- | --- |
| `LawnMapPass` | Draws the lawn map (compute) |
| `ShadowPass` | Draws every blade that can cast a shadow into view, as seen from the sun, depth only. The map is fitted to those blades each frame: the closer the camera is to the ground, the finer the shadows |
| `ScenePass` | Draws the backdrop (one triangle: each pixel follows its own ray to the ground, or shows the sky's picture where there is none), then the blades in view, into a multisampled floating-point image. Blades thinner than a pixel are faded by alpha to coverage |

The lawn starts the scene and leaves it open: other modules add to it afterwards. Where the
application says the ground is paved (up to six `PavedStrip`s: a road, a path, a row of bricks;
and up to 32 `PavedPatch`es, rectangles: a slab, a floor),
nothing grows, and whoever paved it draws over the lawn's ground there. The result is light, not screen colour; the
application's camera turns it into the picture.

The shaders, one topic per file under `Shaders/include/`:

| File | Topic |
| --- | --- |
| `frame.glsl` | The per-frame uniform block (mirrors `Rendering/FrameUniforms.cs`) |
| `lawn.glsl` | The lawn map and the noise texture |
| `paving.glsl` | The strips and patches of ground that are not lawn (mirrors `Lawn/PavedStrip.cs`, `Lawn/PavedPatch.cs`) |
| `daylight.glsl` | The sky as the lawn sees it: its picture, and the sunlight and skylight at each spot |
| `materials.glsl` | Every colour: leaf, straw, soil, fallen leaves, bark, creepers, stones |
| `land.glsl` | The land, when there is one: its shape, and what covers it - sorted into grass, litter, herbs and soil |
| `soils.glsl` | The kinds of bare ground: loam, crust, grey sandy soil, sand, stone, snow |
| `plants.glsl` | What all the things that grow or lie share; it includes the three below |
| `grasses.glsl` | The grass: tufts, and tussocks made of them |
| `litter.glsl` | What lies on the ground: dead grass, fallen leaves, bark mulch, gravel and stones |
| `herbs.glsl` | Plants other than grass: weeds, creeping groundcover and its flowers |
| `blade.glsl` | A blade's shape: a ribbon bent along a curve |
| `wind.glsl` | Gusts, ripples and trembling |
| `layer.glsl`, `blade_vertex.glsl` | From instance and vertex number to a corner of a blade |
| `shadow.glsl` | Does the sun reach this point past the other blades - and past whatever solid stands by the lawn, which it is handed as a second map? |
| `ambient.glsl` | Light that does not come straight from the sun: sky, and what the plants hand on |
| `ground.glsl` | Soil, and the lawn from too far away to draw its blades |

## Project layout

```
src/SmartGrass/
├─ LawnRenderer.cs            The module's front door: draws the lawn in front of a sky it is handed
├─ Lawn/                      The lawn's state: settings, presets and the blend between them, wind; the strip left to a road
├─ Rendering/                 Per-frame uniforms, tile list, plant layers, shadow fit
│  ├─ Passes/                 One class per pass (see "The passes")
│  └─ Resources/              What the passes share: the lawn's and the sky's descriptor sets
└─ Shaders/                   GLSL sources
   └─ include/                Shared code, one topic per file (never compiled on its own)
```

## Extending it

- **A lawn preset**: add it to `Lawn/LawnPreset.cs`; it gets the next function key automatically.
- **A lawn parameter**: add it to `Lawn/LawnSettings.cs`, to `Rendering/FrameUniforms.cs` and to
  `Shaders/include/frame.glsl` (the last two must stay field-for-field identical), and to
  `LawnPreset` and `LawnSystem.LawnValues` if presets should drive it.
- **A kind of thing on the ground**: put it with its kind - `grasses.glsl`, `litter.glsl` or
  `herbs.glsl` - as a function that returns a `Blade`; give it a `KIND_` number in `layer.glsl`, call
  it from `growBlade()` in `blade_vertex.glsl`, add a `GrassLayer` for it in `Rendering/GrassLayer.cs`
  (with the `TileGroup` whose tiles it is drawn on), and a byte for how much of it there is in
  `LawnCover` and `land.glsl` (`Cover`) - and in whoever makes land. Give the ground its colour where
  it fades out (`litterOver` in `ground.glsl`).
- **A kind of soil**: a row in `soils.glsl` and in `Soil` in Smart World's `GroundCover.cs`.
- **A colour**: all of them are in `Shaders/include/materials.glsl`.

## Tuning against real lawns

The look was tuned against photographs of a dry lawn taken looking straight down. The photographs
are not part of this repository; to do the same with your own, put them in `docs/grass/reference/`
(git-ignored), render the same area of ground from straight above under a clear sky and compare:

```powershell
SmartCore --weather clear --time 12.6 --paused --width 1680 --height 880 --eye-height 1.0 --pitch -90 --fov 24.8 --screenshot render.png
python tools/compare_grass.py out.png docs/grass/reference/photo.jpg render.png --photo-scale 2.3 --render-scale 2.0
```

The two scales say how many pixels cover a millimetre of ground in each picture (anything of known
size in the photo gives you that; a render from height *h* with vertical field of view *f* covers
2 *h* tan(*f* / 2) from top to bottom). The tool brings both to the same scale, puts them side by side
with a map of how every pixel was classed, and prints for each: the share and colour of living leaf,
straw, bleached straw and shade; the spread of brightness; and how much contrast there is at each
size from a millimetre to six centimetres. Also look at a crop at the photo's own pixel scale: a
downscaled side-by-side hides whether tufts and strands are the right size.

Where the default lawn ended up against one of the photographs (84 x 44 cm of ground):

| | Photograph | Render |
| --- | --- | --- |
| Living leaf / straw / bleached / shade | 32% / 56% / 8% / 4% | 33% / 60% / 1% / 5% |
| Average colour (sRGB) | 164 154 127 | 159 150 119 |
| Brightness at 5, 25, 50, 75, 95% | 65, 115, 155, 196, 237 | 62, 117, 153, 188, 221 |
| Contrast at 1, 2, 4 mm | 15.3, 13.2, 10.6 | 14.4, 13.9, 10.2 |
| Contrast at 8, 16, 32, 64 mm | 8.2, 6.8, 6.1, 4.2 | 6.4, 4.1, 3.4, 3.0 |

## Known limitations

- The lawn is more even than a real one at the size of a hand: between one and six centimetres it
  has about half the contrast of the photographs (last row above). Real tufts crowd together and
  leave gaps more than these do.
- Tufts are a little too regular: more of a fan from one crown than the tangle of shoots real
  grass makes, and the brightest bleached straw of the photographs is missing.
- The ground is flat, and the soil is plain at very close range.
- Thatch is not drawn beyond eight metres and blades not beyond 32; past that the lawn is a flat
  colour, matched to the blades in tone but without their texture.
- The lawn map repeats every 25.6 metres. Patches blur into an average before the repeat shows from
  standing height, but from high above it can be seen.
- One shadow map covers the nearest nine metres; further away the blades' shadows on one another
  are an average, not drawn.
- Blades cannot be cut: a mown lawn is short grass, not grass with its tips cut square.

## References

- Eric Wohllaib, *Procedural Grass in "Ghost of Tsushima"*, GDC 2021: blades as curves generated
  per instance, grouped in clumps, thinned with distance.
- Klemens Jahrmann and Michael Wimmer, *Responsive Real-Time Grass Rendering for General 3D Scenes*,
  I3D 2017.
