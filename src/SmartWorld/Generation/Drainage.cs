using System.Collections.Concurrent;
using System.Numerics;

namespace SmartWorld.Generation;

/// <summary>
/// A stretch of water's way down: a piece of a valley, or the pool at the bottom of a hollow.
/// </summary>
/// <param name="From">Where it begins (x, z); for a pool, its middle.</param>
/// <param name="To">Where it ends, downhill; for a pool, the same.</param>
/// <param name="BedFrom">Height of its bed where it begins (m).</param>
/// <param name="BedTo">... and where it ends: never higher.</param>
/// <param name="WidthFrom">Half the width of its water where it begins (m); 0 for a valley that runs dry.</param>
/// <param name="WidthTo">... and where it ends.</param>
/// <param name="Side">How far to either side the valley it has cut goes (m).</param>
/// <param name="Pool">Half the width of the pool, if it is one; otherwise 0.</param>
internal readonly record struct Reach(Vector2 From, Vector2 To, float BedFrom, float BedTo, float WidthFrom, float WidthTo, float Side, float Pool);

/// <summary>
/// The second layer: where water runs. Rivers here are not painted on afterwards, and nothing is
/// simulated: the land is covered with points, one to a cell of a honeycomb, and each point sends
/// its water to one of the six round it that lie lower (<see cref="Continents"/> says how high
/// each lies) - by choice the one towards low-lying land. That one rule gives a network with the
/// two things rivers must have:
/// <list type="bullet">
/// <item><b>It is connected.</b> Every point's water goes on to a lower point, and from there to a
/// lower one, until it reaches the sea - or, where the land does have a hollow, the bottom of it,
/// where it stands as a lake. Streams join and never part; none ends in the middle of a slope; no
/// two cross, because the lines between neighbours of a honeycomb never do.</item>
/// <item><b>It runs downhill all the way.</b> A bed is as high as its points, and each point is
/// lower than the one before it.</item>
/// </list>
/// A valley is a river once enough valleys have run together to fill it: its size at a point is
/// how long the longest way down to that point is, counted up to a limit - which any piece of the
/// world can work out for itself by looking a fixed distance upstream. So a river is the same
/// river whichever piece of the world asks, and in whatever order. (The idea of a network that
/// can be worked out anywhere on its own is from Gaillard and others' "Dendry"; this is a
/// plainer relative of it. That water should wander on a plain and so gather is Scheidegger's
/// old model of a river network.)
/// </summary>
internal sealed class Drainage(uint seed, WorldSettings settings, Func<Vector2, float> liftAt)
{
    /// <summary>How far from the middle of its cell a point may lie, as a share of the spacing: little enough that the lines between neighbours cannot cross.</summary>
    private const float Scatter = 0.24f;

    /// <summary>A valley's way from point to point is bent this far to either side, as a share of its length: nothing runs straight.</summary>
    private const float Winding = 0.17f;

    private readonly float _spacing = settings.ValleySpacing, _rows = settings.ValleySpacing * 0.8660254f;
    private readonly ConcurrentDictionary<long, Node> _nodes = new();

    /// <summary>How far to either side of its line a valley can reach at most (m): what anyone gathering the valleys near a place has to allow for.</summary>
    public float WidestReach => 0.42f * _spacing;

    /// <summary>One of the points water is gathered at. What it is worked out to be never changes: threads may work it out twice, and get the same.</summary>
    private sealed class Node(int i, int j, Vector2 spot, float lift, float lie)
    {
        public readonly int I = i, J = j;
        public readonly Vector2 Spot = spot;
        public readonly float Lift = lift;
        public readonly float Lie = lie;     // how the land lies there (LieAt): low where valleys run together
        public volatile Node? To;            // where its water goes; itself, if nowhere (the sea, or the bottom of a hollow)
        public volatile sbyte[]? Sizes;      // how long the longest way down to it is, looking so many points upstream: 0 where not yet worked out
    }

    private Node NodeAt(int i, int j) => _nodes.GetOrAdd(((long)i << 32) | (uint)j, static (_, at) =>
    {
        (int i, int j, Drainage self) = at;
        Vector2 middle = new((i + 0.5f * (j & 1)) * self._spacing, j * self._rows);
        Vector2 spot = middle + self._spacing * Scatter * 2f * new Vector2(Noise.Chance(i, j, self.Seed ^ 0xB1u) - 0.5f, Noise.Chance(i, j, self.Seed ^ 0xB2u) - 0.5f);
        return new Node(i, j, spot, self.Lift(spot), self.LieAt(spot));
    }, (i, j, this));

    private uint Seed => seed;

    private float Lift(Vector2 spot) => liftAt(spot);

    /// <summary>The six points round a point.</summary>
    private Node Neighbour(Node node, int which)
    {
        int shift = node.J & 1;   // (the rows of a honeycomb are set off from one another by half a cell)
        return which switch
        {
            0 => NodeAt(node.I + 1, node.J),
            1 => NodeAt(node.I - 1, node.J),
            2 => NodeAt(node.I + shift, node.J + 1),
            3 => NodeAt(node.I + shift - 1, node.J + 1),
            4 => NodeAt(node.I + shift, node.J - 1),
            _ => NodeAt(node.I + shift - 1, node.J - 1),
        };
    }

    /// <summary>
    /// How the land lies at a spot, about -1 to 1, a swell to every few valleys: low where valleys
    /// run together, high where the hills between them stand. (Whoever raises the hills asks the same.)
    /// </summary>
    public float LieAt(Vector2 spot) => Noise.Layered(spot.X, spot.Y, 4.2f * _spacing, 2, seed ^ 0xB7u);

    /// <summary>A drop from point to point (m) that counts for as much, in choosing a way down, as the whole difference between low-lying land and high.</summary>
    private const float SteepEnough = 14f;

    /// <summary>
    /// Where a point's water goes: to one of the six round it that lie lower - never to one that does
    /// not, which is all that connects the rivers and keeps them running downhill. Among those it
    /// takes the way that leads towards low-lying land, the more surely the gentler the ground (on a
    /// steep slope water goes straight down; on a plain it wanders, and finds other water). At the
    /// shore it goes into the sea. With none lower, the point is the bottom of a hollow, and keeps its water.
    /// </summary>
    private Node Downhill(Node node)
    {
        if (node.To is { } known)
        {
            return known;
        }

        Node chosen = node;
        if (node.Lift > -1.5f)   // (what is well under the sea sends its water nowhere)
        {
            float best = float.MaxValue;
            for (int which = 0; which < 6; which++)
            {
                Node other = Neighbour(node, which);
                if (other.Lift >= node.Lift - 0.01f)
                {
                    continue;
                }

                float drop = node.Lift - other.Lift;
                float worth = other.Lift < 0f && node.Lift >= 0f
                    ? -100f - drop
                    : other.Lie + 0.45f * Noise.Chance(node.I * 6 + which, node.J, seed ^ 0xB8u) - drop / SteepEnough;
                if (worth < best)
                {
                    (best, chosen) = (worth, other);
                }
            }
        }

        node.To = chosen;
        return chosen;
    }

    /// <summary>The furthest the valleys are pulled about from where they are drawn (m).</summary>
    private const float Pulled = 12f;

    /// <summary>
    /// The valleys are not cut into the land as they are drawn - straight from bend to bend - but
    /// pulled about a little, broadly and finely: no bank runs straight, no stretch of river is
    /// quite like the next. This is where a spot on the ground lies on the drawing.
    /// </summary>
    public Vector2 OnTheDrawing(Vector2 spot)
    {
        Vector3 broad = Noise.WithSlope(spot.X / 90f, spot.Y / 90f, seed ^ 0xC1u);
        Vector3 fine = Noise.WithSlope(spot.X / 24f, spot.Y / 24f, seed ^ 0xC2u);
        Vector2 pull = 3.2f * new Vector2(broad.Y, broad.Z) + 0.7f * new Vector2(fine.Y, fine.Z);
        float far = pull.Length();
        return spot + (far > Pulled ? pull * (Pulled / far) : pull);
    }

    /// <summary>The other way: where on the ground a spot of the drawing lies.</summary>
    private Vector2 OnTheGround(Vector2 drawn)
    {
        Vector2 spot = drawn;
        for (int n = 0; n < 12; n++)
        {
            spot += drawn - OnTheDrawing(spot);
        }

        return spot;
    }

    /// <summary>How long the longest way down to a point is, in points, looking no further upstream than <paramref name="far"/>: 1 for a point nothing drains to.</summary>
    private int Size(Node node, int far)
    {
        sbyte[] sizes = node.Sizes ??= new sbyte[settings.RiverFull + 1];
        if (sizes[far] != 0)
        {
            return sizes[far];
        }

        int size = 1;
        if (far > 0)
        {
            for (int which = 0; which < 6; which++)
            {
                Node other = Neighbour(node, which);
                if (other.Lift > node.Lift && ReferenceEquals(Downhill(other), node))
                {
                    size = Math.Max(size, 1 + Size(other, far - 1));
                }
            }
        }

        sizes[far] = (sbyte)size;
        return size;
    }

    private int Size(Node node) => Size(node, settings.RiverFull - 1);

    /// <summary>How far below the land a valley of a size has cut its bed (m).</summary>
    private static float Cut(int size) => 0.5f + 1.05f * MathF.Pow(size, 1.15f);

    /// <summary>
    /// The height of the bed at a point. On land, so far below the land as its valley has cut - but a
    /// river comes to the sea at the sea's level, not far under it; under the sea, the sea floor, and
    /// lower than any river's mouth. Either way a point's bed is never higher than the bed of a point that drains to it.
    /// </summary>
    private float Bed(Node node)
    {
        if (node.Lift < 0f)
        {
            return MathF.Min(node.Lift, -0.7f - 0.1f * settings.RiverFull);
        }

        int size = Size(node);
        return MathF.Max(node.Lift - Cut(size), -0.5f - 0.1f * size);
    }

    /// <summary>Half the width of the water in a valley of a size (m): none until enough valleys have run together.</summary>
    private float HalfWidth(int size)
    {
        if (size < settings.StreamFrom)
        {
            return 0f;
        }

        float grown = (size - settings.StreamFrom + 1f) / (settings.RiverFull - settings.StreamFrom + 1f);
        return MathF.Max(settings.RiverHalfWidth * grown * MathF.Sqrt(grown), 0.4f);
    }

    /// <summary>How far to either side a valley of a size reaches (m).</summary>
    private float ReachOf(int size) => MathF.Min(WidestReach, 26f + 14f * size);

    /// <summary>
    /// Gathers the stretches of valley, and the pools, that come within reach of a piece of ground:
    /// all that is needed to shape the ground there, whoever asks and whenever.
    /// </summary>
    /// <param name="min">One corner of the ground (x, z).</param>
    /// <param name="max">The corner opposite.</param>
    /// <param name="into">Added to (not emptied).</param>
    public void Gather(Vector2 min, Vector2 max, List<Reach> into)
    {
        // (A valley can begin a point and a half away from where it passes: points are looked at that far out.)
        (min, max) = (min - new Vector2(Pulled), max + new Vector2(Pulled));   // (the ground there may lie this far off on the drawing)
        float margin = WidestReach + _spacing * 1.9f;
        int j0 = (int)MathF.Floor((min.Y - margin) / _rows), j1 = (int)MathF.Ceiling((max.Y + margin) / _rows);
        int i0 = (int)MathF.Floor((min.X - margin) / _spacing) - 1, i1 = (int)MathF.Ceiling((max.X + margin) / _spacing);
        Span<Vector2> way = stackalloc Vector2[5];
        for (int j = j0; j <= j1; j++)
        {
            for (int i = i0; i <= i1; i++)
            {
                Node node = NodeAt(i, j);
                if (node.Lift < -1.5f)
                {
                    continue;
                }

                Node to = Downhill(node);
                int size = Size(node);
                float reach = ReachOf(size);
                if (ReferenceEquals(to, node))
                {
                    // The bottom of a hollow: what runs into it stands there as a pool.
                    if (size >= 2 && node.Lift >= 0f)
                    {
                        float pool = _spacing * (0.10f + 0.03f * size) * (0.7f + 0.6f * Noise.Chance(node.I, node.J, seed ^ 0xB3u));
                        if (Near(node.Spot, node.Spot, pool + WidestReach, min, max))
                        {
                            into.Add(new Reach(node.Spot, node.Spot, Bed(node), Bed(node), 0f, 0f, reach, pool));
                        }
                    }

                    continue;
                }

                // Its way down to the next point, bent: a middle pushed aside, and each half's middle again.
                Vector2 line = to.Spot - node.Spot;
                Vector2 aside = new(-line.Y, line.X);
                way[0] = node.Spot;
                way[4] = to.Spot;
                way[2] = node.Spot + 0.5f * line + aside * (Winding * 2f * (Noise.Chance(node.I, node.J, seed ^ 0xB4u) - 0.5f));
                way[1] = 0.5f * (way[0] + way[2]) + aside * (Winding * (Noise.Chance(node.I, node.J, seed ^ 0xB5u) - 0.5f));
                way[3] = 0.5f * (way[2] + way[4]) + aside * (Winding * (Noise.Chance(node.I, node.J, seed ^ 0xB6u) - 0.5f));
                float length = 0f;
                for (int n = 0; n < 4; n++)
                {
                    length += Vector2.Distance(way[n], way[n + 1]);
                }

                int sizeTo = Size(to);
                float bedFrom = Bed(node), bedTo = Bed(to), widthFrom = HalfWidth(size), widthTo = HalfWidth(sizeTo), reachTo = ReachOf(sizeTo);
                float gone = 0f;
                for (int n = 0; n < 4; n++)
                {
                    float begins = gone / length;
                    gone += Vector2.Distance(way[n], way[n + 1]);
                    float ends = gone / length;
                    if (Near(way[n], way[n + 1], WidestReach, min, max))
                    {
                        into.Add(new Reach(
                            way[n], way[n + 1],
                            bedFrom + (bedTo - bedFrom) * begins, bedFrom + (bedTo - bedFrom) * ends,
                            widthFrom + (widthTo - widthFrom) * begins, widthFrom + (widthTo - widthFrom) * ends,
                            reach + (reachTo - reach) * 0.5f * (begins + ends), 0f));
                    }
                }
            }
        }
    }

    /// <summary>True if a line from one spot to another comes within a distance of a piece of ground.</summary>
    private static bool Near(Vector2 from, Vector2 to, float within, Vector2 min, Vector2 max) =>
        MathF.Max(from.X, to.X) + within >= min.X && MathF.Min(from.X, to.X) - within <= max.X
        && MathF.Max(from.Y, to.Y) + within >= min.Y && MathF.Min(from.Y, to.Y) - within <= max.Y;

    /// <summary>What the water has made of the ground at a spot.</summary>
    /// <param name="Height">The ground's height with the valleys cut into it (m).</param>
    /// <param name="Water">The height of the water's surface there, if the spot is in a river or a pool; otherwise negative infinity.</param>
    /// <param name="Valley">How much of a valley floor the spot is: 1 in a bed and on its banks, 0 out of every valley's reach.</param>
    /// <param name="Wet">How near water the spot is: 1 at a river's or a pool's edge, 0 from as far off as the water reaches into its banks - some tens of metres from a stream, more than a hundred from a river.</param>
    /// <param name="Away">How far the nearest valley's line is (m), of those gathered: what the ridges between valleys are raised by.</param>
    public readonly record struct Carved(float Height, float Water, float Valley, float Wet, float Away);

    /// <summary>How nearly as near two valleys have to be (m) for the ground between to be rounded off.</summary>
    private const float RidgeRounded = 80f;

    /// <summary>Cuts the valleys into the land at a spot.</summary>
    /// <param name="spot">The spot, as it lies on the drawing of the valleys (<see cref="OnTheDrawing"/>).</param>
    /// <param name="lift">How high the land lies there before (m).</param>
    /// <param name="widest">The furthest a valley reaches (<see cref="WidestReach"/>): a valley further off than that is as good as none.</param>
    /// <param name="reaches">The stretches of valley within reach, from <see cref="Gather"/>.</param>
    public static Carved Carve(Vector2 spot, float lift, float widest, ReadOnlySpan<Reach> reaches)
    {
        // Each valley within reach cuts the land down to its own floor - wholly in its bed, not at all
        // at its edge - and the ground is as low as the deepest cut leaves it: water wears land away,
        // it does not heap it up. So a bend is as wide as its two stretches together, and where
        // valleys meet (their beds agree there) the lower floor runs through.
        float lowest = float.MaxValue, floors = 0f, water = float.NegativeInfinity, wet = 0f, nearest = widest, second = widest;
        foreach (ref readonly Reach reach in reaches)
        {
            float away, bed, width;
            if (reach.Pool > 0f)
            {
                away = Vector2.Distance(spot, reach.From);
                (bed, width) = (reach.BedFrom, 0f);
            }
            else
            {
                Vector2 line = reach.To - reach.From, from = spot - reach.From;
                float along = Math.Clamp(Vector2.Dot(from, line) / line.LengthSquared(), 0f, 1f);
                away = Vector2.Distance(from, line * along);
                bed = reach.BedFrom + (reach.BedTo - reach.BedFrom) * along;
                width = reach.WidthFrom + (reach.WidthTo - reach.WidthFrom) * along;
            }

            float off = Math.Clamp(away - reach.Pool, 0f, widest);
            if (off < nearest)
            {
                (nearest, second) = (off, nearest);
            }
            else if (off < second)
            {
                second = off;
            }

            if (away >= reach.Side + reach.Pool)
            {
                continue;
            }

            // The valley across: its bed, deepest in the middle; a bank; then a floor that rises gently away.
            float deep = reach.Pool > 0f ? 0.9f : width > 0f ? MathF.Min(0.35f + 0.22f * MathF.Pow(width, 0.75f), 1.5f * width) : 0f;   // (a stream begins as a trickle)
            float surface = bed + deep, bankTop = surface + 0.35f;
            float floor, edge;
            if (reach.Pool > 0f)
            {
                float into = away / reach.Pool;
                floor = into < 1f ? bed - 1.8f * (1f - into * into) : MathF.Min(bed + 0.12f * (away - reach.Pool), bankTop + 0.03f * (away - reach.Pool));
                edge = reach.Pool + (bankTop - bed) / 0.12f;
            }
            else if (width <= 0f)
            {
                floor = bed + MathF.Min(0.0012f * away * away, 0.04f * away);   // a dry valley: a rounded bottom
                edge = 2f;
            }
            else
            {
                float bank = (bankTop - (bed + 0.85f * deep)) / 0.45f;
                floor = away <= width
                    ? bed + 0.85f * deep * (away / width) * (away / width)
                    : MathF.Min(bed + 0.85f * deep + 0.45f * (away - width), bankTop + 0.03f * (away - width - bank));
                edge = width + bank;
            }

            float claim = 1f - Noise.Smooth(edge + 2f, reach.Side + reach.Pool, away);
            lowest = MathF.Min(lowest, lift + (floor - lift) * claim);
            floors = MathF.Max(floors, claim);
            if (deep > 0f)
            {
                if (away < edge + 1f)
                {
                    water = MathF.Max(water, surface);
                }

                wet = MathF.Max(wet, 1f - Noise.Smooth(edge, edge + (reach.Pool > 0f ? 80f : 12f + 10f * width), away));   // (a river wets its banks further than a stream)
            }
        }

        // (Where two valleys are about as near - the top of the ridge between them, the fork where they meet - a little nearer than either: ridges with rounded tops.)
        float both = MathF.Max(RidgeRounded - (second - nearest), 0f) / RidgeRounded;
        nearest = MathF.Max(nearest - 0.25f * RidgeRounded * both * both, 0f);
        if (floors <= 0f)
        {
            return new Carved(lift, float.NegativeInfinity, 0f, 0f, nearest);
        }

        float height = lowest;
        return new Carved(height, water > height ? water : float.NegativeInfinity, floors, wet, nearest);
    }

    // ---- For looking at the network itself: tests, and pictures ----

    /// <summary>A point of the network as anyone may see it.</summary>
    /// <param name="Spot">Where it lies (x, z).</param>
    /// <param name="Bed">The height of the valley's bed there (m).</param>
    /// <param name="Size">How long the longest way down to it is, in points, up to the size of a full river.</param>
    /// <param name="HalfWidth">Half the width of its water (m); 0 if it runs dry.</param>
    /// <param name="Ends">Whether its water goes on, or the point is in the sea, or the bottom of a hollow.</param>
    public readonly record struct Point(Vector2 Spot, float Bed, int Size, float HalfWidth, End Ends);

    /// <summary>What becomes of the water at a point.</summary>
    public enum End
    {
        /// <summary>It goes on to a lower point.</summary>
        GoesOn,

        /// <summary>The point is under the sea.</summary>
        Sea,

        /// <summary>It stands: the point is the bottom of a hollow.</summary>
        Lake,
    }

    /// <summary>The point of the network nearest a spot.</summary>
    public (int I, int J) PointNear(Vector2 spot)
    {
        int j = (int)MathF.Round(spot.Y / _rows);
        return ((int)MathF.Round(spot.X / _spacing - 0.5f * (j & 1)), j);
    }

    public Point PointAt(int i, int j)
    {
        Node node = NodeAt(i, j);
        int size = Size(node);
        End ends = node.Lift < 0f ? End.Sea : ReferenceEquals(Downhill(node), node) ? End.Lake : End.GoesOn;
        return new Point(OnTheGround(node.Spot), Bed(node), size, HalfWidth(size), ends);
    }

    /// <summary>The point a point's water goes to; itself if it goes nowhere.</summary>
    public (int I, int J) DownhillOf(int i, int j)
    {
        Node to = Downhill(NodeAt(i, j));
        return (to.I, to.J);
    }

    /// <summary>How many points have been worked out so far.</summary>
    public int PointsKnown => _nodes.Count;
}
