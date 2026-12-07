# Smart Earth

Ground that can be worked: dug into with a spade, heaped up, raked. A module of
[Smart Core](../../README.md) - it keeps what has been done to the ground, draws the bare earth that
shows where it has been done, and tells the lawn where the lawn is gone.

![A garden someone has been busy in](../../docs/earth/images/garden.jpg)

## Highlights

- **Earth is neither made nor lost.** A spadeful out of the ground is so many litres in the pack;
  tipped out again it is the same litres as a heap; raking a heap flat only moves it.
- **Heaps and holes that settle.** Loose earth runs out to the slope it will lie at (about 36°),
  the cut side of a hole stands steeper (55°), and no two handfuls hold quite alike - so a heap is a
  heap and not a cone.
- **Two earths.** Topsoil for the first 22 cm - dark, crumbly, clods and fine roots - and under it
  a gravelly earth: coarse sand packed with small stones of every colour. Dig deep enough and the
  hole shows both, and so does what came out of it.
- **Clods and stones are things, not paint.** Near the camera every clod and every stone is a lump
  of its own with its own shape, standing on the ground as the blades of the lawn stand beside it;
  the crumbs and grit too small for that are made a pixel at a time, each lit on its own slope and
  in the shadow of its neighbours.
- **The lawn gives way.** Where a rake has been, the blades thin out and go, raggedly, and some of
  the dead grass stays lying on the bare earth.
- **It only costs what is there.** Nothing is stored or drawn for ground nobody has touched; a hole
  in a lawn costs a hole's worth, however big the lawn.

## Gallery

| | |
|---|---|
| ![A heap](../../docs/earth/images/heap.jpg) **A heap of topsoil, from low down** | ![Dug over](../../docs/earth/images/dug-over.jpg) **A patch dug over** |
| ![A hole](../../docs/earth/images/hole.jpg) **A hole through the topsoil, and what came out of it** | ![A raked bed](../../docs/earth/images/raked-bed.jpg) **A bed raked out of the lawn** |
| ![Spade in hand](../../docs/earth/images/spade.jpg) **Spade in hand** | |

## Working the ground

| | |
|---|---|
| **Spade** (slot 3) | left: dig a spadeful, into the pack - hold to go on; right: tip a spadeful back out; `R`: which earth |
| **Rake** (slot 4) | hold left: rake where you look - lawn comes off, heaps go level; hold right: rake wide |
| **Earth in hand** | put a stack of earth from the pack into a slot of the hand: left tips it out, a spadeful at a time |
| **Pack** (`I`) | 24 places besides the hand's 8. Click picks a thing up, click puts it down - on a stack of its own kind it runs together; `Shift` + click takes half a stack |

A place holds up to 120 litres of one earth. Nothing is dug from under the road, a path or a slab,
and whatever is built on a heap or over a hole levels the ground under it. With `--plan <file>` the
ground and the pack are kept in files beside the plan's and are there again next time.

`--earth sample` starts in the garden of the pictures above.

## How it is made

**The ground** ([Ground/Earth.cs](Ground/Earth.cs)) is kept as what differs from level lawn, on a
grid of points 5 cm apart: how far the surface has gone up or down (to a tenth of a millimetre),
how much lawn is left, how loose the earth lies and which earth shows. The grid is in squares of
64 by 64 points - 20 KB each - and a square exists only once something in it has changed. Every
tool takes a patch of the grid out, works on it and puts it back: `Dig` takes a smooth hollow and
lets the sides fall in, `Drop` puts down a mound and lets it run out, `Rake` passes earth from each
point to its neighbours and takes the lawn off.

It is built to be worked every frame and to grow large:

- **A tool costs the same however much ground has been worked, and makes no garbage.** There is
  one patch, used over and over; the squares it lies over are looked up once, not once a point;
  earth is only followed where it is on the move; and whether ground is paved is only asked of the
  points a tool comes to. A spadeful dug is about 0.05 ms, one tipped out 0.1 to 0.3 ms, a frame
  of raking 0.02 ms.
- **Writing it out costs what changed.** Each square is packed on its own and its packing kept
  until the square changes, so writing the ground again after a spadeful packs one or two squares;
  the file itself is written by another thread, beside the old one and then in its place. Reading
  unpacks the squares on all the processors there are: 6,000 squares - a town's worth - in 70 ms.

**The picture of the ground** ([Rendering/EarthMap.cs](Rendering/EarthMap.cs)) is the same grid on
the GPU for 50 m round the camera: a texture that wraps, so nothing in it moves as the camera
walks, into which only the squares that changed or came into reach are copied - a frame in which
neither happened costs nothing there. The lawn is handed
this picture and nothing else (`WorkedGround` in Smart Grass): where it says the lawn is not whole,
blades go one by one and the lawn's own ground is left out.

**The mesh** ([Rendering/EarthBlocks.cs](Rendering/EarthBlocks.cs), `earth.vert`) is square blocks
of every size from 20 cm to 3.2 m, each the same grid of 32 by 32 quads lifted to the ground's
height: blocks a few millimetres to the quad at the camera's feet, a whole square of the grid far
off, and only where there is anything to draw. Towards the edge of the range its size is used in,
a block's every other vertex slides onto its neighbour, so that it meets the next size up vertex
for vertex and there are no cracks.

**The earth itself** (`earth.frag`, `include/earth_soil.glsl`) is layers of grains
(`include/earth_grains.glsl`): rounded lumps, one to each cell of a grid and big enough to overlap,
each pulled out of shape so that none is round, lit on its own slope and shadowed by the ones on
the sun's side of it. The two largest layers - clods and big clods, or stones - are also drawn as
lumps of their own near the camera (`earth_lumps.vert`): the grain of a cell says where a lump lies,
so the dark the ground's shader puts under it is its own shadow. On top lie roots, dead stems and
blades of dead grass (`include/earth_strands.glsl`), and where a pixel can no longer show a crumb
the earth is still grainy, never smooth.

**Light** is the same as everything else's: the sun and sky as the cloud module hands them over,
less the shade of solid things - into whose map the heaps and holes are drawn too, so a heap
shades the lawn behind it and the side of a hole its floor.

## Project layout

```
Ground/      Earth (the ground as it has been worked), DugGround (what is walked on), a sample garden
Tools/       Groundwork (finding the spot, digging, tipping), Spade, Rake, SoilStack (earth that is carried)
Rendering/   EarthMap (the picture of the ground), EarthBlocks (what is drawn, how finely), uniforms and resources
Shaders/     earth.vert / .frag (the ground), earth_lumps.vert / .frag (clods and stones), earth_shade.vert (its shade)
  include/   earth_map, earth_blocks, earth_grains, earth_soil, earth_strands, earth_light, earth_noise
EarthRenderer.cs   the module: Prepare, RecordShade, Record
```

## Known limitations

- The ground is a surface with one height at each spot: no overhangs, no tunnels, and the side of a
  hole can be no steeper than its grid allows.
- Holes are at most 1.5 m deep and heaps 1.5 m high.
- The lawn does not grow back.
- Clods and stones are drawn as lumps of their own within a few metres only; further off they are
  shapes in the light, as the crumbs are everywhere.
- The blades of the lawn cast no shadow on bare earth beside them.
- Rain does nothing to it: no mud, no puddles in a hole.
