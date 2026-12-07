using System.Collections.Concurrent;
using System.Numerics;
using SmartEngine.Scene;
using SmartWorld.Biomes;
using SmartWorld.Maps;

namespace SmartWorld.Land;

/// <summary>
/// The land round a point - where the camera is - worked out from a map and kept ready to draw and
/// to walk on: a number of squares of samples, one inside the other, each twice as coarse and
/// twice as wide as the one inside it. The finest has a sample every 5 cm (two inches) and reaches
/// a few metres; the coarsest has one every 800 m and reaches a hundred kilometres. Each sample
/// holds the ground's height, how deep water stands on it, and what covers it (<see cref="GroundCover"/>).
/// <para>
/// A square is made of blocks of 32 by 32 samples. As the point moves the squares follow it a
/// block at a time; the blocks that come into a square are made on other threads, and the square
/// moves only once all of them are ready - so what is drawn is never half old and half new. A
/// square stored in place: a block that comes in takes the place of the one that went out on the
/// other side (it wraps round), so nothing else is moved or made again.
/// </para>
/// </summary>
public sealed class LandAround : IGround, IDisposable
{
    /// <summary>Samples along the side of each square.</summary>
    public const int Side = 256;

    /// <summary>Samples along the side of a block: what is made at a time.</summary>
    public const int BlockSide = 32;

    /// <summary>Blocks along the side of a square.</summary>
    public const int BlocksAcross = Side / BlockSide;

    /// <summary>The distance between samples in the finest square (m).</summary>
    public const float FinestSpacing = 0.05f;

    /// <summary>How many squares, unless told otherwise: enough to reach about a hundred kilometres.</summary>
    public const int DefaultLevels = 15;

    /// <summary>The most blocks taken in a frame: a square that would go over waits for the next.</summary>
    public const int MostPerFrame = 192;

    /// <summary>How deep water may be before one swims in it rather than wades (m).</summary>
    private const float Wading = 0.5f;

    private const int BlockSamples = BlockSide * BlockSide;

    /// <summary>A block of one square, by where it is in that square's grid of blocks.</summary>
    private readonly record struct BlockAt(int Level, int X, int Z);

    /// <summary>A block as made: the ground, the water on it and what covers it, row by row.</summary>
    public sealed class Block
    {
        public readonly float[] Ground = new float[BlockSamples];
        public readonly float[] Depth = new float[BlockSamples];
        public readonly GroundCover.Packed[] Cover = new GroundCover.Packed[BlockSamples];
    }

    /// <summary>A block that has come into a square this frame, for whoever keeps a copy elsewhere (on the GPU).</summary>
    /// <param name="Level">The square.</param>
    /// <param name="PlaceX">Where it is stored in the square, in blocks (0 to <see cref="BlocksAcross"/> - 1).</param>
    /// <param name="PlaceZ">... and the other way.</param>
    public readonly record struct Arrived(int Level, int PlaceX, int PlaceZ, Block Block);

    private sealed class Square(int index)
    {
        public readonly int Index = index;
        public readonly float Spacing = FinestSpacing * (1 << index);
        public float BlockLength => BlockSide * Spacing;

        /// <summary>The first block of what it holds, in blocks; whether it holds anything yet.</summary>
        public (int X, int Z) Shown;
        public bool Holds;

        /// <summary>The first block of what it ought to hold, where the point is now (read by the threads that make blocks).</summary>
        public volatile int WantedX, WantedZ;

        public readonly float[] Ground = new float[Side * Side];
        public readonly float[] Depth = new float[Side * Side];
        public readonly GroundCover.Packed[] Cover = new GroundCover.Packed[Side * Side];

        public (int X, int Z) FirstFor(Vector2 at) => (
            (int)MathF.Floor(at.X / BlockLength) - BlocksAcross / 2,
            (int)MathF.Floor(at.Y / BlockLength) - BlocksAcross / 2);

        public bool Wants(int x, int z) =>
            x >= WantedX && x < WantedX + BlocksAcross && z >= WantedZ && z < WantedZ + BlocksAcross;

        public bool Has(int x, int z) =>
            Holds && x >= Shown.X && x < Shown.X + BlocksAcross && z >= Shown.Z && z < Shown.Z + BlocksAcross;
    }

    private readonly IWorldMap _map;
    private readonly Square[] _squares;
    private readonly ConcurrentDictionary<BlockAt, Block?> _made = new();   // null while still being made
    private readonly BlockingCollection<BlockAt> _jobs = [];
    private readonly Task[] _workers;
    private readonly List<Arrived> _arrived = [];
    private readonly CancellationTokenSource _stop = new();

    [ThreadStatic]
    private static WorldTile? t_tile;

    public LandAround(IWorldMap map, Vector2 around, int levels = DefaultLevels)
    {
        _map = map;
        _squares = new Square[levels];
        for (int level = 0; level < levels; level++)
        {
            _squares[level] = new Square(level);
        }

        // All of it at once to begin with, on every processor.
        var everything = new List<BlockAt>();
        foreach (Square square in _squares)
        {
            (int firstX, int firstZ) = square.FirstFor(around);
            (square.WantedX, square.WantedZ) = (firstX, firstZ);
            for (int z = firstZ; z < firstZ + BlocksAcross; z++)
            {
                for (int x = firstX; x < firstX + BlocksAcross; x++)
                {
                    everything.Add(new BlockAt(square.Index, x, z));
                }
            }
        }

        var made = new Block[everything.Count];
        Parallel.For(0, everything.Count, n => made[n] = Make(everything[n]));
        for (int n = 0; n < everything.Count; n++)
        {
            Take(everything[n], made[n]);
        }

        foreach (Square square in _squares)
        {
            (square.Shown, square.Holds) = ((square.WantedX, square.WantedZ), true);
        }

        Highest = HighestIn(_squares[^1]);

        _workers = new Task[Math.Max(1, Environment.ProcessorCount / 2 - 1)];
        for (int n = 0; n < _workers.Length; n++)
        {
            _workers[n] = Task.Factory.StartNew(Work, TaskCreationOptions.LongRunning);
        }
    }

    /// <summary>The map the land is made from.</summary>
    public IWorldMap Map => _map;

    /// <summary>How many squares there are.</summary>
    public int Levels => _squares.Length;

    /// <summary>The highest the ground stands anywhere in the widest square (m).</summary>
    public float Highest { get; private set; }

    /// <summary>The blocks that came into a square since this was last asked, all of them before any of them is drawn.</summary>
    public IReadOnlyList<Arrived> Arrivals => _arrived;

    /// <summary>
    /// What a square holds: x and y the first sample's place in the world's grid of samples at that
    /// square's spacing (sample i is at i times the spacing), z the spacing (m), w 1 if it holds
    /// anything. The samples are stored wrapped round: sample i at place i mod <see cref="Side"/>.
    /// </summary>
    public Vector4 Window(int level)
    {
        Square square = _squares[level];
        return new Vector4(square.Shown.X * BlockSide, square.Shown.Z * BlockSide, square.Spacing, square.Holds ? 1f : 0f);
    }

    /// <summary>
    /// Follows the point: asks for the blocks that come into reach, and moves each square whose
    /// blocks are all ready. Call once a frame; then <see cref="Arrivals"/> says what came in.
    /// </summary>
    public void Update(Vector2 around)
    {
        _arrived.Clear();
        foreach (Square square in _squares)
        {
            (int firstX, int firstZ) = square.FirstFor(around);
            (square.WantedX, square.WantedZ) = (firstX, firstZ);
            if (square.Holds && square.Shown == (firstX, firstZ))
            {
                continue;
            }

            int missing = 0, coming = 0;
            for (int z = firstZ; z < firstZ + BlocksAcross; z++)
            {
                for (int x = firstX; x < firstX + BlocksAcross; x++)
                {
                    if (square.Has(x, z))
                    {
                        continue;
                    }

                    coming++;
                    var at = new BlockAt(square.Index, x, z);
                    if (_made.TryGetValue(at, out Block? block) && block is not null)
                    {
                        continue;
                    }

                    missing++;
                    if (_made.TryAdd(at, null))
                    {
                        _jobs.Add(at);
                    }
                }
            }

            if (missing > 0 || _arrived.Count + coming > MostPerFrame)
            {
                continue;   // not yet: it keeps what it has, and a coarser square stands in where it does not reach
            }

            for (int z = firstZ; z < firstZ + BlocksAcross; z++)
            {
                for (int x = firstX; x < firstX + BlocksAcross; x++)
                {
                    if (!square.Has(x, z) && _made.TryRemove(new BlockAt(square.Index, x, z), out Block? block) && block is not null)
                    {
                        Take(new BlockAt(square.Index, x, z), block);
                    }
                }
            }

            (square.Shown, square.Holds) = ((firstX, firstZ), true);
            if (square.Index == _squares.Length - 1)
            {
                Highest = HighestIn(square);
            }
        }

        // Blocks made for places the point has since left behind are not wanted.
        foreach ((BlockAt at, Block? block) in _made)
        {
            if (block is not null && !_squares[at.Level].Wants(at.X, at.Z))
            {
                _made.TryRemove(at, out _);
            }
        }
    }

    /// <summary>Puts a block into its square, and into the list of what has come in.</summary>
    private void Take(BlockAt at, Block block)
    {
        Square square = _squares[at.Level];
        int placeX = Place(at.X), placeZ = Place(at.Z);
        for (int row = 0; row < BlockSide; row++)
        {
            int to = placeX * BlockSide + (placeZ * BlockSide + row) * Side, from = row * BlockSide;
            Array.Copy(block.Ground, from, square.Ground, to, BlockSide);
            Array.Copy(block.Depth, from, square.Depth, to, BlockSide);
            Array.Copy(block.Cover, from, square.Cover, to, BlockSide);
        }

        _arrived.Add(new Arrived(at.Level, placeX, placeZ, block));
    }

    private static int Place(int block) => block & (BlocksAcross - 1);

    private static float HighestIn(Square square)
    {
        float highest = float.MinValue;
        for (int n = 0; n < square.Ground.Length; n++)
        {
            highest = MathF.Max(highest, square.Ground[n] + square.Depth[n]);
        }

        return highest;
    }

    private void Work()
    {
        try
        {
            foreach (BlockAt at in _jobs.GetConsumingEnumerable(_stop.Token))
            {
                if (!_squares[at.Level].Wants(at.X, at.Z))
                {
                    _made.TryRemove(at, out _);   // the point has moved on before its turn came
                    continue;
                }

                _made[at] = Make(at);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Works out a block: the map's ground at its samples, and what covers it there.</summary>
    private Block Make(BlockAt at)
    {
        // One sample more all round than the block has, for the slope at its edges.
        const int Across = BlockSide + 2;
        WorldTile tile = t_tile ??= new WorldTile(Across);
        float spacing = _squares[at.Level].Spacing;
        tile.Spacing = spacing;
        tile.Origin = new Vector2(at.X * BlockSide - 1, at.Z * BlockSide - 1) * spacing;
        _map.Fill(tile);

        var block = new Block();
        for (int row = 0; row < BlockSide; row++)
        {
            for (int column = 0; column < BlockSide; column++)
            {
                int from = column + 1 + (row + 1) * Across, to = column + row * BlockSide;
                float ground = tile.Height[from];
                float depth = tile.Water[from] > ground ? tile.Water[from] - ground : 0f;
                Vector2 slope = new(
                    tile.Height[from + 1] - tile.Height[from - 1],
                    tile.Height[from + Across] - tile.Height[from - Across]);
                slope /= 2f * spacing;
                block.Ground[to] = ground;
                block.Depth[to] = depth;
                block.Cover[to] = CoverAt(tile, from, slope.Length(), depth).Pack();
            }
        }

        return block;
    }

    /// <summary>What covers the ground at a sample: what its biomes have, then what the place does to it.</summary>
    private static GroundCover CoverAt(WorldTile tile, int at, float steep, float depth)
    {
        Biome main = Biome.All[tile.Biome[at]], other = Biome.All[tile.Other[at]];
        GroundCover cover = GroundCover.Mix(main.Ground, other.Ground, tile.OtherShare[at] / 254f);

        // Near water the grass is greener and grows more thickly, less of it lies dead, and the ground does not dry to a cracked crust.
        float wet = tile.Wet[at] / 255f;
        cover = cover with
        {
            Living = MathF.Min(cover.Living + 0.35f * wet, 1f),
            Cover = MathF.Min(cover.Cover + 0.15f * wet * cover.Cover, 1f),
            Thatch = MathF.Max(cover.Thatch - 0.35f * wet, 0f),
            Cracks = cover.Cracks * (1f - wet),
        };

        // On a steep slope the soil does not stay: rock shows, and less grows on it.
        float bare = Smooth(0.7f, 1.25f, steep);
        if (bare > 0f)
        {
            cover = cover with
            {
                Cover = cover.Cover * (1f - 0.85f * bare),
                Thatch = cover.Thatch * (1f - 0.7f * bare),
                Litter = cover.Litter * (1f - bare),
                Soil = cover.Soil < GroundCover.Stone ? cover.Soil + (GroundCover.Stone - cover.Soil) * bare : cover.Soil,
            };
        }

        // Under water nothing of it grows or lies, and the crust of dry ground is not there.
        if (depth > 0.02f)
        {
            float under = Smooth(0.02f, 0.15f, depth);
            cover = cover with
            {
                Cover = cover.Cover * (1f - under),
                Patchiness = cover.Patchiness * (1f - under),
                Thatch = cover.Thatch * (1f - under),
                Weeds = cover.Weeds * (1f - under),
                Litter = cover.Litter * (1f - under),
                Tussocks = cover.Tussocks * (1f - under),
                Cracks = cover.Cracks * (1f - under),
            };
        }

        return cover;
    }

    private static float Smooth(float from, float to, float x)
    {
        float t = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    // ---- Asking about a spot ----

    /// <summary>The ground, the depth of water on it and what covers it at a spot, from the finest square that holds it.</summary>
    public bool TrySample(Vector2 spot, out float ground, out float depth, out GroundCover.Packed cover)
    {
        foreach (Square square in _squares)
        {
            if (!square.Holds)
            {
                continue;
            }

            float u = spot.X / square.Spacing - square.Shown.X * BlockSide, v = spot.Y / square.Spacing - square.Shown.Z * BlockSide;
            if (u < 0f || v < 0f || u >= Side - 1 || v >= Side - 1)
            {
                continue;
            }

            int i = (int)u, j = (int)v;
            float fu = u - i, fv = v - j;
            int x0 = (square.Shown.X * BlockSide + i) & (Side - 1), x1 = (x0 + 1) & (Side - 1);
            int z0 = ((square.Shown.Z * BlockSide + j) & (Side - 1)) * Side, z1 = ((((square.Shown.Z * BlockSide + j) & (Side - 1)) + 1) & (Side - 1)) * Side;
            ground = Bilinear(square.Ground, x0, x1, z0, z1, fu, fv);
            depth = Bilinear(square.Depth, x0, x1, z0, z1, fu, fv);
            cover = square.Cover[(fu < 0.5f ? x0 : x1) + (fv < 0.5f ? z0 : z1)];
            return true;
        }

        GroundPoint point = _map.At(spot);
        (ground, depth) = (point.Height, point.UnderWater ? point.Water - point.Height : 0f);
        cover = default;
        return false;
    }

    private static float Bilinear(float[] values, int x0, int x1, int z0, int z1, float fu, float fv)
    {
        float near = values[x0 + z0] + (values[x1 + z0] - values[x0 + z0]) * fu;
        float far = values[x0 + z1] + (values[x1 + z1] - values[x0 + z1]) * fu;
        return near + (far - near) * fv;
    }

    /// <summary>One sample of a square, by its place in the world's grid of samples at that square's spacing - if the square holds it.</summary>
    public bool TrySample(int level, int i, int j, out float ground, out float depth, out GroundCover.Packed cover)
    {
        Square square = _squares[level];
        int u = i - square.Shown.X * BlockSide, v = j - square.Shown.Z * BlockSide;
        if (!square.Holds || u < 0 || v < 0 || u >= Side || v >= Side)
        {
            (ground, depth, cover) = (0f, 0f, default);
            return false;
        }

        int at = (i & (Side - 1)) + (j & (Side - 1)) * Side;
        (ground, depth, cover) = (square.Ground[at], square.Depth[at], square.Cover[at]);
        return true;
    }

    /// <summary>The distance between samples of a square (m).</summary>
    public static float SpacingOf(int level) => FinestSpacing * (1 << level);

    /// <summary>The height of the ground itself at a spot (m), under any water.</summary>
    public float GroundAt(Vector2 spot)
    {
        TrySample(spot, out float ground, out _, out _);
        return ground;
    }

    /// <summary>
    /// The height to stand at (m): the ground, or in water deeper than one can wade, a little under
    /// its surface - swimming. What the camera walks on.
    /// </summary>
    public float HeightAt(Vector2 spot)
    {
        TrySample(spot, out float ground, out float depth, out _);
        return ground + MathF.Max(depth - Wading, 0f);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _jobs.CompleteAdding();
        try
        {
            Task.WaitAll(_workers, TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
        }

        _jobs.Dispose();
        _stop.Dispose();
    }
}
