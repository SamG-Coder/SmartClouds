# Smart Roads

The street of [Smart Core](../../README.md): asphalt, kerbs, painted lines, footpaths and a row of
bricks edging the lawn, with every stone of the road worked out where it lies. There are no textures painted by hand and nothing stored. A
module, not a program of its own: it adds a street to a scene someone else has started, on the
strip of ground the lawn leaves bare, lit by whatever light it is told reaches the ground.

![A worn street under scattered cloud](../../docs/road/images/street.jpg)

## Highlights

- **Stone by stone.** The road is chips of crushed rock set in bitumen. Every chip has its own
  outline, height, kind of rock and speckle, and its neighbours fit it, the way rolled chips do.
- **A road has a history.** One number, the wear, takes a spot from a new seal - sharp, clean
  chips standing in black bitumen - to an old one: tops ground flat and polished dark, the gaps
  filled to the brim with grey mastic, sand and grit, tan dust settled in the hollows.
- **Everything that happens to a street.** Wheel paths, bitumen bleeding up in black lumps where
  the tyres run, lengths laid on different days with sealed seams between them, a relaid strip
  along the channel, patches, crazing, lines that wear away in flakes.
- **Kerb and channel.** Weathered concrete with its joints, the dirty line where the rain runs,
  and old chewing gum.
- **Footpaths and edging.** Concrete laid a slab at a time, with tooled grooves, the float's arcs
  and the odd hairline crack; and rows of clay bricks set in the soil, no two quite in line. The
  slabs are 1.2 m long, cut a whole number of them from where the road starts: in the application
  that is the grid buildings are set out on, so a path built up to a footpath carries its
  grooves on, stands as high and - the concrete and what it mirrors being shared code - looks
  the same.
- **Endless and repeatable.** A chip depends only on where it lies, so the same road is there
  whenever you come back, and it runs to the horizon.
- **Lit from outside.** The road has no sun or sky of its own. Cloud shadows cross it; through
  cloud its light turns shadowless; in sun the polished chips glint.
- **Tuned against photographs.** Colours, sizes and proportions were set by measuring renders
  against photos of a real street with `tools/compare_road.py`.

## Gallery

Every image here is an unedited screenshot from the application (1600x900).

| | |
| --- | --- |
| ![Close up](../../docs/road/images/closeup.jpg) **From 40 cm** | ![Kerb](../../docs/road/images/kerb.jpg) **Kerb, channel and a relaid strip** |
| ![Line](../../docs/road/images/line.jpg) **A line, a few years old** | ![Fresh](../../docs/road/images/fresh.jpg) **Fresh** |
| ![Tired](../../docs/road/images/tired.jpg) **Tired** | ![From the lawn](../../docs/road/images/from-the-lawn.jpg) **From the lawn, towards evening** |
| ![Footpath](../../docs/road/images/footpath.jpg) **Footpath and brick edging** | ![Bricks](../../docs/road/images/bricks.jpg) **The bricks, up close** |
| ![Along the path](../../docs/road/images/along-the-path.jpg) **Along the footpath** | |

Road states are chosen with `--road <name>` or `F6` to `F8`; `--no-road` leaves the street out.
See the [main README](../../README.md) for building, running and the other controls.

## How the road is made

The mesh is next to nothing: a cross-section of nine points - kerb, channel, the middle of the
road, and the same again mirrored - swept along the street in 64 pieces, and four flat strips
beside it for the footpaths and the rows of bricks (`Shaders/road.vert`, no vertex buffer). Everything else happens per pixel, in road coordinates (metres across the
street, metres along it):

1. **The state of the surface** at that spot (`include/surface.glsl`): how worn it is, whether
   bitumen has come up, whether it lies in a crack, on a patch or on a line. This is where wheel
   paths, seams, patches and crazing come from. It is built from noise worked out from the
   position itself, so no stretch of road is the same as another; only grain finer than a chip
   comes from a small tiling texture (`road_noise.comp`, made at start-up).
2. **The chip** there (`include/stones.glsl`). The road is divided into squares, each square is
   dealt one chip, and a point belongs to the chip with the strongest claim on it. Borders between
   chips are straight lines, so chips are polygons, as broken rock is; their corners are rounded
   and their outlines pushed in and out a little. A chip rises steeply from its outline and
   rounds over into a top of a few flat facets. Wear grinds the top flat.
3. **What shows** (`include/asphalt.glsl`): bitumen fills the surface up to a level that rises
   with wear, so on a new road chips stand proud and nearly touch, and on an old one only their
   tops show, apart from each other, in a matrix packed with grit. Whichever is higher at a point,
   chip or matrix, is what you see.
4. **Light**: sunlight with the shadows chips cast on one another, skylight that reaches less far
   down between them, and what the surface mirrors - a broad sheen everywhere, a tight glint on
   polished tops.

Chips are drawn while a pixel is smaller than a chip. Beyond that the road becomes the average of
what they would have looked like - colour, shading and sheen measured from the chips themselves,
so no seam shows - with grain on top, as strong as photographs show unresolved chips to be.

| File | Topic |
| --- | --- |
| `road.vert` | The shape of the street |
| `road.frag` | Which material a pixel is, the rounding of the kerb, and the haze |
| `include/road_frame.glsl` | The per-frame uniform block (mirrors `Rendering/RoadUniforms.cs`) |
| `include/road_coordinates.glsl` | The road's own coordinates: metres across it, metres along it |
| `include/road_light.glsl` | The sky as the road sees it; when sunlight is a beam and when it is not; what a surface mirrors |
| `include/road_noise.glsl` | Grain (a small texture) and variation (worked out from position, never repeating) |
| `include/surface.glsl` | The road at every scale bigger than a chip: wear, tar, seams, patches, cracks |
| `include/markings.glsl` | The painted lines and how they wear |
| `include/chips.glsl` | One chip: outline, shape, wear |
| `include/road_materials.glsl` | Every colour of the asphalt: rock, mastic, grit, dust |
| `include/road_cover.glsl` | What time has left at a spot - age, dust, dirt, paint - worked out once per pixel |
| `include/asphalt.glsl` | What shows where, chip by chip, and how it is lit |
| `include/asphalt_afar.glsl` | The road too far away for chips: the measured average, its sheen and its grain |
| `include/concrete.glsl` | Kerbs and channels. (What concrete is, and the slabs it is laid in, is in `SmartEngine/Shaders/shared/concrete_surface.glsl`, shared with the buildings' slabs) |
| `include/footpath.glsl` | The footpaths: one slab after another along the road |
| `include/bricks.glsl` | The rows of edging bricks, brick by brick |

## Project layout

```
src/SmartRoads/
├─ RoadRenderer.cs            The module's front door: adds the street to a scene it is handed
├─ Road/                      Where the street runs and its cross-section; the state of its surface,
│                             presets and the blend between them
├─ Rendering/                 Per-frame uniforms, the noise texture and the sky's images
└─ Shaders/                   GLSL sources
   └─ include/                Shared code, one topic per file (never compiled on its own)
```

## Extending it

- **A road preset**: add it to `Road/RoadPreset.cs`; it gets the next function key automatically.
- **A surface parameter**: add it to `Road/RoadSettings.cs`, to `Rendering/RoadUniforms.cs` and to
  `Shaders/include/road_frame.glsl` (the last two must stay field-for-field identical).
- **Something that happens to roads** (potholes, oil stains, manhole covers): work it out in
  `roadStateAt()` in `surface.glsl`, as the patches and cracks are, and let `asphalt.glsl` draw it.
- **Another street**: `Road/RoadLayout.cs` says where it runs, how wide it is, where its lines are,
  and how wide its verges and footpaths are (a width of 0 leaves the footpaths out).
- **A colour**: all of them are at the top of `road_materials.glsl`, `concrete.glsl` and `bricks.glsl`.

## Tuning against a real street

The look was tuned against photographs of a street: close-ups from about 40 cm, and pictures from
standing height that take in road, kerb and lawn. The photographs are not part of this repository;
to do the same with your own, put them in `docs/road/reference/` (git-ignored), render the road from
straight above under cloud and compare:

```powershell
SmartCore --weather overcast --time 10.5 --paused --width 1680 --height 880 --eye-height 0.48 --south -13 --east 0.3 --pitch -90 --fov 24.8 --screenshot render.png
python tools/compare_road.py out.png docs/road/reference/photo.jpg render.png --photo-scale 8 --render-scale 4 --match-exposure
```

The two scales say how many pixels cover a millimetre of road in each picture. The tool brings both
to the same scale and exposure, puts them side by side with a map of how every pixel was classed,
and prints for each: the share of pale grit, of dark chip and of tar; the spread of brightness; and
how much contrast there is at each size from a millimetre to six centimetres. Also look at a pair
of crops at four pixels to the millimetre: the numbers can match while the picture does not.

Where the default road ended up against one of the close-ups (22 x 22 cm of road):

| | Photograph | Render |
| --- | --- | --- |
| Pale grit / dark chips | 2.1% / 16.6% | 1.3% / 17.4% |
| Average colour (sRGB) | 147 147 145 | 143 145 149 |
| Brightness at 5, 25, 50, 75, 95% | 101, 123, 144, 168, 202 | 102, 119, 144, 168, 196 |
| Contrast at 1, 2, 4 mm | 8.4, 8.2, 7.8 | 7.9, 8.5, 8.1 |
| Contrast at 8, 16, 32, 64 mm | 6.0, 3.6, 1.8, 1.2 | 5.5, 3.6, 2.4, 1.5 |

In a photograph that shows all three in soft light, the worn road is 1.2 times as bright as the
lawn beside it and the kerb 1.8 times as bright as the road; under cloud the render gives 1.2 and 1.8.
In photographs of a footpath beside a green lawn the concrete is 3.3 to 3.4 times as bright as the
grass, and the bricks 0.82 times as bright as the concrete; the render gives 3.7 and 0.81.

## Known limitations

- Up close it is still more of a drawing than a surface: chips have crisp outlines and flat tops,
  where real ones are pitted and merge into what they sit in. Pale grit is scarcer than in the
  photographs, and the road is a little more uneven than they are at the size of a hand.
- There are per-pixel normals (from the shape of every chip, and a grain-sized roughness), but
  shine is one of four fixed values - rock, polished rock, mastic, tar - not something that varies
  from point to point.
- The fresh seal was matched less closely than the worn road: its chips should be larger, and it
  has about two thirds of the contrast of the photographs between 4 and 16 mm.
- One straight street, level along its length, with no junctions, driveways, drains or covers.
  Footpaths and bricks are the same on both sides.
- The footpath and the bricks are flat: a brick has no sides, and casts no shadow on the soil.
  The concrete is plainer than a real path, whose finish and stains were only matched by eye.
- Chips are drawn only while a pixel is smaller than a chip: on a small window that is within two
  or three metres. Further away the grain is right in strength but is noise, not chips, and cracks
  are not drawn at all.
- The average that stands in for the chips at a distance matches them within a few per cent under
  cloud and in low sun, and is about 8% too bright in high sun.
- Positions along the street are single-precision numbers counted from where it starts: more than
  a kilometre or two along it the finest grain begins to break up.
- Nothing lies on the road - no leaves, no litter, no water. What casts a shadow on it are clouds,
  its own chips, and whatever solid the application has standing by it (the buildings).
- How the road compares with the lawn in full sun was not checked against a photograph, only
  under cloud. In sun the render's road is 1.6 times as bright as the lawn.
- The relaid strip and the fresh seal are darker than the photographs have them (the strip is
  1.05 times the lawn under cloud; the photograph says 1.3).
- The road's colours carry a correction for the sky module's sunlight (see `LIGHT_CORRECTION` in
  `asphalt.glsl`), which makes it a little blue under cloud.

## References

- Inigo Quilez, *Voronoi edges* (iquilezles.org): exact distance to the border of a cell, which
  the chips' outlines and the crazing are built on.
