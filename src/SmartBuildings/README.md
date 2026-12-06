# Smart Buildings

The buildings of [Smart Core](../../README.md): walls, piers, slabs, and the houses and garden
walls made of them, in whatever they are built of. Brick is the first kind, concrete laid in
slabs the second. A module, not a program of its own: it adds buildings to a scene someone else
has started, lit by whatever light it is told reaches the ground. What it builds is solid: it
casts shadows on everything else and stops whoever walks into it.

![One brick and its joints](../../docs/buildings/images/one-brick.jpg)

| | |
| --- | --- |
| ![A corner of a brick wall](../../docs/buildings/images/corner.jpg) **Bond carried round a corner, an opening with its reveals** | ![A wall close by](../../docs/buildings/images/wall.jpg) **A wall from a step away** |
| ![A house of brick walls](../../docs/buildings/images/house.jpg) **A house: walls and openings (no roof yet)** | ![English and Flemish bond](../../docs/buildings/images/bonds.jpg) **The same bricks in English and Flemish bond** |

## Highlights

- **A core, and kinds of building on it.** Where walls stand, how high, with what openings, how
  they meet at corners: that is the core (`Structure/`), and it knows nothing about bricks. What a
  wall is built of is a `BuildingMaterial`; `Brickwork` is the first, and the next - blocks, boards,
  render - plugs in beside it.
- **Set out in whole units.** `BuildingPlan` takes sizes in metres and brings them to the
  bricklayer's grid - half a brick and its joint along, one course up - so walls meet at corners,
  stop at openings and finish at the top without a cut brick, and stretcher bond carries on round
  every corner, as it does in a real wall.
- **One brick at a time.** No texture is painted or stored. Every brick is worked out from where
  it lies in its wall: its colour out of the kiln, exactly where the bricklayer set it, its
  rounded corners and broken edges; on its face a gritty fired skin, the wire's fine lines,
  hairline cracks, pits, iron spots and pale flecks. No two bricks crack alike, and most hardly at all.
- **Relief, not paint.** Each of those is a shape with a depth - a slit, a hollow, a ridge - and
  it is the light on the shape that draws it: the normal of every pixel comes from the relief, so
  a low sun picks out cracks and pits, and a wall in shade loses them.
- **Mortar that was tooled.** Joints are pressed back behind the bricks, sandy, streaked the way
  the iron dragged them, with the thin sharp line of shadow under the brick above that a real
  joint has in sun.
- **Near and far agree.** Close up a joint is drawn from the brick's edge; from across the street a
  wall is so much brick and so much mortar, lit as the joints would be on average. A wall is as
  bright at 60 m as at 1 m (within 4%).
- **Tops that are the course from above.** The top of a wall, a sill, the top of a pier show the
  very bricks of the course below them as they lie - a pier's four bricks round its middle, a
  thick wall's headers running through - so every joint on top meets its joint in the side.
- **A house stands on its slab.** `Floor` pours one slab under an outline, in one piece however
  many corners it has, and lifts the walls onto it: the slab's edge shows under the brickwork all
  round, and its top is the floor inside. Paths and drives are slabs too, grooved like the street's
  footpaths - it is the same concrete, from one shader file both modules include.
- **Solid.** Every part is also a box to run into (`Estate.Obstacles`): walls stop the camera,
  doorways let it through, a slab is a step up, a low garden wall can be jumped onto. And every
  face is drawn once more as the sun sees it, into the engine's shade map: buildings shade the
  lawn, the road, the paths and each other, and sunlight comes through the window openings.
- **Cheap to draw.** Everything is a flat four-cornered face out of one list on the GPU that
  changes only when the buildings do. A frame costs one small draw call per building in view,
  nearest first, and nothing for the rest.
- **Lit from outside.** Buildings have no sun or sky of their own; cloud shadows cross them.
- **Tuned against photographs.** Colours, joints and the spread from brick to brick were set by
  measuring renders against photos of a real brick wall with `tools/compare_wall.py`, and the face
  of the brick by looking at one brick next to a close-up photo of one.

## Using it

A building is a list of parts. The easy way to make one is a plan:

```csharp
Brickwork brick = Brickwork.Buff;

Building cottage = new BuildingPlan("Cottage", brick)
    // The outside of the house, corner to corner, anticlockwise as on a map; 2.6 m high.
    .Outline(2.6f, new(0f, 0f), new(9.6f, 0f), new(9.6f, -7.2f), new(0f, -7.2f))
    .Window(side: 0, at: 1.2f, width: 1.8f)      // side 0 is the first side listed: the front
    .Door(side: 0, at: 4.32f, width: 0.96f)
    .Window(side: 1, at: 1.44f)
    .Floor(Concrete.InOnePiece)                  // the slab it stands on; lifts the walls onto it
    .Build()
    .Placed(new Vector2(-34f, -28f), turnDegrees: 0f);

Building fence = new BuildingPlan("Front fence", brick)
    .Fence(new Vector2(-38f, -22f), new Vector2(-30f, -22f), height: 0.6f, pierHeight: 0.78f)
    .Slab(new Vector2(-29.6f, -22f), Vector2.UnitX, 1.2f, 6f, Concrete.Paving)   // a path, in grooved slabs
    .Build();

var estate = new Estate([cottage, fence]);       // turns everything into faces, once
```

```csharp
var shadows = new SolidShadows(ctx);             // the engine's: the shade of solid things
var buildings = new BuildingRenderer(ctx, scene.Samples, sky, shadows.Map);
buildings.Estate = estate;                       // between frames; only when it changes
...
SolidShade shade = shadows.Begin(cmd, camera, sun);
buildings.RecordShade(in frame, in shade);       // the buildings as the sun sees them
shadows.End(cmd);
...                                              // the ground, drawn with that shade; leave estate.Paving bare
buildings.Record(in frame, scene, camera, sun, sky, in shade);

walker.Obstacles = new ObstacleField(estate.Obstacles);   // and the camera runs into them
```

`BuildingPlan` has `Outline` (walls round any right-angled outline, joined at the corners), `Floor`
(the slab under it), `Wall` (one standing alone), `Pier`, `Fence` (a wall between piers), `Slab`,
and `Opening` / `Door` / `Window`. Underneath are the parts themselves - `Wall`, `Pier`, `Slab` -
which can be made directly with any position, thickness and bond.

In the application `--buildings Street` (the default) puts brick houses and front fences along the
far side of the street and a house with a garden wall on this side; `--buildings Yard` stands a
few sample pieces a step from the camera; `--no-buildings` leaves them out and `B` switches them
on and off.

## How it is drawn

1. **Faces.** `Estate` asks every part for its faces: the front and back of a wall cut into
   rectangles round its openings, its top, its ends, the sides, sill and head of every opening;
   the four sides and the top of a pier; the top and the edges of a slab. A face
   (`Structure/Face.cs`, 96 bytes) is a corner, two edges, where it lies in the pattern its units
   are laid in, and which material. The default street is 11 buildings in 894 faces. The same
   pass over the parts collects their boxes (`Estate.Obstacles`) and the ground their slabs cover
   (`Estate.Paving`).
2. **`wall.vert`.** No vertex buffer: the instance number says which face, the vertex number which
   corner. A face that looks away from the camera is dropped here.
3. **`wall.frag`.** Finds the point in the wall's pattern, asks the face's material what that point
   sends back of the sun's light and of the light from all round (`include/surface.glsl`), and
   lights it from the sky's ground-light maps: the sun as much as the face is turned to it and
   nothing solid stands in its way, the sky as much as it faces that, and the sunlit ground as
   much as it faces that.
4. **`wall_shadow.vert`** draws the same faces as the sun sees them, depth only, into the engine's
   shade map (`SolidShadows`), which the lawn, the road and the buildings then all look up.

The brick itself is in four files under `Shaders/include`:

| File | What is in it |
| --- | --- |
| `coursing.glsl` | Which unit a point belongs to, by the rule of the bond (stretcher, stack, English, Flemish) - in the side of a wall, on its top, on the top of a pier - and how much of any stretch of wall is joint |
| `brick_face.glsl` | The face of one brick as relief: skin, wire lines, cracks, pits, specks |
| `mortar.glsl` | The joint: how far the mortar is set back, its sand, the shadow of the brick's edge |
| `brickwork.glsl` | The brick as a whole - colour, where it was laid, its outline - and the putting together, near and far |

Concrete is one more file, `concrete_slab.glsl`, which divides a face into its slabs and hands
each point to `SmartEngine/Shaders/shared/concrete_surface.glsl` - the concrete of the street's
footpaths, moved there so that both modules draw the same.

`Brickwork` (C#) holds what differs from one kind of brickwork to the next: the size of the
bricks and joints and the bond, the colours of clay and mortar, how deep the joints are tooled,
how much bricks differ, how many the kiln marked, and how weathered the wall is. `Brickwork.Buff`
is the brickwork of the reference photos; `Brickwork.Red` is a variation that was not matched to
anything.

## Adding a kind of building

Concrete was added this way.

1. A record deriving from `BuildingMaterial` with its `Coursing` (unit sizes, joint, bond).
2. A number for it in `MaterialKind` and a table in `MaterialTable`, handed to the shaders in
   `BuildingUniforms`.
3. A shader include with one function that returns a `Surface` for a point of a face, and a case
   for it in `wall.frag`.

Nothing in `Structure/` changes: plans, walls, corners, openings, collisions and shadows work for
any material.

## Measured against the photos

`tools/compare_wall.py` puts a render next to a photo at the same scale and measures both: the
colour of brick and joint, the brightness across a joint, how much whole bricks differ, and how
much a face varies at each size. Against a photo of the wall in afternoon sun, white balanced by
the painted boards beside it, with the render exposed like the photo:

| | Photo | Render |
| --- | --- | --- |
| Brick (0-255) | 203 170 141 | 201 171 144 |
| Middle of a joint | 154 123 98 | 155 125 98 |
| Brick to brick, brightness | ±7-8% | ±6.6% |
| Brick to brick, redness / blueness | ±0.014 / ±0.012 | ±0.012 / ±0.011 |

These figures say the wall is right at arm's length and beyond. They say nothing about one brick
seen close: that was done by eye, a render of one brick beside a close-up photo of one.

## Performance

RTX 5080, Native AOT build, 8 samples per pixel:

| View | Without buildings | With buildings, slabs and their shadows |
| --- | --- | --- |
| Default view, 1600 x 900 (a path, houses across the street) | 117 fps | 125 fps |
| Facing the house, 1600 x 900 | 100 fps | 133 fps |
| Default view, 2560 x 1421 | 85 fps | 88 fps |

Buildings cost less than the lawn they hide. A brick wall filling a 2560 x 1421 screen costs about
1.1 ms; moving a walker through the obstacles costs a third of a microsecond.

## Known limitations

- No roofs, windows or doors yet: a house is its walls on its slab, and an opening is a hole.
- Outlines have right angles only. A wall standing alone can run any way.
- The shade map reaches 60 m from the camera at 3 cm to a texel: shadows further off are not
  drawn, and close up their edges are a few centimetres soft.
- Collisions are for someone on foot: flying goes through everything. A body is an upright
  cylinder and obstacles are upright boxes, so nothing leans or slopes.
- Bonds other than stretcher are right along a wall and on its top but do not turn corners properly.
- The colours rest on two assumptions: that the painted boards in the photos are white, and that
  the phone's picture is an honest record of brightness. Either could be off by a fifth.
- In full sun at the application's default exposure a pale brick wall comes out lighter and less
  saturated than in the close-up photos, which were exposed for the wall alone.
- Seen close, the brick is still tidier than the real one: fewer broken edges, no dirt, no mortar
  smeared on the faces.
