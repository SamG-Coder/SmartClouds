using System.Numerics;
using SmartWorld.Biomes;
using SmartWorld.Generation;

namespace SmartWorld.Maps;

/// <summary>A point of the network water runs down, as anyone may see it (<see cref="BiomeMap.RiverPoint"/>).</summary>
/// <param name="Spot">Where it lies (x, z).</param>
/// <param name="Bed">The height of the valley's bed there (m).</param>
/// <param name="Size">How many valleys have run together to reach it, one after another, up to the size of a full river.</param>
/// <param name="HalfWidth">Half the width of its water (m); 0 if it runs dry.</param>
/// <param name="GoesOn">True if its water goes on to a lower point.</param>
/// <param name="InSea">True if the point is under the sea. (Neither: the bottom of a hollow, where water stands as a pool.)</param>
public readonly record struct RiverPoint(Vector2 Spot, float Bed, int Size, float HalfWidth, bool GoesOn, bool InSea);

/// <summary>
/// An endless land made from a seed. Nothing of it is stored and nothing is simulated: what the
/// world is like at a spot is worked out from the spot and the seed, a layer at a time -
/// <list type="number">
/// <item><see cref="Continents"/>: land and sea, uplands, ranges of mountains;</item>
/// <item><see cref="Drainage"/>: where water runs down that land, and the valleys it cuts - rivers that join, widen and reach the sea;</item>
/// <item><see cref="Climate"/>: how warm and how wet, given the land;</item>
/// <item><see cref="Biome"/>: what grows in that climate, one kind of country passing into the next;</item>
/// <item>and last the lie of the ground itself: the swells, crags and small ups and downs each kind of country has.</item>
/// </list>
/// Each layer only reads the ones before it, so one can be changed, or another put between, without
/// the rest knowing. Because every point stands on its own, any square of the world can be made
/// at any time, on any thread, as finely as wanted, and always meets its neighbours exactly.
/// </summary>
public sealed class BiomeMap : IWorldMap
{
    /// <summary>
    /// The spacings (m) of the points the broad layers are worked out at when a square finer than
    /// that is filled: between them they are drawn smoothly through. A fine square uses the first, a
    /// coarser one the second, and one coarser still works them out at every point.
    /// </summary>
    private const float BroadFine = 8f, BroadCoarse = 32f;

    /// <summary>The blocks a square is filled in - the valleys near are gathered once a block: so many points along a side at most, and no longer than so many metres.</summary>
    private const int Block = 32;
    private const float BlockLength = 128f;

    /// <summary>
    /// A square coarser than this (m between points) is filled without the valleys: the widest is a
    /// few points across at most, a river a fraction of one - and gathering them over the tens of
    /// kilometres such a square covers would cost far more than everything else in it.
    /// </summary>
    private const float NoValleysPast = 128f;

    private readonly uint _seed;
    private readonly Continents _continents;
    private readonly Drainage _drainage;
    private readonly Climate _climate;

    [ThreadStatic]
    private static List<Reach>? t_reaches;

    [ThreadStatic]
    private static float[]? t_broad;

    /// <summary>The numbers the broad layers come to at a spot: the lift (3), the wandering of the climate (2), how the land lies, the unevenness of the shore, the crests of the mountains.</summary>
    private const int Layers = 8;

    /// <summary>How high above the sea, or deep under it, the land still counts as shore (m).</summary>
    private const float Shore = 26f;

    private float ShoreAt(Vector2 spot) => Noise.Layered(spot.X, spot.Y, 1300f, 4, _seed ^ 0xD6u);

    private float CrestAt(Vector2 spot) => Noise.Ridged(spot.X, spot.Y, 0.42f * Settings.RangeSize, 3, _seed ^ 0xD5u);

    public BiomeMap(int seed, WorldSettings? settings = null)
    {
        Seed = seed;
        Settings = settings ?? new WorldSettings();
        _seed = Noise.Hash(seed, 0x5EED, 0x9E3779B9u);
        _continents = new Continents(_seed, Settings);
        _drainage = new Drainage(_seed, Settings, spot => _continents.At(spot).Height);
        _climate = new Climate(_seed, Settings);
    }

    public string Name => $"Biomes, seed {Seed}";

    /// <summary>The number the world is made from: the same number, the same world.</summary>
    public int Seed { get; }

    public WorldSettings Settings { get; }

    public float HeightAt(Vector2 spot) => At(spot).Height;

    /// <summary>
    /// A good place to stand near a spot: dry land, not steep, where something grows - the nearest
    /// found going round the spot in widening rings; the spot itself if there is none within 30 km.
    /// </summary>
    public Vector2 FindLand(Vector2 near)
    {
        for (float ring = 0f; ring <= 30000f; ring += 60f)
        {
            int round = Math.Max(1, (int)(MathF.Tau * ring / 60f));
            for (int n = 0; n < round; n++)
            {
                float turned = MathF.Tau * n / round;
                Vector2 spot = near + ring * new Vector2(MathF.Cos(turned), MathF.Sin(turned));
                GroundPoint point = At(spot);
                if (point.UnderWater || point.Height < 2f || point.Biomes.Main.Ground.Grass.Cover < 0.3f)
                {
                    continue;
                }

                float steep = MathF.Max(MathF.Abs(At(spot + new Vector2(2f, 0f)).Height - point.Height), MathF.Abs(At(spot + new Vector2(0f, 2f)).Height - point.Height)) / 2f;
                if (steep < 0.15f)
                {
                    return spot;
                }
            }
        }

        return near;
    }

    public GroundPoint At(Vector2 spot)
    {
        List<Reach> reaches = t_reaches ??= [];
        reaches.Clear();
        _drainage.Gather(spot, spot, reaches);
        return Shape(spot, _continents.At(spot), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(reaches));
    }

    /// <summary>
    /// How much a range's crests and faces stand above the mass it was lifted by, 0 to about 1, at a
    /// spot that so much a ridge between valleys (<paramref name="rise"/>, 0 in a valley floor).
    /// Mountains are not smooth swells: their crests are sharp and run on unevenly, their faces are
    /// worn into gullies that branch, steepest under the crests, with crags and ledges on them. Made
    /// of noise whose finer layers are damped where the coarser ones are already steep (as water and
    /// frost leave a mountain: smooth where nothing stays, rough where it does), pushed about so that
    /// nothing lines up, the broadest layers folded to give crests.
    /// </summary>
    private float MountainAt(Vector2 spot, float crest, float rise)
    {
        Vector2 pushed = spot + 260f * new Vector2(
            Noise.Layered(spot.X, spot.Y, 900f, 2, _seed ^ 0xD7u),
            Noise.Layered(spot.X - 4211f, spot.Y + 1907f, 900f, 2, _seed ^ 0xD8u));

        // Crests: the broad shape folded sharp along its middle line, a few kilometres between them.
        float ridges = 1f - MathF.Abs(Noise.Layered(pushed.X, pushed.Y, 1700f, 3, _seed ^ 0xD9u));
        ridges *= ridges;

        // The faces: worn noise from a few hundred metres down to some ten metres.
        float faces = Noise.Worn(pushed.X, pushed.Y, 520f, 7, 1.6f, _seed ^ 0xD3u);

        // Crags: sharp ledges and buttresses, where the face is already high.
        float crags = Noise.Ridged(pushed.X, pushed.Y, 140f, 3, _seed ^ 0xDAu);

        // (Scaled so that on average a range stands as high as it did when it was smooth.)
        float body = 0.42f * ridges + 0.28f * crest + 0.30f * faces;
        // (The valleys still cut in, but the ridges between them count for less than the crests and the
        // faces: on a mountain they would stand in rows like the teeth of a comb.)
        return 1.45f * body * (0.65f + 0.35f * rise) + 0.2f * crags * body;
    }

    /// <summary>The ground at a spot with the broad layers worked out there and then (only as much of them as the spot calls for).</summary>
    private GroundPoint Shape(Vector2 spot, in Lift lift, ReadOnlySpan<Reach> reaches) => Shape(
        spot, in lift, _climate.Wander(spot), _drainage.LieAt(spot),
        MathF.Abs(lift.Height) < Shore ? ShoreAt(spot) : 0f, lift.Mountains > 0f ? CrestAt(spot) : 0f, reaches);

    /// <summary>The ground at a spot, given the broad layers there and the valleys within reach.</summary>
    private GroundPoint Shape(Vector2 spot, in Lift lift, Vector2 wander, float lie, float shoreline, float crest, ReadOnlySpan<Reach> reaches)
    {
        Drainage.Carved carved = Drainage.Carve(_drainage.OnTheDrawing(spot), lift.Height, _drainage.WidestReach, reaches);
        (float warmth, float rain) = _climate.At(wander, carved.Height, lift.Inland, lift.Mountains, carved.Wet);
        BiomeMix mix = BiomeMix.For(warmth, rain);

        // The lie of the ground: swells as rough as the country is, crags in the mountains, and the
        // small ups and downs no ground is without - but none of it in a river's bed or on its banks,
        // where the water has had the last word, and little under the sea.
        float open = 1f - carved.Valley;
        float dry = 0.3f + 0.7f * Noise.Smooth(-4f, 1.5f, carved.Height);
        float rough = mix.Main.Rough + (mix.Other.Rough - mix.Main.Rough) * mix.OtherShare;
        float height = carved.Height + rough * dry * open * Noise.Layered(spot.X, spot.Y, 64f, 3, _seed ^ 0xD1u);

        // Between the valleys the land stands up, the higher the further from any of them - so the
        // ridges run where the valleys do not, and every slope sheds its water into one: hills in the
        // lowlands, and in a range of mountains its crests and crags, on the mass the range was lifted by.
        float rise = MathF.Min(carved.Away / _drainage.WidestReach, 1f);
        rise = open * rise * (1.6f - 0.6f * rise) * (0.78f + 0.44f * Noise.Layered(spot.X, spot.Y, 210f, 3, _seed ^ 0xD4u));   // (and no slope quite even)
        float onLand = Noise.Smooth(0.02f, 0.22f, lift.Inland);
        height += 18f * onLand * rise * Math.Clamp(0.5f + 0.8f * lie, 0.08f, 1f);
        if (lift.Mountains > 0f)
        {
            height += (1f - Continents.MassShare) * Settings.MountainHeight * lift.Mountains * MountainAt(spot, crest, rise);
        }

        // Along the shore the same land, a few metres higher here and lower there: coves, spits, islets.
        float shore = 1f - Noise.Smooth(2f, Shore, MathF.Abs(lift.Height));
        if (shore > 0f)
        {
            height += 4.5f * shore * open * shoreline;
        }

        height += 0.22f * (0.3f + 0.7f * open) * Noise.Layered(spot.X, spot.Y, 9f, 2, _seed ^ 0xD2u);

        // Where the ground has its say over the climate: the sea, snow and bare rock up high, a beach, a marsh.
        float high = lift.Mountains * Noise.Smooth(0.45f, 0.9f, height / (Settings.UplandHeight + 0.75f * Settings.MountainHeight));
        if (height < -0.3f)
        {
            mix = mix.Giving(Biome.Sea, Noise.Smooth(-0.3f, -1.2f, height));
        }
        else if (warmth < -4f && lift.Mountains > 0.05f)
        {
            mix = mix.Giving(Biome.Snow, Noise.Smooth(-4f, -9f, warmth));
        }
        else if (high > 0f)
        {
            mix = mix.Giving(Biome.Rock, high);
        }
        else if (height < 1.4f && lift.Height < 9f)
        {
            mix = mix.Giving(Biome.Beach, 1f - Noise.Smooth(0.8f, 1.4f, height));
        }
        else if (carved.Wet > 0.7f && carved.Valley > 0.5f && rain > 500f && warmth > 2f && lift.Height < 18f)
        {
            mix = mix.Giving(Biome.Marsh, 0.7f * Noise.Smooth(0.7f, 0.95f, carved.Wet));
        }

        float water = carved.Water;
        if (height < 0f)
        {
            water = MathF.Max(water, 0f);   // the sea
        }

        return new GroundPoint(height, water > height ? water : float.NegativeInfinity, warmth, rain, mix, carved.Wet);
    }

    public void Fill(WorldTile tile)
    {
        int across = tile.Across;
        float spacing = tile.Spacing;
        Vector2 origin = tile.Origin;
        List<Reach> reaches = t_reaches ??= [];

        // The broad layers, at points a few metres apart on a grid fixed in the world - so that
        // every square draws the same curve through the same points - unless the square is coarser than that itself.
        bool fine = spacing < BroadFine;
        float Broad = fine ? BroadFine : BroadCoarse;
        bool between = spacing < Broad;
        int firstX = 0, firstZ = 0, wide = 0;
        float[] broad = [];
        if (between)
        {
            firstX = (int)MathF.Floor(origin.X / Broad) - 1;
            firstZ = (int)MathF.Floor(origin.Y / Broad) - 1;
            wide = (int)MathF.Ceiling((across - 1) * spacing / Broad) + 4;
            if ((t_broad?.Length ?? 0) < wide * wide * Layers)
            {
                t_broad = new float[wide * wide * Layers];
            }

            broad = t_broad!;
            for (int z = 0; z < wide; z++)
            {
                for (int x = 0; x < wide; x++)
                {
                    Vector2 at = new Vector2(firstX + x, firstZ + z) * Broad;
                    Lift lift = _continents.At(at);
                    Vector2 wander = _climate.Wander(at);
                    int n = (x + z * wide) * Layers;
                    (broad[n], broad[n + 1], broad[n + 2], broad[n + 3], broad[n + 4]) = (lift.Height, lift.Inland, lift.Mountains, wander.X, wander.Y);
                    (broad[n + 5], broad[n + 6], broad[n + 7]) = (_drainage.LieAt(at), ShoreAt(at), CrestAt(at));
                }
            }
        }

        Span<float> drawn = stackalloc float[Layers];
        int block = Math.Clamp((int)(BlockLength / spacing), 4, Block);
        for (int blockZ = 0; blockZ < across; blockZ += block)
        {
            for (int blockX = 0; blockX < across; blockX += block)
            {
                int endX = Math.Min(blockX + block, across), endZ = Math.Min(blockZ + block, across);
                reaches.Clear();
                if (spacing <= NoValleysPast)
                {
                    _drainage.Gather(tile.Spot(blockX, blockZ), tile.Spot(endX - 1, endZ - 1), reaches);
                }
                ReadOnlySpan<Reach> near = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(reaches);
                for (int row = blockZ; row < endZ; row++)
                {
                    for (int column = blockX; column < endX; column++)
                    {
                        Vector2 spot = tile.Spot(column, row);
                        GroundPoint point;
                        if (between)
                        {
                            Through(broad, wide, spot.X / Broad - firstX, spot.Y / Broad - firstZ, drawn);
                            var lift = new Lift(drawn[0], drawn[1], Math.Clamp(drawn[2], 0f, 1f));
                            // (The shore's unevenness and the mountains' crests are too fine for the coarser of the two grids: there they are worked out at the point itself.)
                            float shoreline = fine ? drawn[6] : MathF.Abs(lift.Height) < Shore ? ShoreAt(spot) : 0f;
                            float crest = fine ? drawn[7] : lift.Mountains > 0f ? CrestAt(spot) : 0f;
                            point = Shape(spot, in lift, new Vector2(drawn[3], drawn[4]), drawn[5], shoreline, crest, near);
                        }
                        else
                        {
                            point = Shape(spot, _continents.At(spot), near);
                        }

                        int at = column + row * across;
                        tile.Height[at] = point.Height;
                        tile.Water[at] = point.Water;
                        tile.Biome[at] = point.Biomes.Main.Number;
                        tile.Other[at] = point.Biomes.Other.Number;
                        tile.OtherShare[at] = (byte)(point.Biomes.OtherShare * 254f);
                        tile.Wet[at] = (byte)(Math.Clamp(point.Wet, 0f, 1f) * 255f + 0.5f);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Draws the numbers of the broad layers smoothly through the points of a grid that hold them: a curve that goes
    /// through every point and has no crease at any (Catmull and Rom's), both ways at once.
    /// </summary>
    /// <param name="x">Where along the grid, in points: between point floor(x) and the next.</param>
    private static void Through(float[] grid, int wide, float x, float z, Span<float> into)
    {
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(z);
        float u = x - i, v = z - j;
        Span<float> across = [Weight(u + 1f), Weight(u), Weight(1f - u), Weight(2f - u)];
        Span<float> down = [Weight(v + 1f), Weight(v), Weight(1f - v), Weight(2f - v)];
        into.Clear();
        for (int b = 0; b < 4; b++)
        {
            for (int a = 0; a < 4; a++)
            {
                float weight = across[a] * down[b];
                int n = (i - 1 + a + (j - 1 + b) * wide) * Layers;
                for (int k = 0; k < Layers; k++)
                {
                    into[k] += weight * grid[n + k];
                }
            }
        }

        // How much a point so far away counts.
        static float Weight(float away) => away < 1f
            ? 1f + away * away * (1.5f * away - 2.5f)
            : 2f + away * (-4f + away * (2.5f - 0.5f * away));
    }

    // ---- For looking at the rivers themselves: tests, and pictures ----

    /// <summary>The number of the point of the river network nearest a spot, for <see cref="RiverPoint"/> and <see cref="Downhill"/>.</summary>
    public (int I, int J) RiverPointNear(Vector2 spot) => _drainage.PointNear(spot);

    /// <summary>A point of the network water runs down.</summary>
    public RiverPoint RiverPoint(int i, int j)
    {
        Drainage.Point point = _drainage.PointAt(i, j);
        return new RiverPoint(point.Spot, point.Bed, point.Size, point.HalfWidth, point.Ends == Drainage.End.GoesOn, point.Ends == Drainage.End.Sea);
    }

    /// <summary>The point a point's water goes on to; itself if it goes nowhere.</summary>
    public (int I, int J) Downhill(int i, int j) => _drainage.DownhillOf(i, j);

    /// <summary>How many points of the river network have been worked out so far: all that a world ever keeps.</summary>
    public int RiverPointsKnown => _drainage.PointsKnown;
}
