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
| ![A house of brick walls](../../docs/buildings/images/house.jpg) **A house on its slab: walls and openings (no roof yet)** | ![Build mode](../../docs/buildings/images/build-mode.jpg) **Build mode: the hammer in hand, and the piece about to be put down shown see-through where it is aimed** |
| ![The build wheel](../../docs/buildings/images/build-wheel.jpg) **The build wheel: hold the key, push the mouse to a piece, let go** | ![The wheel of bricks](../../docs/buildings/images/brick-wheel.jpg) **Brickwork is one thing on the build wheel, and opens a wheel of its own** |
| ![A fitted room](../../docs/buildings/images/fitted-room.jpg) **Fitted out: doors in their frames, a pair of them, skirtings, walls lined and painted** | ![Both faces of a door](../../docs/buildings/images/door-faces.jpg) **A door's two faces: bolection mouldings outside, sunk panels inside** |
| ![The wheel of openings](../../docs/buildings/images/openings-wheel.jpg) **Openings have a wheel of their own on the build wheel** | ![The wheel of paints](../../docs/buildings/images/paint-wheel.jpg) **The brush, and its wheel of paints** |
| ![A carpeted room](../../docs/buildings/images/carpet-room.jpg) **A room carpeted: lighter and darker where the pile leans one way or another** | ![The pile](../../docs/buildings/images/carpet-pile.jpg) **The pile from a hand's breadth away** |
| ![Carpet on stairs](../../docs/buildings/images/carpet-stairs.jpg) **Stairs take carpet a square at a time - here a different one on each** | ![The wheel of carpets](../../docs/buildings/images/carpet-wheel.jpg) **The flooring tool, and its wheel of carpets** |

![Kinds of brick](../../docs/buildings/images/kinds.jpg)
**Kinds of brick: buff, red, brown, cream, blue engineering, and red laid with burnt headers**

![Bonds](../../docs/buildings/images/bonds.jpg)
**The same bricks in other bonds: English, Flemish, header, English garden wall, Flemish garden wall, monk, stack**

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
  footpaths - it is the same concrete, from one shader file both modules include, lit by the
  same rule and standing as high, so that a path that is built and the footpath it runs into
  cannot be told apart.
- **Solid.** Every part is also a box to run into (`Estate.Obstacles`): walls stop the camera,
  doorways let it through, a slab is a step up, a low garden wall can be jumped onto. And every
  face is drawn once more as the sun sees it, into the engine's shade map: buildings shade the
  lawn, the road, the paths and each other, and sunlight comes through the window openings.
- **Kinds of brick, and bonds.** What colour a brick fires to is its clay and its kiln: iron makes
  it red, lime cream, manganese brown, a fire starved of air blue-grey. `Brickwork` has those five
  and the buff of the photographs, each with its own mortar and its own marks of the fire, and
  eight bonds to lay them in - stretcher, stack, header, English, Flemish, English garden wall,
  Flemish garden wall (Sussex) and monk - with the bricks laid end-on a different colour if
  wanted, which draws the bond as a pattern.
- **Built by hand, in the first person.** With the hammer in hand you look where a piece should
  go and it shows there on a grid, see-through, exactly as it would be built; one click puts it
  down and another takes it up. Floors, paths, walls, doors, windows, garden walls and piers are
  all pieces, taken from a build wheel, and so is the kind of brick. Pieces are not loose blocks:
  floors that touch become one pour, pieces of wall in a line one wall, walls that meet are bonded
  round the corner, and what is built is solid, shaded and bare of lawn at once.
- **Storeys, and nothing floats.** A slab can go a level up, across the tops of the walls - a
  roof, and the floor of the storey above - but only where it rests on the top of a wall or joins
  a slab that is there; a wall up there stands on a slab. And nothing that something rests on can
  be taken away from under it: the wall the roof needs stays, and says why. Slabs are painted
  like everything else, top and underside - a ceiling.
- **Stairs that line up.** A piece of stair is four concrete steps in one cell; the next piece
  goes where the flight ends, and four of them arrive at the storey above, level with its slab.
  One height of step from bottom to top, a waist of concrete sloping under them, and they are
  walked up like any steps. The slab above stays open over a flight: the stairs come up through it.
- **Tiled roofs, a tile at a time.** A cell of roof goes on the tops of the walls like a slab,
  and the cells that touch are one roof, hipped all round whatever outline they make. Where a
  wall stands under its edge it has eaves half a cell out past the wall, a fascia and gutter
  along them and a lining under them; where it does not - over the middle of a room, while it is
  being built - it stops at the cell's edge, and its underside is flat ceiling right up to there. Every
  tile is a shape of its own, not a picture of one: a broad roll and a narrow pan, a lower edge
  with its thickness, lying tilted on the course below; tiles cut along the hips and valleys;
  angular capping tiles along every hip and ridge. Set from a photograph of such a roof, one
  tile first.

  ![Roof tiles](../../docs/buildings/images/roof-tiles.jpg)
  ![A tiled house](../../docs/buildings/images/tiled-house.jpg)
  ![The street's houses under their roofs](../../docs/buildings/images/street-roofs.jpg)
- **Windows with frames and glass.** A window opening is tall - a low sill, a head two courses
  under the top of the wall, where the eaves come down to - and has a timber frame in it, a
  transom, fixed glass above and a sash below. Glass is seen through, mirrors the sky the more
  the flatter it is looked along, lets the sun in and keeps people out. The timber is white
  until it is painted, like a door's.
- **Mouldings with their own curve.** A skirting along the foot of a wall has its top edge
  rounded over, and a cornice along the top is a cove between the wall and the ceiling: each one
  outline drawn out along the wall as a shape of its own, not shading on a box, so its curve
  shows against what is behind it. Both are on the *Finishes* wheel, and take paint.

  ![A window](../../docs/buildings/images/window.jpg)
- **Under a roof it is indoors.** A room with a slab over it is not lit by the open sky: it
  gets a dim, even daylight with the blue gone out of it, sun through its openings, and its
  ceiling is not lit by the lawn. Out of doors nothing changes.
- **Cheap to draw.** Everything is a flat face out of one list on the GPU that
  changes only when the buildings do. A frame costs one small draw call per building in view,
  nearest first, and nothing for the rest.
- **Fitted out, and painted.** A doorway takes a door: a two-panel door in its frame, architraves
  mitred round it on both faces of the wall, a lever handle, three hinges - and two doorways side
  by side take a pair. It opens and shuts, and stops the way when it is shut. A wall's face can be
  lined and painted ("wallpaper"), and a skirting run along its foot. All of it is paint on
  boards: flat boxes, with the mouldings - a bolection standing proud, a sunk panel, a rounded
  edge - worked out per pixel as relief, like the bricks' joints, and every piece can be painted
  another colour with the brush.
- **Floors take a layer.** A floor is finished with something laid on it, a square at a time: one
  cell of a slab, or the four steps of a stair in one cell. Carpet so far - a short cut pile, every
  tuft a soft bundle of fibres leaning the way it was last brushed, so that a plain carpet is
  lighter here and darker there - in colours of its own, not the paints'. It lies 9 mm thick on
  the concrete, wraps over each tread and down each riser of a stair, and shows its edge where it
  stops. Other layers - a varnish, boards, tiles - are other kinds of the same thing
  (`Finishes/FloorCovering.cs`).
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
few sample pieces a step from the camera; `--no-buildings` leaves them out and `N` switches them
on and off.

## How it is drawn

1. **Faces.** `Estate` asks every part for its faces: the front and back of a wall cut into
   rectangles round its openings, its top, its ends, the sides, sill and head of every opening;
   the four sides and the top of a pier; the top and the edges of a slab, and its underside if
   it is raised; the treads, risers, sides and sloping underside of a stair. A face
   (`Structure/Face.cs`, 96 bytes) is a corner, two edges, where it lies in the pattern its units
   are laid in, and which material. It has four corners, or - one of them cut off - three: the
   side of a stair under its steps is made of those. The default street is 11 buildings in 894 faces. The same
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
5. **Shaped pieces.** What is not flat - a roof tile, a capping tile - is in the same list,
   written down as a face is (a corner, two edges, how far each way), after a building's flat
   faces. `tile.vert` makes a small mesh of each (24 strips across, 4 rows along: the shape is a
   function in `include/tile_shape.glsl`, there is still no vertex buffer) and `tile.frag` gives
   it its concrete - sand, bloom, the dirt in the pans - and lights it: by the sun as the tile's
   own curve faces it and as the rolls and butts round it stand in its way, by the sky as far
   as the point lies open. A tile cut along a hip keeps only its own side of the cut. Tiles
   cast no shade of their own: the deck under them does, which is flat. Beyond 140 m they are
   not drawn, and the deck - their colour - stands for them.
6. **Glass** is flat faces again, kept after the others and drawn last with `glass.frag`, the
   furthest building first, laid over what is behind: what the pane mirrors and the dust on it
   cover that much of it, and the rest shows through.
7. **`wall_overhead.vert`** draws what roofs - faces that are level and wide: slabs, the
   undersides of stairs - once more from straight above, depth only, into a map of what is
   overhead, round the camera (64 m each way, 6 cm to a texel). `building_light.glsl` asks it of
   every point: with roof straight over it the point is indoors, and the sky's light and the
   lawn's give way to a room's (`INDOORS_...`); with none, but roof most of the way round - the
   floor at the foot of a stair's well - it gets a share of the sky. The map cannot see walls,
   so the sky is never let in sideways under a roof: no light leaks along the foot of a wall,
   and none comes in at a window but the sun's. Narrow level faces - the top of a wall, the wall
   over a doorway - roof nothing, so a scene with no slab overhead is drawn exactly as before.

The brick itself is in four files under `Shaders/include`:

| File | What is in it |
| --- | --- |
| `coursing.glsl` | Which unit a point belongs to, by the rule of the bond (stretcher, stack, English, Flemish) - in the side of a wall, on its top, on the top of a pier - and how much of any stretch of wall is joint |
| `brick_face.glsl` | The face of one brick as relief: skin, wire lines, cracks, pits, specks |
| `mortar.glsl` | The joint: how far the mortar is set back, its sand, the shadow of the brick's edge |
| `brickwork.glsl` | The brick as a whole - colour, where it was laid, its outline - and the putting together, near and far |
| `carpet.glsl` | Carpet: the tops of the tufts as they lie over one another, the strands and fibres along their lean, which way the pile leans from place to place and how that lightens and darkens it |
| `painted.glsl` | Paint and bright metal: the shape worked into a face - a door's panels and mouldings, an architrave, a skirting, a wall's flat lining - as height, from which follow its lean, its hollows and the shade of one moulding on the next; the marks of brush and roller; a handle's plate and lever |

Concrete is one more file, `concrete_slab.glsl`, which divides a face into its slabs and hands
each point to `SmartEngine/Shaders/shared/concrete_surface.glsl` - the concrete of the street's
footpaths, moved there so that both modules draw the same. What it mirrors of the sun and the
sky is shared as well (`shared/mirrored_light.glsl`). A slab says what lies beyond each of its
edges (`Slab.GroundAt`, `Slab.JoinedAt`); concrete poured in one piece has no grooves at all.

`Brickwork` (C#) holds what differs from one kind of brickwork to the next: the size of the
bricks and joints and the bond, the colours of clay and mortar, how deep the joints are tooled,
how much bricks differ, how many the kiln marked and what colour that left them, what colour the
bricks laid end-on are, and how weathered the wall is. `Brickwork.Buff` is the brickwork of the
reference photos. `Red`, `Brown`, `Cream`, `Blue` and `RedWithDarkHeaders` were set from what such
bricks are known to look like, not measured against photographs.

## Building by hand

```csharp
var build = new BuildMode(standing: neighbourhood.Buildings, plan);   // what is there already stays
...
hand.Put(0, new Hammer(build));                                       // building is what the hammer does
...
ui.Begin(input, screenSize);
bool wheelUp = hand.Frame(ui, camera, new HandInput(Use: leftHeld, AltUse: rightHeld, Menu: tabHeld, Look: mouseMoved, Turn: rPressed));
ui.End();                                                             // while the wheel is up the mouse is its, not the camera's
renderer.Draw(build.Estate, preview: build.Ghost, ui.Draw);
if (build.Version != seen) { walker.Obstacles = new ObstacleField(build.Estate.Obstacles); seen = build.Version; }
```

Three things, each knowing nothing of the others' insides:

- **`GridPlan`** is what has been built: floors, pieces of wall and piers on a grid of cells 1.2 m
  square (five bricks), put down and taken up one at a time, and written to a few lines of text
  to be kept. `ToBuilding` turns it into real parts. Floors in a row become one slab and all of
  a height one pour. A piece of path is one slab of paving the size of its cell, its grooves on
  the lines of the grid, and every edge of it is finished for what lies beyond: tooled smooth
  and dirty where the ground comes up to it, grooved where more path goes on - or the street's
  footpath, which the plan is told of (`AlsoPaved`). The slab of a house reaches half a wall's
  thickness past the grid's lines, so that the walls on them stand on it.
- **Walls stand on the lines of the grid** (`GridWalls`): a piece of wall runs from one corner
  of the grid to the next, half its thickness either side of the line, and is the same piece
  whichever of the two cells beside it was aimed at. Pieces of a kind in a row are one `Wall`,
  standing on the floor if there is one. Where lines cross, the walls on them share the square
  in the middle: one that runs straight through has it; two of a kind at a right angle are joined
  as a corner, the bond carried round it course by course; anything else stops against what
  stands. So everything falls half a wall's thickness from the lines, on both sides alike: a
  doorway is exactly as wide as the room between two walls standing on the lines beside it. An
  opening takes the whole of its piece between those squares, and the same opening in the next
  piece along is the same opening, twice as wide: two doors side by side are a double door.
  Ten thousand random plans all make a building.
- **A plan is turned into buildings a chunk at a time.** A chunk is eight cells square; what
  begins in it - a row of floor at its western end, a wall at its western or northern - is one
  `Building`, the same whichever chunks were made before it. A change marks the chunks it can
  alter (the walls joined round corners to the one changed, wherever they begin), and only
  those are made again: 66,000 random changes, each followed by making only what was marked,
  come to exactly the plan made from nothing every time.
- **Levels.** A cell has a level (`Cell.Level`): 0 on the ground, 1 across the tops of the
  ground floor's walls, and so on up, 2.72 m apart (`GridPlan.LevelHeight`: the slab and thirty
  courses). A floor a level up is a slab with an underside (`Slab.Base`); walls on it stand on
  it; everything that worked on the ground works up there, kept apart level by level. A chunk
  holds every level of its eight cells square.
- **What rests on what** is one question asked of every change (`GridPlan.SoundIf`): with the
  change made - as if - is everything round it still sound? A floor up a level has to be the
  slab of a house, held up - joined through the floors of its level to one that rests on a wall
  whose top is where the level begins, or on the top of a flight of stairs that arrives at it -
  and not where stairs come up; a wall up there needs a
  slab under it; a flight needs the slab it starts on. So a slab is laid from the top of a wall
  or beside another slab, a wall that holds the roof can be given a window but not made low or
  taken away while it is the last, and the ground slab cannot be pulled from under a wall that
  carries something. A piece says in a few words why it cannot go, or stay
  (`BuildPiece.CannotPlace`, `CannotRemove`): build mode outlines it in red and shows the words.
  After each of 66,000 random changes - rooms, roofs, walls on roofs, stairs, things taken away -
  a check that works it out afresh found nothing resting on nothing.
- **Stairs** are pieces too (`StairBuild`, `GridPlan.SetStair`, `Structure/Steps.cs`): four
  steps to a cell, 170 mm up and 300 mm along, so that four pieces are one level. The first of a
  flight goes on a slab and climbs the way the builder looks; the next goes where the flight
  ends - looking there shows it (`GridPlan.StairLookedAt`) - and the last is short by half a
  wall's thickness, where the slab it arrives at reaches over the line. The underside slopes
  one riser below the line of the steps' inner corners, so the first piece is solid under its
  first step and the waist leaves the floor at the foot of its second. The top piece of a
  flight is the one that can be taken up.
- **Roofs** are cells too (`RoofBuild`; a `FloorPiece` that is a roof): they rest on wall tops
  and join each other as slabs do, and nothing stands on them. Cells within a cell of each other
  are one roof (`GridPlan.RoofFrom`), built whole with its first cell as a `Roofing/HipRoof`: on a
  grid of half cells every corner is so many half cells in from the roof's edge, measured square
  to the nearer side, and that is its height - a roof of one pitch over an outline of right
  angles. A square the height rises one way across is one plane; one with three corners alike
  and the fourth a step higher has a hip across it, a step lower a valley. It rises 5 in 12, so
  half a cell on plan is two courses of tiles up the slope and two tiles along the eaves. Roofs
  over 2,000 random sets of cells all come out; rebuilt chunk by chunk they match the whole.
- **Windows** come with the opening (`Finishes/Joinery.Window`, `Structure/Pane.cs`): a frame, a
  light to each piece of wall the opening takes up with mullions between, and their panes.
- **`BuildPiece`** is one kind of thing to put down: where it would go for a spot that is aimed at
  (a wall on the nearest line of the cell aimed at), the room it takes up, the part it would
  be there by itself (`Preview`), and how it enters and leaves the plan. `FloorBuild`, `WallBuild`,
  `StairBuild` and `PierBuild` cover the pieces on the build wheel that are not fitted to a wall.
  A floor looked up at goes on the level overhead; looked down on from a slab, beside it.
- **`BuildMode`** aims along the camera's line of sight, puts down and takes up - again at every
  new place the aim comes to while a button is held, which lays a row - and makes a new `Estate`
  when the plan has changed. What piece, and of what brick, is chosen on the **build wheel**
  (`SmartEngine/Ui/Widgets/Wheels.cs`): while the menu key is held the mouse steers a pointer
  round a ring of the pieces instead of the camera, and letting go takes the one pointed at;
  a tap leaves the wheel up to be clicked on. *Brickwork* is one of the things on the wheel and
  opens a second, of the kinds of brick with their colours.
- **The preview.** `BuildMode.Ghost` is the piece in hand where it is aimed, as an `Estate` of its
  own with the one part in it - the same bricks, bond and openings it will have, standing on the
  floor if there is one - made again only when the aim comes to another place. `BuildingRenderer`
  draws it after the buildings with the same shaders, blended over what is behind; its faces go
  into a small list that belongs to the frame in flight, so showing another piece every frame
  waits for nothing. It casts no shade and is in nobody's way until it is built. Where a piece
  already stands there is nothing to show but its outline.
- **What is fitted to a wall** is kept by the face of the piece it is on (`WallFace`): a door
  (`DoorPiece`: its paint, its frame's, which way it opens, whether it stands open), a lining, a
  skirting. `GridWalls` turns them into parts with the wall they belong to: a lining is a stretch
  of the wall's own face painted instead of laid (`Wall.FrontLinings`), a door and a skirting are
  boards (`Finishes/Joinery.cs`, `Structure/Board.cs`). `DoorBuild` and `FinishBuild` are the
  pieces for them; a piece now aims by what is looked at (`BuildAim`, `GridPlan.LookAt`), so a
  window is cut into a wall, or a wall papered, by looking at the wall. A door that is pushed
  swings over half a second, its chunk made again each frame of that.
- **`PaintBrush`** is the second item: it finds what is looked at (`GridPlan.LookAt`,
  `FloorLookedAt`), says what it is - a door, its frame, a window, a skirting, a cornice, a lined wall, the top of
  a slab, a ceiling, a piece of stair (its steps, or what is under and beside them: the four steps in one cell, not the whole flight), bare brick - and changes its paint in the plan. Paints are a list (`Finishes/Paint.cs`), kept in the plan by number. What is carpeted it leaves alone.
- **`Flooring`** is the item that lays what a floor is finished with: it finds the square of floor or
  of stair looked down on (`FloorLookedAt`, `StairLookedAt`) and lays the covering on the tool there
  (`GridPlan.CoverFloor`, `CoverStair`), or takes up what is there. Coverings are a list of their own
  (`Finishes/FloorCovering.cs`), kept in the plan by number, last on a floor's or a stair's line; a
  row of floor is cut into slabs where its covering changes, and a covered slab or stair has the
  faces of its covering besides its own (`Structure/Slab.cs`, `Steps.cs`).
- **`Hammer`** is the item that builds (`SmartEngine/Items`): in the hand's first slot, and build
  mode for as long as it is in hand. Build mode takes its orders as a `HandInput`, as every item
  does, so it does not care which keys they came from; `HandKeys` tells it what to call them.

Driven by a made-up camera and made-up buttons, a frame with the hammer in hand takes 10
microseconds and allocates nothing while the aim stays on one place; the build wheel takes 5.

The application's own neighbourhood is such a plan too (`SmartCore/App/Neighbourhood.cs`): its
houses, fences and paths are put down piece by piece on the grid, so they line up with whatever
is built next to them and can be altered like it; and the street's footpaths lie on lines of the
grid, so a path laid up to one meets it edge to edge.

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
1.1 ms; moving a walker through the obstacles costs under a microsecond.

### How it scales

Towns of identical brick houses, each with its partition, path, fence and piers (102 pieces a
house), built from a plan. What matters is that neither a frame nor a piece put down costs more
for what has been built somewhere else:

| Built | Pieces | A piece put down (processor) | A frame, along a street | A frame, from 40 m up |
| --- | --- | --- | --- | --- |
| nothing | | | 9.6 ms | 2.4 ms |
| 64 houses | 6,528 | 0.17 ms | | |
| 256 houses | 26,112 | 0.38 ms | | |
| 1,024 houses | 104,448 | 0.71 ms | 10.0 ms | 3.7 ms |
| 4,096 houses | 417,792 | 1.9 ms | 10.6 ms | 5.9 ms |

Three things make it so. What is built is drawn a chunk at a time, nearest first, and chunks out
of view cost nothing. Putting a piece down makes again only the chunk it is in, and whatever is
joined to it: an `Estate` shares with the one before it everything that did not change, the GPU is
sent only the new chunk's faces, into room no frame is reading, and nothing waits for it. And
what is solid is kept as a group to each chunk (`ObstacleGroups`), of which a walker meets only
the ones beside it. Before, all three were done for everything at every piece: at 1,024 houses a
piece cost 117 ms and the buildings 1.6 ms a frame wherever one looked; at 4,096, 350 ms and 6 ms.

## Known limitations

- A tiled roof is hipped all round at one pitch: no gables, no dormers, no chimneys, and the
  slab roof is the only flat one. Its tiles are one kind and one colour, set from one photograph
  taken from the street: nothing was measured on a tile in the hand. Valleys have no tray,
  the eaves' gutters no downpipes, and where the tiles stop being drawn in the distance the roof
  goes flat. A roof can be walked on as steps a quarter of a metre high, not as a slope.
- Windows are one size to a piece of wall (1.09 m wide, where the photograph's are 0.87) and
  one design; the sash does not open, and the sill is a flat course of brick where the
  photograph's slopes. Glass mirrors the sky and the ground as plain colours, not what is
  actually there; there are no blinds or curtains.
- Skirtings and cornices come in one outline each, and where two runs meet at an outside corner
  they are not carried round it. The light indoors is one even level for the whole room, set by eye and not measured: it
  does not brighten towards a window or darken in a far corner, and the only light that comes in
  at an opening is the sun's. A wall beside the well of a stair is lit by the sky, as out of doors.
- What holds a slab up is a wall under any part of the slabs it is joined to, however far away:
  nothing is worked out about spans. Piers hold nothing up, and stand on the ground only.
- Stairs are straight flights of one cell's width with no handrail. The slab above must be open
  over all four pieces of a flight, though a real stair needs less.
- A door is 1,020 mm wide, the widest standard leaf, because a piece of wall is 1.2 m: the door in
  the reference photos is 820. Its two faces are the two in those photos; the paint is even,
  where the photos' is a patchy undercoat. The sides of openings in a lined wall still show brick.
- "Wallpaper" is a painted lining: one colour to a face of a piece, no patterns. Of the paints only
  the white and the beige were measured from photographs.
- Building by hand is on a grid square to the world: no walls at an angle, no partition walls
  meeting the middle of another (they stand, but are not bonded in), and every piece of wall is
  one height or the other.
- Only the buff brick was matched to photographs. The other kinds are plausible, not measured.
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
