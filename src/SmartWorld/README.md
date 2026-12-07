# Smart World

The maps a game is played on. There are two: **Flat**, level ground for ever, and **Biomes**, an
endless land made from a seed - seas, coasts, mountains, rivers that run down to the sea, and
kinds of country from ice cap to jungle. A module of [Smart Core](../../README.md).

![Four seeds, each 24 km across](../../docs/world/images/world-seeds.jpg)

*Four seeds, 24 km of each. Every picture here was drawn by the module itself
(`SmartCore --map biomes --seed 7 --world-picture map.png`).*

> **Where this stands.** `SmartCore --map biomes --seed 7` draws the land and walks on it: hills,
> rivers, seas and mountains, each kind of country with its own grass and bare ground. The street,
> buildings and the tools (hammer, brush, spade, rake, flooring) all still need level ground, so on
> the land there are none of them yet.

## Highlights

- **Nothing is stored and nothing is simulated.** What the world is like at a spot is worked out
  from the spot and the seed. Any square of it can be asked for at any time, in any order, on any
  thread, and it always meets its neighbours: two squares side by side differ along their shared
  edge by 0 mm.
- **Ground every 5 cm, not blocks of a metre.** The land is a height at every point, as finely as
  it is asked for. Underfoot that is the 5 cm (two inch) grid the spade and rake already work on.
- **Rivers that are connected, because the land is made that way.** Every valley leads to a lower
  one, streams join and widen, and most of the land drains to the sea - 92% of it over four seeds
  tried, from 83% to all of it; the rest drains to a lake. No river stops on a slope, none runs
  uphill, none narrows on its way down - not because a river was traced until it found the sea,
  but because the land is made with as few hollows as can be for it to be caught in.
- **Country that follows the climate.** Warmth falls with height, rain with distance from the
  sea and rises again against mountains and along rivers; what grows is read off the two, and one
  kind of country passes into the next over a few hundred metres rather than at a line.
- **Layers.** Land and sea, water, climate, biomes and the lie of the ground are five layers that
  each read only the ones before. A biome is a row of data; a map is an interface.

## Gallery

| | |
| --- | --- |
| ![24 km](../../docs/world/images/world-far.jpg) **24 km across.** Seas with their bays, ranges of mountains with snow on them, dry country and wet, and the rivers drawn in | ![4 km](../../docs/world/images/world-near.jpg) **4 km across.** Streams running together into rivers, hills between the valleys, beaches |
| ![Desert](../../docs/world/images/land-desert.jpg) **In the game: desert.** A cracked crust, sparse grass, a tussock or two | ![Steppe](../../docs/world/images/land-steppe.jpg) **In the game: cold steppe**, mountains behind |
| ![Tussocks](../../docs/world/images/land-tussocks.jpg) **Looking down in the desert:** tussocks, green and dead, on the crust | ![Stones](../../docs/world/images/land-stones.jpg) **Stony desert:** gravel and stones, each a lump of its own |
| ![Woodland](../../docs/world/images/land-woodland.jpg) **In the game: woodland**, with patches worn, shaded and damp | ![Leaves](../../docs/world/images/land-leaves.jpg) **Looking down in woodland:** fallen gum leaves on patchy grass |
| ![500 m](../../docs/world/images/world-close.jpg) **500 m across.** Two rivers meeting | ![A bank](../../docs/world/images/world-bank.png) **30 m across, from the side.** The ground every 5 cm; in red the same ground in blocks of a metre. (Heights are drawn four times too tall) |

## How a spot of the world is made

Five layers, each a class of its own, each reading only the ones before it
([BiomeMap.cs](Maps/BiomeMap.cs) puts them together):

1. **Land and sea** - [Continents.cs](Generation/Continents.cs). The seas are laid down first:
   long rounded shapes, a large one to each 7 km cell of a grid with four smaller ones about its
   shore for bays and sounds, bent three times over so no shore runs straight. The land is then
   as high as it is far from the nearest sea: flats along the coast, rising inland, lifted bodily
   where a range of mountains runs. Distance from the nearest of a set of shapes has no bottom
   anywhere but at the shapes, so from every spot on land there is a way that only goes down, and
   it ends in the sea.
2. **Water** - [Drainage.cs](Generation/Drainage.cs). The land is covered with points, one to a
   cell of a 300 m honeycomb, and each sends its water to one of the six round it that lies
   *lower* - never to one that does not. Among those it prefers the way towards low-lying land,
   the more so the gentler the ground: on a steep slope water goes straight down, on a plain it
   wanders and finds other water. A valley's size at a point is how long the longest way down to
   it is, counted nine points upstream at most - which any piece of the world can count for
   itself. From three points on a valley holds a stream; at nine it is a river 22 m wide. Each
   valley is then cut into the land: a bed, banks, a floor rising gently away.
3. **Climate** - [Climate.cs](Generation/Climate.cs). Two broad wandering fields, warmth and
   damp, corrected by the land: 2.8 degrees colder for every 100 m up, drier inland, wetter
   against mountains and beside water.
4. **Biomes** - [Biome.cs](Biomes/Biome.cs). Eleven kinds of country placed by warmth and rain
   after Whittaker's diagram (ice cap, tundra, taiga, cold steppe, grassland, woodland, temperate
   rainforest, desert, savanna, monsoon forest, jungle), and five the ground decides whatever the
   climate (sea, beach, marsh, bare rock, snow). A spot is given the one that suits it best, the
   one that suits it next, and how much of the second there is.
5. **The lie of the ground** - in `BiomeMap.Shape`. Between the valleys the land stands up, the
   higher the further from any of them, so ridges run where valleys do not and every slope sheds
   its water into one: hills in the lowlands, crests and crags on the mountains. Then the swells
   each kind of country has, coves and islets along the shore, and the small ups and downs no
   ground is without.

## In the game

[Land/LandAround.cs](Land/LandAround.cs) keeps the land round the camera as fifteen squares of
256 by 256 samples, one inside the other: a sample every 5 cm out to a few metres, every 10 cm
beyond that, and so on to every 800 m a hundred kilometres off. As the camera moves, the blocks
that come into reach are made on background threads, and a square moves on only once all of its
new blocks are ready, so nothing is ever drawn half old and half new. [Rendering/LandImages.cs](Rendering/LandImages.cs)
copies what has come in to the GPU, a block at a time.

Each sample holds the ground's height, how deep water stands on it, and what covers it
([Biomes/GroundCover.cs](Biomes/GroundCover.cs)), sorted into four:

| | |
| --- | --- |
| `SoilCover` | the bare ground: loam, crust, grey sandy soil, sand, stone or snow - or two mixed - and how cracked |
| `GrassCover` | how much grass, how much of it alive, how unevenly, how long, and tussocks |
| `LitterCover` | what lies on it: dead grass, fallen leaves, bark mulch, gravel, stones |
| `HerbCover` | other plants: weeds, creeping groundcover |

Every biome has one (`Biome.Ground`), and says how much of its country lies in patches of other
ground (`Biome.Patches`): worn to bare soil, shaded as under a tree (leaves, bark, creepers, thin
greener grass), damp hollows (lush, creepers, weeds), stony places (gravel and stones). A sample's
cover is worked out by [Biomes/GroundCovers.cs](Biomes/GroundCovers.cs): its biomes' covers mixed,
then its patches - each a field of its own, with wandering soft edges, taken as their average
where the samples are further apart than the patches are wide - then made greener near water,
barer and stonier on steep slopes, and bare under water. What the patches hold comes from the
ground photographs: crust, sand and gravel, leaf litter, bark, creepers, tussocks. The lawn
([Smart Grass](../SmartGrass/README.md)) draws the ground from it and grows every plant as it says.

On the land the first fill takes about 0.6 s; then keeping up costs under 0.05 ms a frame walking
or flying at 40 m/s. Drawn at 1600 by 900, a frame took about 4 ms longer on the land than on the
flat map (timed over 600 frames, start-up included, so roughly).

## Using it

```csharp
IWorldMap map = new BiomeMap(seed: 7);            // or new FlatMap()

GroundPoint here = map.At(new Vector2(120f, -40f));   // height, water, warmth, rain, biomes

var square = new WorldTile(65) { Origin = new Vector2(96f, -64f), Spacing = 0.05f };
map.Fill(square);                                 // 3.2 m of ground at 5 cm: heights, water, biomes

WorldPicture.Save("map.png", map, middle: Vector2.Zero, span: 24000f, pixels: 1200);
```

A square can be any size and fineness: 5 cm between points underfoot, tens of metres for the far
hills. From the game: `SmartCore --map biomes --seed 7 --world-picture map.png` draws the square
round `--east`/`--south`, `--world-span` metres across, and exits without opening a window.

**To add a biome,** add a row to `Biome.Climatic` with the warmth and rain it is found between.
**To change the shape of the world,** pass a `WorldSettings`: the size of the lands, the height
of mountains, how far apart valleys lie, how wide a river grows. **To add a layer,** put it
between two in `BiomeMap`; **to add a map,** implement `IWorldMap`.

## What was measured

On the machine it was written on (16 processors), seed 7, release build:

| | |
| --- | --- |
| Two squares side by side, along the shared edge | differ by 0 mm |
| The same seed in a world made afresh | the same square, to the bit |
| The same 24 km map drawn by two builds of the game (JIT and native) | 3 dots of 1,440,000 differ |
| 4,157 points of land over 24 km | 3,966 drain to the sea (95%), 191 to a lake, 0 lost |
| The same for seeds 1, 3 and 12345 | 100%, 83% and 92% to the sea; 0 lost |
| River beds that rise on the way down; rivers that narrow (all four seeds) | 0; 0 |
| Longest way down to the sea in that area | 23 points, 6.9 km |
| A square underfoot, 3.2 m at 5 cm (4,225 points) | 1.5 ms on one processor: 2.8 million points a second |
| A square 128 m at 1 m (16,641 points) | 6.2 ms |
| A square 2 km at 16 m (16,641 points) | 11.3 ms |
| A 1200 by 1200 map of 24 km, all processors, written to a file | 0.7 s |
| All a world keeps as it is walked | its river points: a few hundred bytes each, 13 to a square kilometre |

A coarse square is not exactly the fine ground sampled coarsely: the broad layers are worked out
on a grid (8 m for fine squares, 32 m for coarser ones) and drawn smoothly through. Against the
ground itself a 1 m square was out by 1.7 cm at most, a 16 m square by 3 to 13 cm.

No figure for how fast Minecraft makes a chunk is given here, because none that could be trusted
was found; the comparison that can be made is with a published method (see below).

## What it is built on

Read before writing it, and what was taken from each:

- **Gaillard, Benes, Guérin, Galin, Rohmer, Cani - "Dendry: A Procedural Model for Dendritic
  Patterns" (I3D 2019).** [Code](https://github.com/mgaillard/Noise) read; the paper itself could
  not be opened. One jittered point to a cell, each linked to a lower neighbour under a coarse
  height: a network any piece of the world can work out alone. The water layer here is a plainer
  relative. Dendry's weakness as read from its code - a point that is the lowest of its
  neighbours has no way out - is what the first layer here is built to avoid.
- **alcatrazEscapee - ["Why Are Rivers So Complicated?"](https://gist.github.com/alcatrazEscapee/8bd54572c8d3fe070d1ed92704dd6aed)**
  and **Davis - ["Plate-Local River Generation"](https://arxiv.org/html/2610.00301) (preprint,
  2026).** Both make the same point: a river that is traced "until it reaches the sea" cannot be
  made a piece at a time, and Minecraft's rivers (bands of noise) have no source, direction or
  fall. Both answer by confining rivers to regions. Here the guarantee comes from the land
  instead, so rivers cross any distance. Davis reports 1.13 microseconds a point with rivers
  (C++, another machine); this is 0.36 at 5 cm.
- **Génevaux, Galin, Guérin, Peytavie, Benes - ["Terrain Generation Using Procedural Models Based
  on Hydrology"](https://www.cs.purdue.edu/homes/bbenes/papers/Genevaux13ToG.pdf) (SIGGRAPH
  2013).** Rivers first, then the land built round them so they descend by construction. The idea
  of raising the ground between the valleys comes from here; their method itself is for a bounded
  area.
- **[Minecraft Wiki - World generation](https://minecraft.wiki/w/World_generation).** Five noises
  and splines: variety, but nothing causes anything. Hence climate from the land here.
- **Fischer, Dittmann, Weller, Zachmann - ["AutoBiomes"](https://cgvr.cs.uni-bremen.de/papers/cgi20/AutoBiomes.pdf)
  (The Visual Computer, 2020).** Temperature falling with height, a Whittaker lookup, blended
  borders. Their wind and rain shadow are worked out over a whole bounded map and were left out.
- **KdotJPG - ["Fast Biome Blending, Without Squareness"](https://noiseposti.ng/posts/2021-03-13-Fast-Biome-Blending-Without-Squareness.html).**
  Biomes as weights rather than one to a point.
- **Johansen - [LayerProcGen](https://runevision.github.io/LayerProcGen/)** for layers that only
  read downwards, and his ["Fast and Gorgeous Erosion Filter"](https://blog.runevision.com/2026/03/fast-and-gorgeous-erosion-filter.html)
  (2026), which by its author's account gives the look of erosion and not real drainage. Not used
  yet; a candidate for gullies on the slopes.
- **Quilez - ["Value noise derivatives"](https://iquilezles.org/articles/morenoise/).** Noise
  damped where it is already steep, used for the crags.
- **Goslin - ["InfiniteDiffusion"](https://arxiv.org/html/2512.08309v4) (SIGGRAPH 2026).** A
  learned, seed-consistent terrain at 90 m a pixel on a GPU, with no rivers of its own. Too coarse
  and too costly for ground at 5 cm; noted as a possible far layer.

## Known limitations

- No street, buildings or tools on the land yet: see the top of this page.
- Of the kinds of ground in the photographs, couch grass running in runners and tall weeds
  (fleabane, crowsfoot) are not drawn yet.
- Stone and snow are not matched to a photograph. The crust is measured against the dead grass
  beside it in the same photographs; sand, grey sandy soil and bark take their colour from their
  photographs and their brightness by judgement.
- The far ground is a colour worked out from the plants, measured for the lawn only; for other
  kinds of country it was judged, not measured.
- No terrain shadows: a mountain does not shade the valley beside it.
- Ice cap can lie a few kilometres from jungle: the climate changes faster than real climates do.
- Water is a height, not a thing: no flow, no waves, no depth of colour, and a lake has no outlet.
- Where mountains close a basin off from the sea, everything in it drains to one small lake. Of
  four seeds tried one had such a basin some 60 square kilometres across. The land without
  mountains has no hollows; the mass of a range can make one.
- Seas are separate bodies in an endless land rather than oceans round continents, and they hold
  no islands larger than the islets along a shore.
- A river is as big as its longest way down, not as the land it drains; the largest is 22 m wide.
- At a few metres a river's course still shows where its stretches join.
- Mountains are steep-sided ridges between valleys 300 m apart; there are no cliffs, caves or
  overhangs - the land is one height at each point.
- Climate knows nothing of wind: no rain shadow.
- River points are kept for as long as the world is; a long walk never gives them back.
- The same seed is the same world on the same build. Between builds, or machines whose arithmetic
  rounds differently, a detail can fall the other side of a line: not yet made exact.
- Trees, plants and the look of each biome's ground are not here: a biome is so far a name, a
  colour on the map and three numbers.
