using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;

namespace SmartEarth.Ground;

/// <summary>The kinds of earth there are to dig up, carry and put down.</summary>
public enum Soil
{
    /// <summary>The dark, crumbly soil the lawn grows in: the top of the ground.</summary>
    Topsoil,

    /// <summary>What lies under it: sandy, and full of small stones.</summary>
    Gravel,
}

/// <summary>What came out of the ground, in litres of each kind.</summary>
public readonly record struct Spoil(float Topsoil, float Gravel)
{
    public float Litres => Topsoil + Gravel;

    public static Spoil operator +(Spoil one, Spoil other) => new(one.Topsoil + other.Topsoil, one.Gravel + other.Gravel);
}

/// <summary>What the ground is like at one spot.</summary>
/// <param name="Height">How far its surface is above the ground as it was (m); below it, if less than nothing.</param>
/// <param name="Cover">How much of the lawn is left on it, 0 (bare earth) to 1 (untouched).</param>
/// <param name="Loose">How loose the earth lies, 0 (firm, or raked down) to 1 (just dug, or just tipped out).</param>
/// <param name="Gravel">How much of what shows is the gravelly earth from underneath, 0 to 1; the rest is topsoil.</param>
public readonly record struct EarthSample(float Height, float Cover, float Loose, float Gravel);

/// <summary>
/// The ground as it has been worked: dug into, heaped up, raked. It is kept as what differs from
/// the ground as it was - level lawn - on a grid of points <see cref="Spacing"/> apart: how far
/// the surface has gone up or down, how much lawn is left, how loose the earth lies and which
/// earth shows. Nothing is kept for ground that has not been touched: the grid is in squares of
/// <see cref="ChunkSamples"/> points a side, and a square exists once something in it has changed.
/// <para>
/// Earth is neither made nor lost. What a spade takes out is so many litres (<see cref="Dig"/>),
/// what is tipped out is the same litres as a heap (<see cref="Drop"/>), and raking a heap flat
/// only moves it (<see cref="Rake"/>). Heaps and the sides of holes settle to the slope loose
/// earth will stand at, which is what makes them look like earth and not like a drawing of it.
/// </para>
/// <para>
/// It is meant to be worked every frame and to grow large: a tool makes no garbage and costs the
/// same however much ground has been worked, a square is 20 KB, and writing the ground out again
/// costs only what has changed since it was last written (<see cref="Record"/>).
/// </para>
/// </summary>
public sealed class Earth
{
    /// <summary>Distance between the points the ground is kept at (m).</summary>
    public const float Spacing = 0.05f;

    /// <summary>Points along the side of one square of the grid.</summary>
    public const int ChunkSamples = 64;

    /// <summary>Side of one square (m).</summary>
    public const float ChunkSize = Spacing * ChunkSamples;

    /// <summary>How deep the topsoil goes (m): below that the ground is gravelly.</summary>
    public const float TopsoilDepth = 0.22f;

    /// <summary>How deep a hole can be dug (m), and how high a heap can stand.</summary>
    public const float Deepest = 1.5f, Highest = 1.5f;

    /// <summary>The steepest loose earth will lie, as rise over run: about 36 degrees.</summary>
    private const float Repose = 0.72f;

    /// <summary>... and the steepest the cut side of a hole in firm ground will stand: about 55 degrees.</summary>
    private const float CutSlope = 1.45f;

    /// <summary>
    /// How far one good pull of the rake brings the ground it reaches to the level of all of it (in
    /// the middle of the rake; less towards its edge): all the way, for each pull of the rake.
    /// </summary>
    private const float LevelPull = 1f;

    /// <summary>
    /// How much a point is pulled towards that level for how much of the rake reaches it: in full
    /// over the middle of the rake, less only towards its edge, so that it leaves a level bed and not
    /// a dome. (Raking a slope round and round for 7 s at one spot took the half metre in the middle
    /// from 7.5 cm out of level to 3: measured, with a 1.2 m square of land 15 cm out of level.)
    /// </summary>
    private static float Pulled(float share) => MathF.Min(share * 3f, 1f);

    /// <summary>How loose a rake leaves the top of the earth, however often it goes over it.</summary>
    private const float RakedLoose = 0.28f;

    /// <summary>What one step of a kept height is worth (m): heights are kept to a tenth of a millimetre.</summary>
    internal const float HeightUnit = 0.0001f;

    /// <summary>One square of the grid: what differs from level lawn at each of its points. 20 KB.</summary>
    internal sealed class Chunk(int x, int z)
    {
        /// <summary>Which square it is.</summary>
        public readonly int X = x, Z = z;

        /// <summary>How far the surface is above the ground as it was, in steps of <see cref="HeightUnit"/>.</summary>
        public readonly short[] Height = new short[ChunkSamples * ChunkSamples];

        /// <summary>How much lawn is left, how loose the earth lies and how gravelly it is: each 0 to 255.</summary>
        public readonly byte[] Cover = Filled(255), Loose = new byte[ChunkSamples * ChunkSamples], Gravel = new byte[ChunkSamples * ChunkSamples];

        /// <summary>
        /// Which parts of the square have anything to draw: a bit for each <see cref="BlockSamples"/> by
        /// <see cref="BlockSamples"/> points of it, a row of them to each number. Bits are only ever set.
        /// </summary>
        public readonly ushort[] Worked = new ushort[BlocksAcross];

        /// <summary>The square as it is written out, kept for as long as the square does not change.</summary>
        public byte[]? Packed;

        /// <summary>True while the square is on the list of those that have changed.</summary>
        public bool Listed;

        private static byte[] Filled(byte with)
        {
            byte[] bytes = new byte[ChunkSamples * ChunkSamples];
            Array.Fill(bytes, with);
            return bytes;
        }
    }

    /// <summary>Points along the side of the smallest part of a square that is drawn or left out as a whole, and how many such parts a square is across.</summary>
    internal const int BlockSamples = 4, BlocksAcross = ChunkSamples / BlockSamples;

    private readonly Dictionary<(int X, int Z), Chunk> _chunks = [];
    private List<Chunk> _changed = [], _taken = [];
    private readonly Patch _patch = new();

    // The square asked for last, and what was found: nearly every question is about the same square as the one before.
    private (int X, int Z) _lastKey = (int.MinValue, int.MinValue);
    private Chunk? _last;

    /// <summary>Goes up every time the ground changes.</summary>
    public int Version { get; private set; }

    /// <summary>How many squares of the grid have anything in them.</summary>
    public int ChunkCount => _chunks.Count;

    /// <summary>
    /// Says of a spot whether the ground there cannot be worked: under a road, a path, the slab of
    /// a house. Nothing is dug out of such ground, and nothing settles onto it. (It is asked of
    /// every point a tool reaches, a thousand or so at a time: it should be quick.)
    /// </summary>
    public Func<Vector2, bool>? Fixed { get; set; }

    /// <summary>
    /// The height of the ground as it was, under the earth, at a spot (m): the land it lies on. Null
    /// for level ground at 0 everywhere. What is kept here is how far the surface is above or below
    /// that; the rake levels the surface itself, land and earth together (<see cref="Rake"/>).
    /// </summary>
    public Func<Vector2, float>? Under { get; set; }

    /// <summary>The squares in which something has changed since this was last asked. The list is good until it is asked again.</summary>
    internal ReadOnlySpan<Chunk> TakeChanged()
    {
        (_changed, _taken) = (_taken, _changed);
        _changed.Clear();
        foreach (Chunk chunk in _taken)
        {
            chunk.Listed = false;
        }

        return CollectionsMarshal.AsSpan(_taken);
    }

    /// <summary>Every square that has anything in it.</summary>
    public IEnumerable<(int X, int Z)> Chunks => _chunks.Keys;

    internal bool TryGetChunk((int X, int Z) at, out Chunk chunk) => _chunks.TryGetValue(at, out chunk!);

    /// <summary>The square with these numbers, or null if nothing in it has changed.</summary>
    private Chunk? Find(int x, int z)
    {
        if (_lastKey != (x, z))
        {
            _lastKey = (x, z);
            _chunks.TryGetValue(_lastKey, out _last);
        }

        return _last;
    }

    /// <summary>The square with these numbers, made if it was not there.</summary>
    private Chunk Need(int x, int z)
    {
        if (Find(x, z) is not { } chunk)
        {
            _chunks[(x, z)] = _last = chunk = new Chunk(x, z);
        }

        return chunk;
    }

    /// <summary>Notes that a square is not as it was: for whoever draws it, and for whoever writes it out.</summary>
    private void Touch(Chunk chunk)
    {
        chunk.Packed = null;
        if (!chunk.Listed)
        {
            chunk.Listed = true;
            _changed.Add(chunk);
        }
    }

    // ---- Asking ----

    /// <summary>How far the surface is above the ground as it was, at a spot (m): between the points, by the four round it.</summary>
    public float HeightAt(Vector2 spot)
    {
        if (_chunks.Count == 0)
        {
            return 0f;
        }

        float x = spot.X * (1f / Spacing), z = spot.Y * (1f / Spacing);
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(z);
        float u = x - i, v = z - j;
        int a = i & (ChunkSamples - 1), b = j & (ChunkSamples - 1);
        float h00, h10, h01, h11;
        if (a != ChunkSamples - 1 && b != ChunkSamples - 1)
        {
            // All four in one square: the usual case.
            if (Find(i >> 6, j >> 6) is not { } chunk)
            {
                return 0f;
            }

            int at = a + b * ChunkSamples;
            (h00, h10, h01, h11) = (chunk.Height[at], chunk.Height[at + 1], chunk.Height[at + ChunkSamples], chunk.Height[at + ChunkSamples + 1]);
        }
        else
        {
            (h00, h10, h01, h11) = (HeightOf(i, j), HeightOf(i + 1, j), HeightOf(i, j + 1), HeightOf(i + 1, j + 1));
        }

        float low = h00 + (h10 - h00) * u, high = h01 + (h11 - h01) * u;
        return (low + (high - low) * v) * HeightUnit;
    }

    /// <summary>What the ground is like at the point nearest a spot.</summary>
    public EarthSample At(Vector2 spot)
    {
        int i = (int)MathF.Round(spot.X / Spacing), j = (int)MathF.Round(spot.Y / Spacing);
        if (Find(i >> 6, j >> 6) is not { } chunk)
        {
            return new EarthSample(0f, 1f, 0f, 0f);
        }

        int at = Local(i, j);
        return new EarthSample(chunk.Height[at] * HeightUnit, chunk.Cover[at] / 255f, chunk.Loose[at] / 255f, chunk.Gravel[at] / 255f);
    }

    /// <summary>The height kept at a point, in steps.</summary>
    private float HeightOf(int i, int j) => Find(i >> 6, j >> 6) is { } chunk ? chunk.Height[Local(i, j)] : 0f;   // (ChunkSamples is 64)

    private static int Local(int i, int j) => (i & (ChunkSamples - 1)) + (j & (ChunkSamples - 1)) * ChunkSamples;

    // ---- Working the ground ----
    // Every tool works on a patch of the grid taken out of the squares, changed, and put back. There
    // is one patch, used over and over: working the ground makes no garbage.

    /// <summary>A patch of the grid, taken out to be worked on.</summary>
    private sealed class Patch
    {
        /// <summary>The grid numbers of its first point, and how many points it is wide and deep.</summary>
        public int I, J, Wide, Deep;

        /// <summary>What each point is like. (The arrays are as long as the largest patch there has been: only the first <see cref="Count"/> of each count.)</summary>
        public float[] Height = [], Cover = [], Loose = [], Gravel = [];

        /// <summary>The heights as they were taken out.</summary>
        public float[] Was = [];

        /// <summary>Whether the ground at each point can be worked: not yet asked, cannot, or can. Asked only of the points a tool comes to.</summary>
        private byte[] _fixed = [];
        private Func<Vector2, bool>? _isFixed;

        /// <summary>How well the earth at each point holds a slope; 0 until it is first asked.</summary>
        public float[] Holds = [];

        /// <summary>Room for a tool's own sums: how much of its work each point gets, and the heights as they stood before a pass.</summary>
        public float[] Share = [], Level = [];

        /// <summary>The height of the ground as it was under each point (m): the land (<see cref="Under"/>); 0 on level ground, or if not asked for.</summary>
        public float[] Base = [];

        /// <summary>The squares the patch lies over, looked up once: the first of them, how many across, and the squares (null where there is none).</summary>
        public int FirstX, FirstZ, SquaresWide;
        public Chunk?[] Squares = [];

        public int Count => Wide * Deep;

        /// <summary>True if the ground at a point cannot be worked.</summary>
        public bool IsFixed(int at)
        {
            if (_isFixed is null)
            {
                return false;
            }

            if (_fixed[at] == 0)
            {
                _fixed[at] = _isFixed(Spot(at % Wide, at / Wide)) ? (byte)1 : (byte)2;
            }

            return _fixed[at] == 1;
        }

        public int At(int a, int b) => a + b * Wide;

        public Vector2 Spot(int a, int b) => new((I + a) * Spacing, (J + b) * Spacing);

        /// <summary>Where in <see cref="Squares"/> the square of a point is.</summary>
        public int SquareOf(int a, int b) => (((I + a) >> 6) - FirstX) + (((J + b) >> 6) - FirstZ) * SquaresWide;

        /// <summary>Makes it a patch of this place and size. Returns how many squares it lies over.</summary>
        /// <param name="isFixed">Says of a spot whether its ground cannot be worked, or null if all of it can.</param>
        public int Shape(int i, int j, int wide, int deep, Func<Vector2, bool>? isFixed)
        {
            (I, J, Wide, Deep) = (i, j, wide, deep);
            _isFixed = isFixed;
            if (Height.Length < Count)
            {
                int room = Math.Max(Count, 2 * Height.Length);
                (Height, Cover, Loose, Gravel, Was) = (new float[room], new float[room], new float[room], new float[room], new float[room]);
                (Holds, Share, Level, Base, _fixed) = (new float[room], new float[room], new float[room], new float[room], new byte[room]);
            }

            Array.Clear(_fixed, 0, Count);

            (FirstX, FirstZ) = (i >> 6, j >> 6);
            SquaresWide = ((i + wide - 1) >> 6) - FirstX + 1;
            int squares = SquaresWide * (((j + deep - 1) >> 6) - FirstZ + 1);
            if (Squares.Length < squares)
            {
                Squares = new Chunk?[squares];
            }

            return squares;
        }
    }

    /// <param name="withBase">True to have the land under each point as well (<see cref="Patch.Base"/>).</param>
    private Patch Take(Vector2 spot, float reach, bool withBase = false)
    {
        int i0 = (int)MathF.Floor((spot.X - reach) / Spacing), i1 = (int)MathF.Ceiling((spot.X + reach) / Spacing);
        int j0 = (int)MathF.Floor((spot.Y - reach) / Spacing), j1 = (int)MathF.Ceiling((spot.Y + reach) / Spacing);
        Patch patch = _patch;
        int squares = patch.Shape(i0, j0, i1 - i0 + 1, j1 - j0 + 1, Fixed);

        // The squares it lies over, each looked up once and not once a point.
        for (int n = 0; n < squares; n++)
        {
            _chunks.TryGetValue((patch.FirstX + n % patch.SquaresWide, patch.FirstZ + n / patch.SquaresWide), out patch.Squares[n]);
        }

        for (int b = 0; b < patch.Deep; b++)
        {
            for (int a = 0; a < patch.Wide; a++)
            {
                int at = patch.At(a, b);
                if (patch.Squares[patch.SquareOf(a, b)] is { } chunk)
                {
                    int local = Local(patch.I + a, patch.J + b);
                    patch.Height[at] = chunk.Height[local] * HeightUnit;
                    patch.Cover[at] = chunk.Cover[local] * (1f / 255f);
                    patch.Loose[at] = chunk.Loose[local] * (1f / 255f);
                    patch.Gravel[at] = chunk.Gravel[local] * (1f / 255f);
                }
                else
                {
                    (patch.Height[at], patch.Cover[at], patch.Loose[at], patch.Gravel[at]) = (0f, 1f, 0f, 0f);
                }
            }
        }

        Array.Copy(patch.Height, patch.Was, patch.Count);
        Array.Clear(patch.Holds, 0, patch.Count);
        Array.Clear(patch.Base, 0, patch.Count);
        if (withBase && Under is { } under)
        {
            for (int b = 0; b < patch.Deep; b++)
            {
                for (int a = 0; a < patch.Wide; a++)
                {
                    patch.Base[patch.At(a, b)] = under(patch.Spot(a, b));
                }
            }
        }

        return patch;
    }

    /// <summary>Puts a patch back. Where the surface is not where the lawn was, there is no lawn - nor on the points round such a point.</summary>
    private void PutBack(Patch patch)
    {
        for (int b = 0; b < patch.Deep; b++)
        {
            for (int a = 0; a < patch.Wide; a++)
            {
                if (MathF.Abs(patch.Height[patch.At(a, b)]) <= 0.0005f)
                {
                    continue;
                }

                for (int q = Math.Max(b - 1, 0); q <= Math.Min(b + 1, patch.Deep - 1); q++)
                {
                    for (int p = Math.Max(a - 1, 0); p <= Math.Min(a + 1, patch.Wide - 1); p++)
                    {
                        patch.Cover[patch.At(p, q)] = 0f;
                    }
                }
            }
        }

        bool any = false;
        for (int b = 0; b < patch.Deep; b++)
        {
            for (int a = 0; a < patch.Wide; a++)
            {
                int at = patch.At(a, b), i = patch.I + a, j = patch.J + b;
                short height = MathF.Abs(patch.Height[at]) < 0.0002f ? (short)0 : ToSteps(patch.Height[at]);
                byte cover = ToByte(patch.Cover[at]), loose = ToByte(patch.Loose[at]), gravel = ToByte(patch.Gravel[at]);
                int square = patch.SquareOf(a, b);
                Chunk? chunk = patch.Squares[square];
                if (chunk is null)
                {
                    if (height == 0 && cover == 255 && loose == 0 && gravel == 0)
                    {
                        continue;   // as the ground was: nothing to keep
                    }

                    patch.Squares[square] = chunk = Need(i >> 6, j >> 6);
                }

                int local = Local(i, j);
                if (chunk.Height[local] != height || chunk.Cover[local] != cover || chunk.Loose[local] != loose || chunk.Gravel[local] != gravel)
                {
                    (chunk.Height[local], chunk.Cover[local], chunk.Loose[local], chunk.Gravel[local]) = (height, cover, loose, gravel);
                    Touch(chunk);
                    any = true;
                    if (cover < 255 || height != 0)
                    {
                        MarkWorked(i, j);
                    }
                }
            }
        }

        Version += any ? 1 : 0;
    }

    /// <summary>
    /// Notes that the ground at a point is no longer as it was, for whoever draws it: the ground
    /// between that point and each of the points round it then is not either, whichever square
    /// those lie in.
    /// </summary>
    private void MarkWorked(int i, int j)
    {
        // The parts the ground on either side of the point lies in: one each way, unless the point is on the line between two.
        int firstX = (i - 1) >> 2, lastX = i >> 2, firstZ = (j - 1) >> 2, lastZ = j >> 2;   // (BlockSamples is 4)
        for (int blockZ = firstZ; blockZ <= lastZ; blockZ++)
        {
            for (int blockX = firstX; blockX <= lastX; blockX++)
            {
                Chunk chunk = Need(blockX >> 4, blockZ >> 4);   // (BlocksAcross is 16)
                ushort bit = (ushort)(1 << (blockX & (BlocksAcross - 1)));
                if ((chunk.Worked[blockZ & (BlocksAcross - 1)] & bit) == 0)
                {
                    chunk.Worked[blockZ & (BlocksAcross - 1)] |= bit;
                    Touch(chunk);
                }
            }
        }
    }

    private static byte ToByte(float share) => (byte)Math.Clamp((int)MathF.Round(share * 255f), 0, 255);

    private static short ToSteps(float height) => (short)Math.Clamp((int)MathF.Round(height * (1f / HeightUnit)), short.MinValue, short.MaxValue);

    /// <summary>How much of a tool's work a point gets, so far from its middle: all of it in the middle, none at its edge, and smoothly between.</summary>
    private static float Share(float away, float radius)
    {
        float t = away / radius;
        return t >= 1f ? 0f : (1f - t * t) * (1f - t * t);
    }

    /// <summary>The part of a patch a tool so wide reaches, as the first and last point each way.</summary>
    private static (int A0, int B0, int A1, int B1) Reached(Patch patch, Vector2 spot, float radius) => (
        Math.Max((int)MathF.Floor((spot.X - radius) / Spacing) - patch.I, 0),
        Math.Max((int)MathF.Floor((spot.Y - radius) / Spacing) - patch.J, 0),
        Math.Min((int)MathF.Ceiling((spot.X + radius) / Spacing) - patch.I, patch.Wide - 1),
        Math.Min((int)MathF.Ceiling((spot.Y + radius) / Spacing) - patch.J, patch.Deep - 1));

    /// <summary>
    /// Takes a spadeful out of the ground: a hollow so wide and so deep in the middle. The sides of
    /// the hole then fall in as far as cut earth will not stand.
    /// </summary>
    /// <returns>What came out, in litres of each kind of earth.</returns>
    public Spoil Dig(Vector2 spot, float radius = 0.17f, float depth = 0.11f)
    {
        const float Margin = 0.5f;
        Patch patch = Take(spot, radius + Margin);
        (int a0, int b0, int a1, int b1) = Reached(patch, spot, radius);
        float topsoil = 0f, gravel = 0f;
        for (int b = b0; b <= b1; b++)
        {
            for (int a = a0; a <= a1; a++)
            {
                int at = patch.At(a, b);
                float share = Share(Vector2.Distance(patch.Spot(a, b), spot), radius);
                if (share <= 0f || patch.IsFixed(at))
                {
                    continue;
                }

                float from = patch.Height[at], to = MathF.Max(from - depth * share, -Deepest);

                // What the column gives up: above the old ground whatever was heaped there; below it topsoil, and under that gravel.
                float heaped = MathF.Max(from, 0f) - MathF.Max(to, 0f);
                float upper = Math.Clamp(-to, 0f, TopsoilDepth) - Math.Clamp(-from, 0f, TopsoilDepth);
                float lower = MathF.Max(-to - TopsoilDepth, 0f) - MathF.Max(-from - TopsoilDepth, 0f);
                gravel += lower + heaped * patch.Gravel[at];
                topsoil += upper + heaped * (1f - patch.Gravel[at]);

                patch.Height[at] = to;
                patch.Cover[at] *= 1f - MathF.Min(share * 3f, 1f);
                patch.Loose[at] = MathF.Max(patch.Loose[at], MathF.Min(share * 2f, 1f));
            }
        }

        Settle(patch, CutSlope, 10, (a0, b0, a1, b1));
        ShowWhatLies(patch);
        PutBack(patch);
        float litres = Spacing * Spacing * 1000f;
        return new Spoil(topsoil * litres, gravel * litres);
    }

    /// <summary>
    /// Tips so many litres of earth out at a spot. It lands as a heap and runs out to the slope
    /// loose earth lies at, burying whatever lawn was there.
    /// </summary>
    /// <returns>How many litres went down: all of them, unless the ground there cannot be worked.</returns>
    public float Drop(Vector2 spot, float litres, Soil soil)
    {
        if (litres <= 0f)
        {
            return 0f;
        }

        const float Radius = 0.20f, Margin = 0.75f;
        Patch patch = Take(spot, Radius + Margin);
        (int a0, int b0, int a1, int b1) = Reached(patch, spot, Radius);

        // As a smooth mound of the right volume; the settling does the rest.
        float shares = 0f;
        for (int b = b0; b <= b1; b++)
        {
            for (int a = a0; a <= a1; a++)
            {
                int at = patch.At(a, b);
                patch.Share[at] = patch.IsFixed(at) ? 0f : Share(Vector2.Distance(patch.Spot(a, b), spot), Radius);
                shares += patch.Share[at];
            }
        }

        if (shares <= 0f)
        {
            return 0f;
        }

        float perShare = litres / 1000f / (Spacing * Spacing) / shares;
        float kind = soil == Soil.Gravel ? 1f : 0f;
        for (int b = b0; b <= b1; b++)
        {
            for (int a = a0; a <= a1; a++)
            {
                int at = patch.At(a, b);
                if (patch.Share[at] > 0f)
                {
                    patch.Height[at] = MathF.Min(patch.Height[at] + perShare * patch.Share[at], Highest);
                    patch.Gravel[at] = kind;
                    patch.Loose[at] = 1f;
                }
            }
        }

        Settle(patch, Repose, 24, (a0, b0, a1, b1), kind);
        Round(patch, 2);
        PutBack(patch);
        return litres;
    }

    /// <summary>
    /// Draws a rake over the ground round a spot. On lawn it tears the grass out and leaves the
    /// earth bare; on earth that has been dug or tipped out it pulls the high places into the
    /// low ones and leaves it firm and level - level as a floor is, on land as well: it is the
    /// surface it evens out, the land under the earth and the earth together, so on a slope it cuts
    /// into the high side and fills the low one, losing none, till the ground it reaches is flat.
    /// </summary>
    /// <param name="strength">How hard: 1 is one good pull of the rake.</param>
    /// <param name="level">
    /// The height to rake the ground to (m, land and earth together): where a stroke began
    /// (<see cref="LevelAround"/>). Null to rake it to the level of the ground it reaches, as it is.
    /// </param>
    /// <param name="bring">Raking to a level: the most earth that may be brought to fill what is below it beyond what is cut (litres): what is carried.</param>
    /// <param name="room">... and the most that may be carried off of what is cut beyond what is filled.</param>
    /// <returns>Whether anything changed, and the earth brought to it and carried off it (litres).</returns>
    public (bool Changed, float Brought, float Carried) Rake(
        Vector2 spot, float radius = 0.30f, float strength = 1f, float? level = null, float bring = 0f, float room = 0f)
    {
        Patch patch = Take(spot, radius + 2f * Spacing, withBase: true);
        int before = Version;
        (int a0, int b0, int a1, int b1) = Reached(patch, spot, radius);
        (a0, b0, a1, b1) = (Math.Max(a0, 1), Math.Max(b0, 1), Math.Min(a1, patch.Wide - 2), Math.Min(b1, patch.Deep - 2));

        // How much of the rake each point gets; none where the ground cannot be worked.
        Array.Clear(patch.Share, 0, patch.Count);
        for (int b = b0; b <= b1; b++)
        {
            for (int a = a0; a <= a1; a++)
            {
                int at = patch.At(a, b);
                patch.Share[at] = patch.IsFixed(at) ? 0f : Share(Vector2.Distance(patch.Spot(a, b), spot), radius);
            }
        }

        float hard = MathF.Min(strength, 1f);
        ReadOnlySpan<int> beside = [-1, 1, -patch.Wide, patch.Wide];
        for (int pass = 0; pass < 10; pass++)
        {
            // Each point towards the mean of the four round it, which moves earth and loses none: what one point gives, its neighbours get.
            // (The surface's heights: the land under the earth and the earth on it.)
            for (int at = 0; at < patch.Count; at++)
            {
                patch.Level[at] = patch.Height[at] + patch.Base[at];
            }
            for (int b = b0; b <= b1; b++)
            {
                for (int a = a0; a <= a1; a++)
                {
                    int at = patch.At(a, b);
                    float share = patch.Share[at];
                    if (share <= 0f)
                    {
                        continue;
                    }

                    foreach (int step in beside)
                    {
                        // Only between points the rake reaches both of, so that the two halves of an exchange agree.
                        float both = MathF.Min(share, patch.Share[at + step]);
                        patch.Height[at] += 0.24f * hard * both * (patch.Level[at + step] - patch.Level[at]);
                    }
                }
            }
        }

        // And towards a level: a slope is smooth already, and evening out point by point leaves it a
        // slope, so the rake also cuts into the high side and fills the low one - to the level the
        // stroke began at, or else to the mean of what it reaches - each point as much as the rake
        // reaches it.
        float aim = level ?? Mean();
        float cut = 0f, filled = 0f;
        for (int b = b0; b <= b1; b++)
        {
            for (int a = a0; a <= a1; a++)
            {
                int at = patch.At(a, b);
                float change = LevelPull * hard * Pulled(patch.Share[at]) * (aim - patch.Height[at] - patch.Base[at]);
                patch.Level[at] = change;
                (cut, filled) = change < 0f ? (cut - change, filled) : (cut, filled + change);
            }
        }

        // What is cut fills what is filled, earth for earth; what is over is carried off, and what is
        // short is brought - as far as there is room for the one and earth for the other.
        const float LitresAPoint = Spacing * Spacing * 1000f;
        float cutShare = 1f, fillShare = 1f;
        if (filled > cut && (filled - cut) * LitresAPoint > bring)
        {
            fillShare = (cut + bring / LitresAPoint) / filled;
        }
        else if (cut > filled && (cut - filled) * LitresAPoint > room)
        {
            cutShare = (filled + room / LitresAPoint) / cut;
        }

        for (int b = b0; b <= b1; b++)
        {
            for (int a = a0; a <= a1; a++)
            {
                int at = patch.At(a, b);
                patch.Height[at] += patch.Level[at] * (patch.Level[at] < 0f ? cutShare : fillShare);
            }
        }

        (cut, filled) = (cut * cutShare, filled * fillShare);
        float brought = MathF.Max(filled - cut, 0f) * LitresAPoint, carried = MathF.Max(cut - filled, 0f) * LitresAPoint;

        // (The mean of the ground the rake reaches, each point weighed by how much it is reached: losing none when raked to.)
        float Mean()
        {
            float weights = 0f, sum = 0f;
            for (int b = b0; b <= b1; b++)
            {
                for (int a = a0; a <= a1; a++)
                {
                    int at = patch.At(a, b);
                    float pulled = Pulled(patch.Share[at]);
                    weights += pulled;
                    sum += pulled * (patch.Height[at] + patch.Base[at]);
                }
            }

            return weights > 0f ? sum / weights : 0f;
        }

        for (int b = b0; b <= b1; b++)
        {
            for (int a = a0; a <= a1; a++)
            {
                int at = patch.At(a, b);
                float share = patch.Share[at] * strength;
                if (share <= 0f)
                {
                    continue;
                }

                // The rake takes the lawn off and leaves the top of the earth scratched up; what was loose it leaves firmer.
                patch.Cover[at] = MathF.Max(patch.Cover[at] - 0.55f * share, 0f);
                patch.Loose[at] = MathF.Max(patch.Loose[at] - 0.35f * share, MathF.Min(RakedLoose, 1f - patch.Cover[at]));
            }
        }

        PutBack(patch);
        return (Version != before, brought, carried);
    }

    /// <summary>
    /// The level a stroke of the rake that begins at a spot rakes to (m, land and earth together): the
    /// mean of the ground round the edge of the rake there, and a little past it. So a stroke begun on
    /// a hole fills it to the ground round it, one begun on a heap takes it down to that, and on a
    /// slope it is the height in the middle.
    /// </summary>
    public float LevelAround(Vector2 spot, float radius)
    {
        const float From = 0.8f, To = 1.5f;
        Patch patch = Take(spot, To * radius + 2f * Spacing, withBase: true);
        (int a0, int b0, int a1, int b1) = Reached(patch, spot, To * radius);
        float count = 0f, sum = 0f;
        for (int b = b0; b <= b1; b++)
        {
            for (int a = a0; a <= a1; a++)
            {
                float away = Vector2.Distance(patch.Spot(a, b), spot) / radius;
                if (away is >= From and <= To)
                {
                    int at = patch.At(a, b);
                    sum += patch.Height[at] + patch.Base[at];
                    count++;
                }
            }
        }

        return count > 0f ? sum / count : 0f;
    }

    /// <summary>
    /// Lets earth run downhill wherever it lies steeper than it will stand: from each point to any
    /// lower one beside it, a quarter of what is too much at a time. Nothing is made or lost.
    /// Only the part of the patch where earth is on the move is gone over, and that part follows the earth.
    /// </summary>
    /// <param name="steepest">The slope it will stand at, as rise over run.</param>
    /// <param name="disturbed">The part of the patch that has just been changed: the first and last point each way.</param>
    /// <param name="arriving">The kind of earth that is on the move, to mark where it comes to rest; or negative to leave that alone.</param>
    private static void Settle(Patch patch, float steepest, int passes, (int A0, int B0, int A1, int B1) disturbed, float arriving = -1f)
    {
        const float HoldsLeast = 0.74f;
        float most = steepest * Spacing;
        ReadOnlySpan<(int A, int B, float Longer)> ways = [(1, 0, 1f), (0, 1, 1f), (1, 1, 1.41421f), (1, -1, 1.41421f)];
        (int a0, int b0, int a1, int b1) = disturbed;
        for (int pass = 0; pass < passes; pass++)
        {
            // One point further out than anything moved last time: that is as far as this pass can reach.
            (a0, b0, a1, b1) = (Math.Max(a0 - 1, 0), Math.Max(b0 - 1, 0), Math.Min(a1 + 1, patch.Wide - 1), Math.Min(b1 + 1, patch.Deep - 1));
            (int movedA0, int movedB0, int movedA1, int movedB1) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
            foreach ((int da, int db, float longer) in ways)
            {
                for (int b = Math.Max(b0, -db); b <= Math.Min(b1, patch.Deep - 1 - Math.Max(db, 0)); b++)
                {
                    for (int a = a0; a <= Math.Min(a1, patch.Wide - 1 - da); a++)
                    {
                        int one = patch.At(a, b), other = patch.At(a + da, b + db);
                        float difference = patch.Height[one] - patch.Height[other];
                        if (MathF.Abs(difference) <= most * longer * HoldsLeast || patch.IsFixed(one) || patch.IsFixed(other))
                        {
                            continue;   // (less than earth holds anywhere: no need to ask how well it holds here)
                        }

                        // No two handfuls of earth stand at quite the same slope: a little steeper here, a little flatter there.
                        if (patch.Holds[one] == 0f)
                        {
                            patch.Holds[one] = Holds(patch.I + a, patch.J + b);
                        }

                        float over = MathF.Abs(difference) - most * longer * patch.Holds[one];
                        if (over <= 0f)
                        {
                            continue;
                        }

                        float goes = 0.25f * over * MathF.Sign(difference);
                        patch.Height[one] -= goes;
                        patch.Height[other] += goes;
                        int gains = goes > 0f ? other : one;
                        patch.Loose[gains] = 1f;
                        if (arriving >= 0f)
                        {
                            patch.Gravel[gains] = arriving;
                        }

                        (movedA0, movedB0) = (Math.Min(movedA0, a), Math.Min(movedB0, Math.Min(b, b + db)));
                        (movedA1, movedB1) = (Math.Max(movedA1, a + da), Math.Max(movedB1, Math.Max(b, b + db)));
                    }
                }
            }

            if (movedA1 < movedA0)
            {
                break;
            }

            (a0, b0, a1, b1) = (movedA0, movedB0, movedA1, movedB1);
        }
    }

    /// <summary>How well the earth at a point holds a slope, from 0.74 to 1.26: the same whenever it is asked, and much the same for points near one another.</summary>
    private static float Holds(int i, int j)
    {
        const int Alike = 4;   // points along the side of a patch of earth that holds alike
        float x = (float)i / Alike, z = (float)j / Alike;
        int cellX = (int)MathF.Floor(x), cellZ = (int)MathF.Floor(z);
        float u = x - cellX, v = z - cellZ;
        u = u * u * (3f - 2f * u);
        v = v * v * (3f - 2f * v);
        float low = Chance(cellX, cellZ) + (Chance(cellX + 1, cellZ) - Chance(cellX, cellZ)) * u;
        float high = Chance(cellX, cellZ + 1) + (Chance(cellX + 1, cellZ + 1) - Chance(cellX, cellZ + 1)) * u;
        return 0.74f + 0.52f * (low + (high - low) * v);
    }

    /// <summary>A number from 0 to 1 that belongs to a pair of whole numbers.</summary>
    private static float Chance(int a, int b)
    {
        uint bits = (uint)a * 0x9E3779B9u ^ (uint)b * 0x85EBCA6Bu;
        bits ^= bits >> 15;
        bits *= 0x2C1B3C6Du;
        bits ^= bits >> 12;
        bits *= 0x297A2D39u;
        bits ^= bits >> 15;
        return (bits >> 8) * (1f / 16777216f);
    }

    /// <summary>
    /// Takes the points off loose earth: a heap that has run out to its slope still has a peak no
    /// heap of earth keeps. Each point of loose earth goes a little towards the mean of those
    /// round it; what one gives, its neighbours get.
    /// </summary>
    private static void Round(Patch patch, int passes)
    {
        ReadOnlySpan<int> beside = [-1, 1, -patch.Wide, patch.Wide];
        for (int pass = 0; pass < passes; pass++)
        {
            Array.Copy(patch.Height, patch.Level, patch.Count);
            for (int b = 1; b < patch.Deep - 1; b++)
            {
                for (int a = 1; a < patch.Wide - 1; a++)
                {
                    int at = patch.At(a, b);
                    if (patch.Loose[at] <= 0f || patch.Level[at] <= 0.004f || patch.IsFixed(at))
                    {
                        continue;
                    }

                    foreach (int step in beside)
                    {
                        // Only between points that are both loose earth, and above the ground: a heap does not spread by this.
                        int next = at + step;
                        if (patch.Level[next] > 0.004f && !patch.IsFixed(next))
                        {
                            patch.Height[at] += 0.2f * MathF.Min(patch.Loose[at], patch.Loose[next]) * (patch.Level[next] - patch.Level[at]);
                        }
                    }
                }
            }
        }
    }

    /// <summary>After digging: what shows at the bottom of a hole is whatever lies at that depth.</summary>
    private static void ShowWhatLies(Patch patch)
    {
        for (int at = 0; at < patch.Count; at++)
        {
            if (patch.Height[at] < patch.Was[at] - 0.0005f && patch.Height[at] < 0f)
            {
                // From the last of the topsoil to well into the gravel over a few centimetres.
                patch.Gravel[at] = Math.Clamp((-patch.Height[at] - TopsoilDepth + 0.03f) / 0.06f, 0f, 1f);
            }
        }
    }

    /// <summary>
    /// Makes the ground over a rectangle level at a height (m, land and earth together) - what a piece
    /// of a building is put down on - cut down or filled up to it, and round it a skirt of ground
    /// sloping from that height back to the ground as it was. Under the rectangle the lawn is gone and
    /// the earth firm; on the skirt the earth is turned over.
    /// </summary>
    /// <param name="min">The rectangle's least corner (x, z), in metres.</param>
    /// <param name="max">... and its most.</param>
    /// <param name="skirt">How far round it the ground slopes back (m).</param>
    public void LevelTo(Vector2 min, Vector2 max, float height, float skirt = 0.35f)
    {
        Vector2 middle = 0.5f * (min + max), half = 0.5f * (max - min);
        Patch patch = Take(middle, MathF.Max(half.X, half.Y) + skirt + 2f * Spacing, withBase: true);
        for (int b = 0; b < patch.Deep; b++)
        {
            for (int a = 0; a < patch.Wide; a++)
            {
                Vector2 spot = patch.Spot(a, b);
                float outside = Vector2.Max(Vector2.Max(min - spot, spot - max), Vector2.Zero).Length();
                if (outside >= skirt)
                {
                    continue;
                }

                // From the height itself under it to the ground as it was at the skirt's edge, smoothly.
                int at = patch.At(a, b);
                float keep = outside / skirt;
                keep = keep * keep * (3f - 2f * keep);
                float surface = patch.Height[at] + patch.Base[at];
                patch.Height[at] = height + (surface - height) * keep - patch.Base[at];
                if (outside <= 0f)
                {
                    (patch.Cover[at], patch.Loose[at]) = (0f, 0f);
                }
                else
                {
                    (patch.Cover[at], patch.Loose[at]) = (MathF.Min(patch.Cover[at], keep), MathF.Max(patch.Loose[at], 0.6f * (1f - keep)));
                }
            }
        }

        PutBack(patch);
    }

    /// <summary>
    /// Makes the ground level again wherever something has been laid on it - a slab, a path: no
    /// heap pokes through what is built, and no hole is left under it. (What earth was there is gone.)
    /// </summary>
    /// <param name="where">Says of a spot whether something lies on it.</param>
    /// <param name="min">One corner of the ground to look over (x, z), in metres.</param>
    /// <param name="max">The corner opposite.</param>
    public void LevelUnder(Func<Vector2, bool> where, Vector2 min, Vector2 max)
    {
        if (_chunks.Count == 0)
        {
            return;
        }

        // A square at a time, and only the squares there are: the ground looked over may be large.
        for (int z = (int)MathF.Floor(min.Y / ChunkSize); z <= (int)MathF.Floor(max.Y / ChunkSize); z++)
        {
            for (int x = (int)MathF.Floor(min.X / ChunkSize); x <= (int)MathF.Floor(max.X / ChunkSize); x++)
            {
                if (!_chunks.TryGetValue((x, z), out Chunk? chunk))
                {
                    continue;
                }

                bool any = false;
                for (int at = 0; at < chunk.Height.Length; at++)
                {
                    if (chunk.Height[at] != 0
                        && where(new Vector2((x * ChunkSamples + (at & (ChunkSamples - 1))) * Spacing, (z * ChunkSamples + at / ChunkSamples) * Spacing)))
                    {
                        (chunk.Height[at], chunk.Loose[at]) = (0, 0);
                        any = true;
                    }
                }

                if (any)
                {
                    Touch(chunk);
                    Version++;
                }
            }
        }
    }

    // ---- Keeping it ----
    // Written out a square at a time, each packed on its own, and a square's packing is kept until
    // the square changes: writing the ground out again after a spadeful packs one or two squares,
    // not the whole ground. A record of the ground (EarthRecord) is taken at once and can then be
    // written by another thread, while the ground goes on being worked.

    private const uint Mark = 0x48545245;   // "ERTH"

    /// <summary>What a square comes to unpacked (bytes): its heights, lawn, looseness, gravel, and which parts have anything to draw.</summary>
    private const int Unpacked = ChunkSamples * ChunkSamples * (sizeof(short) + 3) + BlocksAcross * sizeof(ushort);

    /// <summary>
    /// Takes a record of the ground as it is now, to be written out (<see cref="EarthRecord.Write"/>)
    /// now or later, here or on another thread. Only the squares that changed since the last record are packed.
    /// </summary>
    public EarthRecord Record()
    {
        var squares = new (int X, int Z, byte[] Packed)[_chunks.Count];
        int n = 0;
        foreach (Chunk chunk in _chunks.Values)
        {
            squares[n++] = (chunk.X, chunk.Z, chunk.Packed ??= Pack(chunk));
        }

        return new EarthRecord(squares);
    }

    /// <summary>Writes the ground out, to be read back by <see cref="Load"/>.</summary>
    public void Save(Stream into) => Record().Write(into);

    private static byte[] Pack(Chunk chunk)
    {
        using var packed = new MemoryStream(2048);
        using (var squeezed = new DeflateStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            squeezed.Write(MemoryMarshal.AsBytes(chunk.Height.AsSpan()));
            squeezed.Write(chunk.Cover);
            squeezed.Write(chunk.Loose);
            squeezed.Write(chunk.Gravel);
            squeezed.Write(MemoryMarshal.AsBytes(chunk.Worked.AsSpan()));
        }

        return packed.ToArray();
    }

    private static Chunk Unpack(int x, int z, byte[] packed)
    {
        var chunk = new Chunk(x, z) { Packed = packed };
        using var squeezed = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
        squeezed.ReadExactly(MemoryMarshal.AsBytes(chunk.Height.AsSpan()));
        squeezed.ReadExactly(chunk.Cover);
        squeezed.ReadExactly(chunk.Loose);
        squeezed.ReadExactly(chunk.Gravel);
        squeezed.ReadExactly(MemoryMarshal.AsBytes(chunk.Worked.AsSpan()));
        return chunk;
    }

    /// <summary>Reads ground written by <see cref="Save"/> or <see cref="EarthRecord.Write"/>.</summary>
    /// <param name="from">A stream that can be gone back in: its first few bytes say how the rest is to be read.</param>
    /// <exception cref="InvalidDataException">The stream does not hold ground.</exception>
    public static Earth Load(Stream from)
    {
        long start = from.Position;
        Span<byte> first = stackalloc byte[8];
        if (from.ReadAtLeast(first, first.Length, throwOnEndOfStream: false) < first.Length || BitConverter.ToUInt32(first) != Mark)
        {
            // Not marked in the clear: ground written before squares were packed one by one.
            from.Position = start;
            return LoadWhole(from);
        }

        if (BitConverter.ToInt32(first[4..]) != 2)
        {
            throw new InvalidDataException("This ground was written by a newer version.");
        }

        using var reader = new BinaryReader(from, System.Text.Encoding.UTF8, leaveOpen: true);
        var squares = new (int X, int Z, byte[] Packed)[reader.ReadInt32()];
        for (int n = 0; n < squares.Length; n++)
        {
            (int x, int z, int length) = (reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            if (length <= 0 || length > 2 * Unpacked)
            {
                throw new InvalidDataException("This is not ground that was written out here.");
            }

            squares[n] = (x, z, reader.ReadBytes(length));
        }

        // Unpacking is most of the work, and every square's is its own: on all the processors there are.
        var chunks = new Chunk[squares.Length];
        Parallel.For(0, squares.Length, n => chunks[n] = Unpack(squares[n].X, squares[n].Z, squares[n].Packed));

        var earth = new Earth();
        foreach (Chunk chunk in chunks)
        {
            earth._chunks[(chunk.X, chunk.Z)] = chunk;
            chunk.Listed = true;
            earth._changed.Add(chunk);
        }

        return earth;
    }

    /// <summary>Reads ground as it was first written: all of it packed as one, and without which parts have anything to draw.</summary>
    private static Earth LoadWhole(Stream from)
    {
        using var packed = new GZipStream(from, CompressionMode.Decompress, leaveOpen: true);
        using var reader = new BinaryReader(packed);
        if (reader.ReadUInt32() != Mark || reader.ReadInt32() != 1)
        {
            throw new InvalidDataException("This is not ground that was written out here.");
        }

        var earth = new Earth();
        int count = reader.ReadInt32();
        for (int n = 0; n < count; n++)
        {
            Chunk chunk = earth.Need(reader.ReadInt32(), reader.ReadInt32());
            reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(chunk.Height.AsSpan()));   // tenths of a millimetre, as they are kept
            reader.BaseStream.ReadExactly(chunk.Cover);
            reader.BaseStream.ReadExactly(chunk.Loose);
            reader.BaseStream.ReadExactly(chunk.Gravel);
        }

        // Which parts there is anything to draw in was not written then: it follows from the rest.
        foreach (Chunk chunk in earth._chunks.Values.ToArray())
        {
            earth.Touch(chunk);
            for (int at = 0; at < chunk.Height.Length; at++)
            {
                if (chunk.Cover[at] < 255 || chunk.Height[at] != 0)
                {
                    earth.MarkWorked(chunk.X * ChunkSamples + (at & (ChunkSamples - 1)), chunk.Z * ChunkSamples + at / ChunkSamples);
                }
            }
        }

        return earth;
    }
}

/// <summary>
/// The ground as it was at one moment, packed and ready to be written out (<see cref="Earth.Record"/>).
/// It shares nothing that changes with the ground it was taken from, so it can be written by
/// another thread while the ground goes on being worked.
/// </summary>
public sealed class EarthRecord
{
    private const uint Mark = 0x48545245;   // "ERTH", as Earth has it

    private readonly (int X, int Z, byte[] Packed)[] _squares;

    internal EarthRecord((int X, int Z, byte[] Packed)[] squares) => _squares = squares;

    /// <summary>How many squares of ground it holds.</summary>
    public int Squares => _squares.Length;

    /// <summary>Writes it out, to be read back by <see cref="Earth.Load"/>.</summary>
    public void Write(Stream into)
    {
        using var writer = new BinaryWriter(into, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(Mark);
        writer.Write(2);
        writer.Write(_squares.Length);
        foreach ((int x, int z, byte[] packed) in _squares)
        {
            writer.Write(x);
            writer.Write(z);
            writer.Write(packed.Length);
            writer.Write(packed);
        }
    }
}
