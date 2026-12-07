using System.IO.Compression;
using System.Numerics;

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

    /// <summary>How loose a rake leaves the top of the earth, however often it goes over it.</summary>
    private const float RakedLoose = 0.28f;

    internal sealed class Chunk
    {
        public readonly float[] Height = new float[ChunkSamples * ChunkSamples];
        public readonly byte[] Cover = new byte[ChunkSamples * ChunkSamples];
        public readonly byte[] Loose = new byte[ChunkSamples * ChunkSamples];
        public readonly byte[] Gravel = new byte[ChunkSamples * ChunkSamples];

        /// <summary>
        /// Which parts of the square have anything to draw: a bit for each <see cref="BlockSamples"/> by
        /// <see cref="BlockSamples"/> points of it, a row of them to each number. Bits are only ever set.
        /// </summary>
        public readonly ushort[] Worked = new ushort[BlocksAcross];

        public Chunk() => Array.Fill(Cover, (byte)255);
    }

    /// <summary>Points along the side of the smallest part of a square that is drawn or left out as a whole, and how many such parts a square is across.</summary>
    internal const int BlockSamples = 4, BlocksAcross = ChunkSamples / BlockSamples;

    private readonly Dictionary<(int X, int Z), Chunk> _chunks = [];
    private readonly HashSet<(int X, int Z)> _changed = [];

    /// <summary>Goes up every time the ground changes.</summary>
    public int Version { get; private set; }

    /// <summary>How many squares of the grid have anything in them.</summary>
    public int ChunkCount => _chunks.Count;

    /// <summary>
    /// Says of a spot whether the ground there cannot be worked: under a road, a path, the slab of
    /// a house. Nothing is dug out of such ground, and nothing settles onto it.
    /// </summary>
    public Func<Vector2, bool>? Fixed { get; set; }

    /// <summary>The squares in which something has changed since this was last asked, and forgets them.</summary>
    public (int X, int Z)[] TakeChanged()
    {
        (int, int)[] changed = [.. _changed];
        _changed.Clear();
        return changed;
    }

    /// <summary>Every square that has anything in it.</summary>
    public IEnumerable<(int X, int Z)> Chunks => _chunks.Keys;

    internal bool TryGetChunk((int X, int Z) at, out Chunk chunk) => _chunks.TryGetValue(at, out chunk!);

    // ---- Asking ----

    /// <summary>How far the surface is above the ground as it was, at a spot (m): between the points, by the four round it.</summary>
    public float HeightAt(Vector2 spot)
    {
        if (_chunks.Count == 0)
        {
            return 0f;
        }

        float x = spot.X / Spacing, z = spot.Y / Spacing;
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(z);
        float u = x - i, v = z - j;
        float low = HeightOf(i, j) + (HeightOf(i + 1, j) - HeightOf(i, j)) * u;
        float high = HeightOf(i, j + 1) + (HeightOf(i + 1, j + 1) - HeightOf(i, j + 1)) * u;
        return low + (high - low) * v;
    }

    /// <summary>What the ground is like at the point nearest a spot.</summary>
    public EarthSample At(Vector2 spot)
    {
        int i = (int)MathF.Round(spot.X / Spacing), j = (int)MathF.Round(spot.Y / Spacing);
        return _chunks.TryGetValue(ChunkOf(i, j), out Chunk? chunk)
            ? Sample(chunk, Local(i, j))
            : new EarthSample(0f, 1f, 0f, 0f);
    }

    private static EarthSample Sample(Chunk chunk, int at) =>
        new(chunk.Height[at], chunk.Cover[at] / 255f, chunk.Loose[at] / 255f, chunk.Gravel[at] / 255f);

    private float HeightOf(int i, int j) => _chunks.TryGetValue(ChunkOf(i, j), out Chunk? chunk) ? chunk.Height[Local(i, j)] : 0f;

    private static (int X, int Z) ChunkOf(int i, int j) => (i >> 6, j >> 6);   // (ChunkSamples is 64)

    private static int Local(int i, int j) => (i & (ChunkSamples - 1)) + (j & (ChunkSamples - 1)) * ChunkSamples;

    // ---- Working the ground ----
    // Every tool works on a patch of the grid taken out of the squares, changed, and put back.

    /// <summary>A patch of the grid, taken out to be worked on.</summary>
    private sealed class Patch
    {
        public readonly int I, J, Wide, Deep;
        public readonly float[] Height;
        public readonly float[] Cover, Loose, Gravel;
        public readonly bool[] Fixed;
        public readonly float[] Was;   // the heights as they were taken out

        public Patch(Earth earth, int i, int j, int wide, int deep)
        {
            (I, J, Wide, Deep) = (i, j, wide, deep);
            int count = wide * deep;
            Height = new float[count];
            Cover = new float[count];
            Loose = new float[count];
            Gravel = new float[count];
            Fixed = new bool[count];
            for (int b = 0; b < deep; b++)
            {
                for (int a = 0; a < wide; a++)
                {
                    int at = a + b * wide;
                    if (earth._chunks.TryGetValue(ChunkOf(i + a, j + b), out Chunk? chunk))
                    {
                        EarthSample sample = Sample(chunk, Local(i + a, j + b));
                        (Height[at], Cover[at], Loose[at], Gravel[at]) = (sample.Height, sample.Cover, sample.Loose, sample.Gravel);
                    }
                    else
                    {
                        Cover[at] = 1f;
                    }

                    Fixed[at] = earth.Fixed?.Invoke(new Vector2((i + a) * Spacing, (j + b) * Spacing)) == true;
                }
            }

            Was = (float[])Height.Clone();
        }

        public int At(int a, int b) => a + b * Wide;

        public Vector2 Spot(int a, int b) => new((I + a) * Spacing, (J + b) * Spacing);
    }

    private Patch Take(Vector2 spot, float reach)
    {
        int i0 = (int)MathF.Floor((spot.X - reach) / Spacing), i1 = (int)MathF.Ceiling((spot.X + reach) / Spacing);
        int j0 = (int)MathF.Floor((spot.Y - reach) / Spacing), j1 = (int)MathF.Ceiling((spot.Y + reach) / Spacing);
        return new Patch(this, i0, j0, i1 - i0 + 1, j1 - j0 + 1);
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
                float height = MathF.Abs(patch.Height[at]) < 0.0002f ? 0f : patch.Height[at];
                byte cover = ToByte(patch.Cover[at]), loose = ToByte(patch.Loose[at]), gravel = ToByte(patch.Gravel[at]);
                (int, int) key = ChunkOf(i, j);
                if (!_chunks.TryGetValue(key, out Chunk? chunk))
                {
                    if (height == 0f && cover == 255 && loose == 0 && gravel == 0)
                    {
                        continue;   // as the ground was: nothing to keep
                    }

                    _chunks[key] = chunk = new Chunk();
                }

                int local = Local(i, j);
                if (chunk.Height[local] != height || chunk.Cover[local] != cover || chunk.Loose[local] != loose || chunk.Gravel[local] != gravel)
                {
                    (chunk.Height[local], chunk.Cover[local], chunk.Loose[local], chunk.Gravel[local]) = (height, cover, loose, gravel);
                    _changed.Add(key);
                    any = true;
                    if (cover < 255 || height != 0f)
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
        for (int spanZ = j - 1; spanZ <= j; spanZ++)
        {
            for (int spanX = i - 1; spanX <= i; spanX++)
            {
                int blockX = spanX >> 2, blockZ = spanZ >> 2;   // (BlockSamples is 4)
                (int, int) key = (blockX >> 4, blockZ >> 4);     // (BlocksAcross is 16)
                if (!_chunks.TryGetValue(key, out Chunk? chunk))
                {
                    _chunks[key] = chunk = new Chunk();
                }

                ushort bit = (ushort)(1 << (blockX & (BlocksAcross - 1)));
                if ((chunk.Worked[blockZ & (BlocksAcross - 1)] & bit) == 0)
                {
                    chunk.Worked[blockZ & (BlocksAcross - 1)] |= bit;
                    _changed.Add(key);
                }
            }
        }
    }

    private static byte ToByte(float share) => (byte)Math.Clamp((int)MathF.Round(share * 255f), 0, 255);

    /// <summary>How much of a tool's work a point gets, so far from its middle: all of it in the middle, none at its edge, and smoothly between.</summary>
    private static float Share(float away, float radius)
    {
        float t = away / radius;
        return t >= 1f ? 0f : (1f - t * t) * (1f - t * t);
    }

    /// <summary>
    /// Takes a spadeful out of the ground: a hollow so wide and so deep in the middle. The sides of
    /// the hole then fall in as far as cut earth will not stand.
    /// </summary>
    /// <returns>What came out, in litres of each kind of earth.</returns>
    public Spoil Dig(Vector2 spot, float radius = 0.17f, float depth = 0.11f)
    {
        const float Margin = 0.5f;
        Patch patch = Take(spot, radius + Margin);
        float topsoil = 0f, gravel = 0f;
        for (int b = 0; b < patch.Deep; b++)
        {
            for (int a = 0; a < patch.Wide; a++)
            {
                int at = patch.At(a, b);
                float share = Share(Vector2.Distance(patch.Spot(a, b), spot), radius);
                if (share <= 0f || patch.Fixed[at])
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

        Settle(patch, CutSlope, 10);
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

        // As a smooth mound of the right volume; the settling does the rest.
        float shares = 0f;
        for (int b = 0; b < patch.Deep; b++)
        {
            for (int a = 0; a < patch.Wide; a++)
            {
                shares += patch.Fixed[patch.At(a, b)] ? 0f : Share(Vector2.Distance(patch.Spot(a, b), spot), Radius);
            }
        }

        if (shares <= 0f)
        {
            return 0f;
        }

        float perShare = litres / 1000f / (Spacing * Spacing) / shares;
        float kind = soil == Soil.Gravel ? 1f : 0f;
        for (int b = 0; b < patch.Deep; b++)
        {
            for (int a = 0; a < patch.Wide; a++)
            {
                int at = patch.At(a, b);
                float share = patch.Fixed[at] ? 0f : Share(Vector2.Distance(patch.Spot(a, b), spot), Radius);
                if (share <= 0f)
                {
                    continue;
                }

                patch.Height[at] = MathF.Min(patch.Height[at] + perShare * share, Highest);
                patch.Gravel[at] = kind;
                patch.Loose[at] = 1f;
            }
        }

        Settle(patch, Repose, 24, kind);
        Round(patch, 2);
        PutBack(patch);
        return litres;
    }

    /// <summary>
    /// Draws a rake over the ground round a spot. On lawn it tears the grass out and leaves the
    /// earth bare; on earth that has been dug or tipped out it pulls the high places into the
    /// low ones and leaves it firm and level.
    /// </summary>
    /// <param name="strength">How hard: 1 is one good pull of the rake.</param>
    /// <returns>True if anything changed.</returns>
    public bool Rake(Vector2 spot, float radius = 0.30f, float strength = 1f)
    {
        Patch patch = Take(spot, radius + 2f * Spacing);
        int before = Version;
        float[] level = new float[patch.Height.Length];
        for (int pass = 0; pass < 10; pass++)
        {
            // Each point towards the mean of the four round it, which moves earth and loses none: what one point gives, its neighbours get.
            Array.Copy(patch.Height, level, level.Length);
            for (int b = 1; b < patch.Deep - 1; b++)
            {
                for (int a = 1; a < patch.Wide - 1; a++)
                {
                    int at = patch.At(a, b);
                    float share = Share(Vector2.Distance(patch.Spot(a, b), spot), radius) * MathF.Min(strength, 1f);
                    if (share <= 0f || patch.Fixed[at])
                    {
                        continue;
                    }

                    foreach (int beside in (ReadOnlySpan<int>)[at - 1, at + 1, at - patch.Wide, at + patch.Wide])
                    {
                        if (patch.Fixed[beside])
                        {
                            continue;
                        }

                        // Only between points the rake reaches both of, so that the two halves of an exchange agree.
                        float other = Share(Vector2.Distance(patch.Spot(beside % patch.Wide, beside / patch.Wide), spot), radius) * MathF.Min(strength, 1f);
                        patch.Height[at] += 0.24f * MathF.Min(share, other) * (level[beside] - level[at]);
                    }
                }
            }
        }

        for (int b = 0; b < patch.Deep; b++)
        {
            for (int a = 0; a < patch.Wide; a++)
            {
                int at = patch.At(a, b);
                float share = Share(Vector2.Distance(patch.Spot(a, b), spot), radius) * strength;
                if (share <= 0f || patch.Fixed[at])
                {
                    continue;
                }

                // The rake takes the lawn off and leaves the top of the earth scratched up; what was loose it leaves firmer.
                patch.Cover[at] = MathF.Max(patch.Cover[at] - 0.55f * share, 0f);
                patch.Loose[at] = MathF.Max(patch.Loose[at] - 0.35f * share, MathF.Min(RakedLoose, 1f - patch.Cover[at]));
            }
        }

        PutBack(patch);
        return Version != before;
    }

    /// <summary>
    /// Lets earth run downhill wherever it lies steeper than it will stand: from each point to any
    /// lower one beside it, half of what is too much at a time. Nothing is made or lost.
    /// </summary>
    /// <param name="steepest">The slope it will stand at, as rise over run.</param>
    /// <param name="arriving">The kind of earth that is on the move, to mark where it comes to rest; or negative to leave that alone.</param>
    private static void Settle(Patch patch, float steepest, int passes, float arriving = -1f)
    {
        float most = steepest * Spacing;
        ReadOnlySpan<(int A, int B, bool Across)> ways = [(1, 0, false), (0, 1, false), (1, 1, true), (1, -1, true)];
        for (int pass = 0; pass < passes; pass++)
        {
            bool moved = false;
            foreach ((int da, int db, bool across) in ways)
            {
                for (int b = Math.Max(0, -db); b < patch.Deep - Math.Max(0, db); b++)
                {
                    for (int a = 0; a < patch.Wide - da; a++)
                    {
                        int one = patch.At(a, b), other = patch.At(a + da, b + db);
                        if (patch.Fixed[one] || patch.Fixed[other])
                        {
                            continue;
                        }

                        // No two handfuls of earth stand at quite the same slope: a little steeper here, a little flatter there.
                        float limit = most * (across ? 1.41421f : 1f) * Holds(patch.I + a, patch.J + b);
                        float difference = patch.Height[one] - patch.Height[other];
                        float over = MathF.Abs(difference) - limit;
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

                        moved = true;
                    }
                }
            }

            if (!moved)
            {
                break;
            }
        }
    }

    /// <summary>How well the earth at a point holds a slope, round about 1: the same whenever it is asked, and much the same for points near one another.</summary>
    private static float Holds(int i, int j)
    {
        const int Patch = 4;   // points along the side of a patch of earth that holds alike
        float x = (float)i / Patch, z = (float)j / Patch;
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
        float[] level = new float[patch.Height.Length];
        for (int pass = 0; pass < passes; pass++)
        {
            Array.Copy(patch.Height, level, level.Length);
            for (int b = 1; b < patch.Deep - 1; b++)
            {
                for (int a = 1; a < patch.Wide - 1; a++)
                {
                    int at = patch.At(a, b);
                    foreach (int beside in (ReadOnlySpan<int>)[at - 1, at + 1, at - patch.Wide, at + patch.Wide])
                    {
                        // Only between points that are both loose earth, and above the ground: a heap does not spread by this.
                        float share = MathF.Min(MathF.Min(patch.Loose[at], patch.Loose[beside]), MathF.Min(level[at], level[beside]) > 0.004f ? 1f : 0f);
                        if (share > 0f && !patch.Fixed[at] && !patch.Fixed[beside])
                        {
                            patch.Height[at] += 0.2f * share * (level[beside] - level[at]);
                        }
                    }
                }
            }
        }
    }

    /// <summary>After digging: what shows at the bottom of a hole is whatever lies at that depth.</summary>
    private static void ShowWhatLies(Patch patch)
    {
        for (int at = 0; at < patch.Height.Length; at++)
        {
            if (patch.Height[at] < patch.Was[at] - 0.0005f && patch.Height[at] < 0f)
            {
                // From the last of the topsoil to well into the gravel over a few centimetres.
                patch.Gravel[at] = Math.Clamp((-patch.Height[at] - TopsoilDepth + 0.03f) / 0.06f, 0f, 1f);
            }
        }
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

        Vector2 middle = 0.5f * (min + max);
        Patch patch = Take(middle, 0.5f * MathF.Max(max.X - min.X, max.Y - min.Y));
        bool any = false;
        for (int b = 0; b < patch.Deep; b++)
        {
            for (int a = 0; a < patch.Wide; a++)
            {
                int at = patch.At(a, b);
                if (patch.Height[at] != 0f && where(patch.Spot(a, b)))
                {
                    (patch.Height[at], patch.Loose[at]) = (0f, 0f);
                    any = true;
                }
            }
        }

        if (any)
        {
            PutBack(patch);
        }
    }

    // ---- Keeping it ----

    private const uint Mark = 0x48545245;   // "ERTH"

    /// <summary>Writes the ground out, to be read back by <see cref="Load"/>.</summary>
    public void Save(Stream into)
    {
        using var packed = new GZipStream(into, CompressionLevel.Fastest, leaveOpen: true);
        using var writer = new BinaryWriter(packed);
        writer.Write(Mark);
        writer.Write(1);
        writer.Write(_chunks.Count);
        foreach (((int x, int z), Chunk chunk) in _chunks.OrderBy(pair => (pair.Key.Z, pair.Key.X)))
        {
            writer.Write(x);
            writer.Write(z);
            foreach (float height in chunk.Height)
            {
                writer.Write((short)Math.Clamp((int)MathF.Round(height * 10000f), short.MinValue, short.MaxValue));   // tenths of a millimetre
            }

            writer.Write(chunk.Cover);
            writer.Write(chunk.Loose);
            writer.Write(chunk.Gravel);
        }
    }

    /// <summary>Reads ground written by <see cref="Save"/>.</summary>
    /// <exception cref="InvalidDataException">The stream does not hold ground.</exception>
    public static Earth Load(Stream from)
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
            (int, int) key = (reader.ReadInt32(), reader.ReadInt32());
            var chunk = new Chunk();
            for (int at = 0; at < chunk.Height.Length; at++)
            {
                chunk.Height[at] = reader.ReadInt16() / 10000f;
            }

            reader.BaseStream.ReadExactly(chunk.Cover);
            reader.BaseStream.ReadExactly(chunk.Loose);
            reader.BaseStream.ReadExactly(chunk.Gravel);
            earth._chunks[key] = chunk;
            earth._changed.Add(key);
        }

        // Which parts there is anything to draw in is not written out: it follows from the rest.
        foreach (((int x, int z), Chunk chunk) in earth._chunks.ToArray())
        {
            for (int at = 0; at < chunk.Height.Length; at++)
            {
                if (chunk.Cover[at] < 255 || chunk.Height[at] != 0f)
                {
                    earth.MarkWorked(x * ChunkSamples + (at & (ChunkSamples - 1)), z * ChunkSamples + at / ChunkSamples);
                }
            }
        }

        return earth;
    }
}
