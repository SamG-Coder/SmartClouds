using System.Numerics;
using SmartBuildings.Finishes;
using SmartBuildings.Structure;
using SmartEngine.Scene.Collision;

namespace SmartBuildings.Roofing;

/// <summary>The sides of a cell of roof, by the way they look: for saying which of them have eaves.</summary>
[Flags]
public enum RoofSides
{
    None = 0,
    North = 1,
    East = 2,
    South = 4,
    West = 8,
    All = North | East | South | West,
}

/// <summary>One cell a roof covers.</summary>
/// <param name="X">Its place on the roof's own grid, counted along the grid's x ...</param>
/// <param name="Z">... and along its z.</param>
/// <param name="Ceiling">What the ceiling under it is painted, or null for the usual white.</param>
/// <param name="Eaves">
/// The sides on which the roof reaches out past the cell as eaves: the sides a wall stands under,
/// which the eaves keep the rain off. On its other sides the roof stops at the cell's edge - over
/// the middle of a room, say, while a roof is being built - and its underside there is ceiling
/// right up to the edge, with nothing hanging down but the board along it.
/// </param>
public readonly record struct RoofCell(int X, int Z, Paint? Ceiling = null, RoofSides Eaves = RoofSides.All);

/// <summary>
/// A tiled roof over a set of cells of a grid, hipped all round: every edge of it has eaves, and
/// the roof rises from every one of them at the same pitch. Whatever outline the cells make - a
/// rectangle, an L, a ring - the hips, valleys and ridges follow from it, because a roof of one
/// pitch over an outline of right angles is as high at any point as that point is far from the
/// outline, measured square to the nearer wall.
/// <para>
/// Where a wall stands under its edge the roof reaches half a cell out past it: the eaves, with a
/// lining under them a little below the top of the wall. A fascia board and a gutter run along
/// every edge. Under the cells themselves is a flat ceiling, level with the wall tops. It rises 5 in 12 (22.6 degrees),
/// which makes the slope over half a cell 13/12 of it: two courses of tiles exactly.
/// </para>
/// </summary>
/// <param name="Corner">Where the grid's own corner (cell 0, 0's least x and z) lies on the ground (x, z), in metres.</param>
/// <param name="East">The way the grid's x runs; it is made a unit vector. Its z runs a quarter turn on from that.</param>
/// <param name="CellSize">Side of a cell (m).</param>
/// <param name="Base">Height of the tops of the walls the roof rests on (m): where its ceiling is.</param>
/// <param name="Cells">The cells it covers.</param>
/// <param name="Tiles">What it is tiled with.</param>
public sealed record HipRoof(Vector2 Corner, Vector2 East, float CellSize, float Base, IReadOnlyList<RoofCell> Cells, RoofTiles Tiles) : Part
{
    /// <summary>Rise of the roof for every metre in from its edge: 5 in 12.</summary>
    public const float Rise = 5f / 12f;

    /// <summary>Length up the slope for every metre in from the edge.</summary>
    public const float Slope = 13f / 12f;

    /// <summary>Height of the board along the edge of the eaves (m).</summary>
    public const float FasciaHeight = 0.19f;

    private const float TileLift = 0.006f;       // the deck the tiles lie on is this far above the top of the fascia, at the very edge (m)
    private const float GutterDepth = 0.115f;    // front to back (m)
    private const float GutterHeight = 0.105f;
    private const float GutterBelowEdge = 0.012f;   // its rim is this far below the top of the fascia (m)
    private const float CapWidth = 0.125f;       // a capping tile reaches this far either side of a hip or a ridge (m)
    private const float CapLength = 0.40f;       // ... and this much of its length shows (m)

    public Vector2 East { get; } = East.LengthSquared() > 1e-12f
        ? Vector2.Normalize(East)
        : throw new ArgumentException("A roof's grid needs a direction.", nameof(East));

    /// <summary>How far below the tops of the walls the lining under the eaves is (m): what of the wall shows outside ends there.</summary>
    public float Drop { get; init; } = 0.172f;

    /// <summary>What the fascia and the gutter are painted.</summary>
    public Paint Trim { get; init; } = Paint.TrimBrown;

    /// <summary>
    /// What lies under the tiles, a hair below them: seen between them close to, where they are cut
    /// along a valley - and, from too far off for the tiles themselves to be drawn, in their place.
    /// So it is the tiles' own colour, darkened as their hollows darken them.
    /// </summary>
    public Paint Deck { get; init; } = new("Under the tiles", new Vector3(0.150f, 0.078f, 0.046f), 0f);

    /// <summary>What the lining under the eaves is painted, and a ceiling that has no paint of its own.</summary>
    public Paint Lining { get; init; } = Paint.CeilingWhite;

    /// <summary>0, or a number of its own: the same roof made again has the same tiles.</summary>
    public int Identity { get; init; }

    internal override int Piece => Identity;

    public override Part Placed(in Matrix3x2 onto) =>
        new HipRoof(Vector2.Transform(Corner, onto), Vector2.TransformNormal(East, onto), CellSize, Base, Cells, Tiles)
        {
            Drop = Drop,
            Trim = Trim,
            Deck = Deck,
            Lining = Lining,
            Identity = Identity,
        };

    /// <summary>
    /// The roof set out on a grid of half cells: which squares of it are under the roof, which of
    /// those under a ceiling, and for every corner of a square how many half cells in from the
    /// roof's edge it is - which is how high the roof is there.
    /// </summary>
    private sealed class Layout
    {
        public readonly int FirstI, FirstJ;   // the half cell that is square 0, 0 (one row of nothing all round is kept)
        public readonly int Wide, Deep;       // squares each way
        public readonly bool[,] Under;        // under the roof
        public readonly bool[,] Ceiled;       // ... and one of the roof's own cells
        public readonly Paint?[,] Ceiling;
        public readonly int[,] In;            // for each corner of a square (Wide + 1 by Deep + 1): half cells in from the edge

        public Layout(IReadOnlyList<RoofCell> cells)
        {
            int minI = int.MaxValue, minJ = int.MaxValue, maxI = int.MinValue, maxJ = int.MinValue;
            foreach (RoofCell cell in cells)
            {
                minI = Math.Min(minI, 2 * cell.X - 1);
                maxI = Math.Max(maxI, 2 * cell.X + 2);
                minJ = Math.Min(minJ, 2 * cell.Z - 1);
                maxJ = Math.Max(maxJ, 2 * cell.Z + 2);
            }

            FirstI = minI - 1;
            FirstJ = minJ - 1;
            Wide = maxI - minI + 3;
            Deep = maxJ - minJ + 3;
            Under = new bool[Wide, Deep];
            Ceiled = new bool[Wide, Deep];
            Ceiling = new Paint?[Wide, Deep];
            foreach (RoofCell cell in cells)
            {
                for (int j = -1; j <= 2; j++)
                {
                    for (int i = -1; i <= 2; i++)
                    {
                        // The cell's own four squares; beside them the eaves of each side that has them; and at a
                        // corner, where both the sides that meet there have them, the square that joins the two.
                        bool own = i is 0 or 1 && j is 0 or 1;
                        RoofSides beyond = (j < 0 ? RoofSides.North : j > 1 ? RoofSides.South : RoofSides.None)
                            | (i < 0 ? RoofSides.West : i > 1 ? RoofSides.East : RoofSides.None);
                        if (!own && (cell.Eaves & beyond) != beyond)
                        {
                            continue;
                        }

                        int a = 2 * cell.X + i - FirstI, b = 2 * cell.Z + j - FirstJ;
                        Under[a, b] = true;
                        if (own)
                        {
                            Ceiled[a, b] = true;
                            Ceiling[a, b] = cell.Ceiling;
                        }
                    }
                }
            }

            // How far in each corner is: none for one on the edge or outside it, and for the rest
            // one more than the least of the eight round it - worked out in two sweeps.
            In = new int[Wide + 1, Deep + 1];
            const int Far = 1 << 20;
            for (int q = 0; q <= Deep; q++)
            {
                for (int p = 0; p <= Wide; p++)
                {
                    In[p, q] = IsUnder(p - 1, q - 1) && IsUnder(p, q - 1) && IsUnder(p - 1, q) && IsUnder(p, q) ? Far : 0;
                }
            }

            for (int q = 1; q <= Deep; q++)
            {
                for (int p = 1; p < Wide; p++)
                {
                    In[p, q] = Math.Min(In[p, q], 1 + Math.Min(Math.Min(In[p - 1, q - 1], In[p, q - 1]), Math.Min(In[p + 1, q - 1], In[p - 1, q])));
                }
            }

            for (int q = Deep - 1; q >= 0; q--)
            {
                for (int p = Wide - 1; p >= 1; p--)
                {
                    In[p, q] = Math.Min(In[p, q], 1 + Math.Min(Math.Min(In[p + 1, q + 1], In[p, q + 1]), Math.Min(In[p - 1, q + 1], In[p + 1, q])));
                }
            }
        }

        public bool IsUnder(int a, int b) => a >= 0 && b >= 0 && a < Wide && b < Deep && Under[a, b];
    }

    /// <summary>Height of the deck the tiles lie on at the very edge of the roof (m).</summary>
    private float EdgeTop => Base - Drop + FasciaHeight + TileLift;

    internal override void AddObstacles(List<Obstacle> obstacles)
    {
        // A box to every half cell under the roof, as high as the roof is over its middle: a slope
        // taken in steps of a quarter of a metre, which is how it is walked on.
        var layout = new Layout(Cells);
        float half = 0.5f * CellSize;
        Vector2 south = new(-East.Y, East.X);
        for (int b = 0; b < layout.Deep; b++)
        {
            for (int a = 0; a < layout.Wide; a++)
            {
                if (!layout.Under[a, b])
                {
                    continue;
                }

                float deep = 0.25f * (layout.In[a, b] + layout.In[a + 1, b] + layout.In[a, b + 1] + layout.In[a + 1, b + 1]);
                Vector2 middle = Corner + East * ((layout.FirstI + a + 0.5f) * half) + south * ((layout.FirstJ + b + 0.5f) * half);
                obstacles.Add(new Obstacle(
                    middle, East, 0.5f * half, 0.5f * half, layout.Ceiled[a, b] ? Base : Base - Drop, EdgeTop + deep * half * Rise));
            }
        }
    }

    internal override void AddFaces(FaceList faces)
    {
        if (Cells.Count == 0 || CellSize <= 0f)
        {
            throw new InvalidOperationException("A roof needs cells to cover, and cells need a size.");
        }

        var layout = new Layout(Cells);
        float half = 0.5f * CellSize;
        Vector3 east = new(East.X, 0f, East.Y), south = new(-East.Y, 0f, East.X), up = Vector3.UnitY;

        // A corner of a square, on the ground; a way along the grid, in the world; and how high the roof is so far in.
        Vector3 At(float p, float q) => new Vector3(Corner.X, 0f, Corner.Y) + east * ((layout.FirstI + p) * half) + south * ((layout.FirstJ + q) * half);
        Vector3 Way(int x, int z) => east * x + south * z;
        float High(float deep) => EdgeTop + deep * half * Rise;

        AddTiles(faces, layout, half, At, Way, High);
        AddCapping(faces, layout, half, At, Way, High);
        AddEaves(faces, layout, half, At, Way);
        AddUnderside(faces, layout, half, At, east, south);
    }

    /// <summary>
    /// The tiles: one face to every stretch of roof that lies in one plane. A square of the grid
    /// is in one plane if the roof rises one way across it; if a hip or a valley crosses it from
    /// corner to corner, it is two three-cornered faces.
    /// </summary>
    private void AddTiles(FaceList faces, Layout layout, float half, Func<float, float, Vector3> at, Func<int, int, Vector3> way, Func<float, float> high)
    {
        // The squares that lie in one plane, by the plane and the row they are in: those side by side become one face.
        var rows = new SortedDictionary<(int Gx, int Gz, int Low, int Row), List<int>>();
        for (int b = 0; b < layout.Deep; b++)
        {
            for (int a = 0; a < layout.Wide; a++)
            {
                if (!layout.Under[a, b])
                {
                    continue;
                }

                int d00 = layout.In[a, b], d10 = layout.In[a + 1, b], d01 = layout.In[a, b + 1], d11 = layout.In[a + 1, b + 1];
                if (d00 + d11 == d10 + d01)
                {
                    int gx = d10 - d00, gz = d01 - d00;
                    int low = Math.Min(Math.Min(d00, d10), Math.Min(d01, d11));
                    var key = (gx, gz, low, gx != 0 ? a : b);
                    if (!rows.TryGetValue(key, out List<int>? row))
                    {
                        rows[key] = row = [];
                    }

                    row.Add(gx != 0 ? b : a);
                    continue;
                }

                // Three corners alike and one a step higher or lower: the fold runs from that one to the corner opposite.
                bool foldFrom00 = d10 == d01;   // ... which are then the two alike beside it
                (int P, int Q)[] three = foldFrom00 ? [(0, 0), (1, 1), (1, 0)] : [(1, 0), (0, 1), (0, 0)];
                (int P, int Q)[] other = foldFrom00 ? [(0, 0), (1, 1), (0, 1)] : [(1, 0), (0, 1), (1, 1)];
                AddThreeCornered(faces, layout, a, b, three, half, at, way, high);
                AddThreeCornered(faces, layout, a, b, other, half, at, way, high);
            }
        }

        foreach (((int gx, int gz, int low, int row), List<int> places) in rows)
        {
            places.Sort();
            for (int first = 0; first < places.Count;)
            {
                int last = first;
                while (last + 1 < places.Count && places[last + 1] == places[last] + 1)
                {
                    last++;
                }

                // The stretch, as corners of squares: from (a0, b0) to (a1, b1).
                int a0 = gx != 0 ? row : places[first], a1 = gx != 0 ? row + 1 : places[last] + 1;
                int b0 = gx != 0 ? places[first] : row, b1 = gx != 0 ? places[last] + 1 : row + 1;
                AddPlane(faces, layout, gx, gz, low, a0, b0, a1, b1, cut: -1, half, at, way, high);
                first = last + 1;
            }
        }
    }

    /// <summary>One of the two halves of a square a hip or a valley crosses.</summary>
    private void AddThreeCornered(
        FaceList faces, Layout layout, int a, int b, (int P, int Q)[] corners, float half,
        Func<float, float, Vector3> at, Func<int, int, Vector3> way, Func<float, float> high)
    {
        // Two of its corners are as far in as each other, on a side of the square; the roof rises square to that side, to or from the third.
        int[] deep = [.. corners.Select(c => layout.In[a + c.P, b + c.Q])];
        int odd = deep[0] == deep[1] ? 2 : deep[0] == deep[2] ? 1 : 0;
        (int P, int Q) one = corners[(odd + 1) % 3], third = corners[odd];
        int step = deep[odd] - deep[(odd + 1) % 3];
        (int P, int Q) two = corners[(odd + 2) % 3];
        bool levelAlongX = one.Q == two.Q;
        int gx = levelAlongX ? 0 : (third.P - one.P) * step, gz = levelAlongX ? (third.Q - one.Q) * step : 0;

        // The plane it lies in is as far in, at the square's lowest side, as its own lowest corner - less a step if that corner is not on that side.
        int lowest = Math.Min(deep[0], Math.Min(deep[1], deep[2]));
        (int P, int Q) lowCorner = corners[Array.IndexOf(deep, lowest)];
        int along = gx != 0 ? lowCorner.P : lowCorner.Q, uphill = gx + gz;
        int low = lowest - (uphill > 0 ? along : 1 - along);

        // Which corner of the square is not one of its three.
        (int P, int Q) missing = (0, 0);
        foreach ((int P, int Q) corner in ((int, int)[])[(0, 0), (1, 0), (0, 1), (1, 1)])
        {
            if (!corners.Contains(corner))
            {
                missing = corner;
            }
        }

        // ... as the face counts its corners: along it, then up it.
        (int ax, int az) = (-gz, gx);
        int right = ax != 0 ? (ax > 0 ? missing.P : 1 - missing.P) : (az > 0 ? missing.Q : 1 - missing.Q);
        int upper = gx != 0 ? (gx > 0 ? missing.P : 1 - missing.P) : (gz > 0 ? missing.Q : 1 - missing.Q);
        AddPlane(faces, layout, gx, gz, low, a, b, a + 1, b + 1, cut: right + 2 * upper, half, at, way, high);
    }

    /// <summary>
    /// A stretch of tiles in one plane: the squares from one corner to another, rising the way
    /// (gx, gz) from <paramref name="low"/> half cells in.
    /// </summary>
    private void AddPlane(
        FaceList faces, Layout layout, int gx, int gz, int low, int a0, int b0, int a1, int b1, int cut, float half,
        Func<float, float, Vector3> at, Func<int, int, Vector3> way, Func<float, float> high)
    {
        if (gx == 0 && gz == 0)
        {
            // Level: nothing of one pitch has such a stretch, but it is closed rather than left open.
            faces.AddFinished(Deck, Moulding.Flat, 0u, at(a0, b1) + Vector3.UnitY * high(low), way(1, 0), (a1 - a0) * half, way(0, -1), (b1 - b0) * half, openAir: true);
            return;
        }

        // Seen from outside the roof rises away, and "along" is to the right: the lowest, leftmost corner is where the stretch begins.
        (int ax, int az) = (-gz, gx);
        int p = (ax + gx) > 0 ? a0 : a1, q = (az + gz) > 0 ? b0 : b1;
        Vector3 origin = at(p, q) + Vector3.UnitY * high(low);
        Vector3 along = way(ax, az), upTheSlope = (way(gx, gz) + Vector3.UnitY * Rise) / Slope;
        float width = (ax != 0 ? a1 - a0 : b1 - b0) * half, length = half * Slope;

        // The deck: what the tiles lie on, a hair below them.
        faces.AddFinished(Deck, Moulding.Flat, 0u, origin - Vector3.Cross(along, upTheSlope) * 0.004f, along, width, upTheSlope, length, openAir: true, cut: cut);

        // The tiles, counted along the eaves from the grid's own corner and up the slope from the
        // roof's edge, so that every stretch of a plane carries on from the last. A stretch that is
        // three-cornered has its tiles cut along the hip or the valley.
        float alongEaves = ((layout.FirstI + p) * ax + (layout.FirstJ + q) * az) * half, upSlope = low * half * Slope;
        Vector3 kept = cut switch
        {
            0 => new Vector3(1f / width, 1f / length, -1f),
            1 => new Vector3(-1f / width, 1f / length, 0f),
            2 => new Vector3(1f / width, -1f / length, 0f),
            3 => new Vector3(-1f / width, -1f / length, 1f),
            _ => new Vector3(0f, 0f, 1f),
        };
        int columns = (int)MathF.Round(width / Tiles.Cover), courses = (int)MathF.Round(length / Tiles.Gauge);
        for (int course = 0; course < courses; course++)
        {
            for (int column = 0; column < columns; column++)
            {
                // Where the tile's corner is on the stretch, and what of the tile the stretch keeps.
                float x = column * Tiles.Cover, y = course * Tiles.Gauge;
                Vector3 keptOfTile = new(kept.X, kept.Y, kept.X * x + kept.Y * y + kept.Z);
                if (cut >= 0 && !AnyKept(keptOfTile, Tiles.Cover, Tiles.Gauge))
                {
                    continue;
                }

                faces.AddPiece(
                    Tiles, shape: 0u, origin + along * x + upTheSlope * y, along, Tiles.Cover, upTheSlope, Tiles.Gauge,
                    new Vector4(alongEaves + x, upSlope + y, 0f, 0f), keptOfTile);
            }
        }
    }

    /// <summary>True if any corner of a piece so wide and so long is on the side of a cut that is kept.</summary>
    private static bool AnyKept(Vector3 kept, float width, float length) =>
        kept.Z > 1e-4f || kept.X * width + kept.Z > 1e-4f || kept.Y * length + kept.Z > 1e-4f || kept.X * width + kept.Y * length + kept.Z > 1e-4f;

    /// <summary>The capping along every hip and ridge: two narrow faces that meet over it, like a roof on the roof.</summary>
    private void AddCapping(FaceList faces, Layout layout, float half, Func<float, float, Vector3> at, Func<int, int, Vector3> way, Func<float, float> high)
    {
        // Every piece of hip, from its lower end to its upper: the diagonal of a square with three corners alike and the fourth a step higher.
        var pieces = new Dictionary<(int P, int Q, int Sx, int Sz), (int P, int Q)>();
        for (int b = 0; b < layout.Deep; b++)
        {
            for (int a = 0; a < layout.Wide; a++)
            {
                if (!layout.Under[a, b])
                {
                    continue;
                }

                int d00 = layout.In[a, b], d10 = layout.In[a + 1, b], d01 = layout.In[a, b + 1], d11 = layout.In[a + 1, b + 1];
                if (d00 + d11 == d10 + d01)
                {
                    continue;
                }

                (int P, int Q) top = d11 > d00 && d10 == d01 ? (1, 1) : d00 > d11 && d10 == d01 ? (0, 0) : d10 > d01 && d00 == d11 ? (1, 0) : d01 > d10 && d00 == d11 ? (0, 1) : (-1, -1);
                if (top.P < 0)
                {
                    continue;
                }

                // Three low and one high is a hip; three high and one low, a valley, which has no capping.
                (int P, int Q) foot = (1 - top.P, 1 - top.Q);
                int others = top is (1, 1) or (0, 0) ? d10 : d00;
                if (layout.In[a + top.P, b + top.Q] != others + 1 || layout.In[a + foot.P, b + foot.Q] != others)
                {
                    continue;
                }

                pieces[(a + foot.P, b + foot.Q, top.P - foot.P, top.Q - foot.Q)] = (a + top.P, b + top.Q);
            }
        }

        // Every piece of ridge: a side of a square whose two ends are as far in as each other, and further than what lies either side of it.
        for (int q = 1; q < layout.Deep; q++)
        {
            for (int p = 1; p < layout.Wide; p++)
            {
                int here = layout.In[p, q];
                if (here == 0)
                {
                    continue;
                }

                if (layout.In[p + 1, q] == here && layout.In[p, q - 1] == here - 1 && layout.In[p + 1, q - 1] == here - 1
                    && layout.In[p, q + 1] == here - 1 && layout.In[p + 1, q + 1] == here - 1)
                {
                    pieces[(p, q, 1, 0)] = (p + 1, q);
                }

                if (layout.In[p, q + 1] == here && layout.In[p - 1, q] == here - 1 && layout.In[p - 1, q + 1] == here - 1
                    && layout.In[p + 1, q] == here - 1 && layout.In[p + 1, q + 1] == here - 1)
                {
                    pieces[(p, q, 0, 1)] = (p, q + 1);
                }
            }
        }

        // Pieces that follow one another in a line are one run of capping.
        var ends = new HashSet<(int, int, int, int)>(pieces.Select(piece => (piece.Value.P, piece.Value.Q, piece.Key.Sx, piece.Key.Sz)));
        foreach (((int p, int q, int sx, int sz) start, _) in pieces.OrderBy(piece => (piece.Key.Q, piece.Key.P, piece.Key.Sz, piece.Key.Sx)))
        {
            if (ends.Contains(start))
            {
                continue;   // not the first of its run
            }

            (int P, int Q) end = (start.p, start.q);
            while (pieces.TryGetValue((end.P, end.Q, start.sx, start.sz), out (int P, int Q) next))
            {
                end = next;
            }

            Vector3 from = at(start.p, start.q) + Vector3.UnitY * high(layout.In[start.p, start.q]);
            Vector3 to = at(end.P, end.Q) + Vector3.UnitY * high(layout.In[end.P, end.Q]);

            // The two slopes that meet along it rise towards it: for a hip, one along each way of the grid; for a ridge, from either side.
            bool ridge = start.sx == 0 || start.sz == 0;
            (int X, int Z) rises = ridge ? (start.sz, start.sx) : (start.sx, 0), risesToo = ridge ? (-start.sz, -start.sx) : (0, start.sz);
            Vector3 one = Vector3.Normalize(way(-rises.X, -rises.Z) * Rise + Vector3.UnitY), two = Vector3.Normalize(way(-risesToo.X, -risesToo.Z) * Rise + Vector3.UnitY);

            // A capping tile lies along the line with its crown out along the bisector of the two slopes; how
            // steeply they fall away from it is the tangent of the angle between a slope and that bisector.
            Vector3 run = to - from;
            float length = run.Length();
            Vector3 alongIt = run / length, crown = Vector3.Normalize(one + two), across = Vector3.Cross(alongIt, crown);
            float cosine = Vector3.Dot(one, crown), falls = MathF.Sqrt(MathF.Max(1f - cosine * cosine, 0f)) / cosine;
            for (int piece = 0; piece * CapLength < length - 0.02f; piece++)
            {
                float begun = piece * CapLength, left = length - begun;
                faces.AddPiece(
                    Tiles, shape: 1u, from + alongIt * begun, across, CapWidth, alongIt, CapLength,
                    new Vector4(begun + 3.1f * (start.p + 7 * start.q), 0f, falls, 0f), new Vector3(0f, -1f, MathF.Min(left, CapLength + 0.03f)));
            }
        }
    }

    /// <summary>The roof's edge: along the eaves the fascia board, and the gutter on the board; where it has no eaves, its own thin edge.</summary>
    private void AddEaves(FaceList faces, Layout layout, float half, Func<float, float, Vector3> at, Func<int, int, Vector3> way)
    {
        // Every side of a square that has roof on one side of it and none on the other, by the way it looks out and the line it is on.
        var runs = new SortedDictionary<(int Ox, int Oz, int Line, bool Eaves), List<int>>();
        (int X, int Z)[] sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        for (int b = 0; b < layout.Deep; b++)
        {
            for (int a = 0; a < layout.Wide; a++)
            {
                if (!layout.Under[a, b])
                {
                    continue;
                }

                foreach ((int ox, int oz) in sides)
                {
                    if (layout.IsUnder(a + ox, b + oz))
                    {
                        continue;
                    }

                    var key = (ox, oz, ox != 0 ? a + (ox > 0 ? 1 : 0) : b + (oz > 0 ? 1 : 0), !layout.Ceiled[a, b]);
                    if (!runs.TryGetValue(key, out List<int>? run))
                    {
                        runs[key] = run = [];
                    }

                    run.Add(ox != 0 ? b : a);
                }
            }
        }

        float foot = Base - Drop;
        foreach (((int ox, int oz, int line, bool eaves), List<int> places) in runs)
        {
            places.Sort();
            for (int first = 0; first < places.Count;)
            {
                int last = first;
                while (last + 1 < places.Count && places[last + 1] == places[last] + 1)
                {
                    last++;
                }

                // Seen from outside, "along" is to the right: the board begins at its left end.
                (int ax, int az) = (oz, -ox);
                int begin = (ax + az) > 0 ? places[first] : places[last] + 1;
                Vector3 start = (ox != 0 ? at(line, begin) : at(begin, line)) + Vector3.UnitY * foot;
                Vector3 along = way(ax, az), outward = way(ox, oz);
                float length = (places[last] + 1 - places[first]) * half;
                if (!eaves)
                {
                    // Where the roof stops at the edge of a cell, with no eaves: only its own edge, from the ceiling up to the tiles.
                    faces.AddFinished(Trim, Moulding.Flat, 0u, start + Vector3.UnitY * Drop, along, length, Vector3.UnitY, EdgeTop - Base + 0.012f);
                    first = last + 1;
                    continue;
                }

                faces.AddFinished(Trim, Moulding.Flat, 0u, start, along, length, Vector3.UnitY, FasciaHeight);

                // The gutter: a box on the board, its rim just under the tiles. Where the eaves turn a
                // corner outwards, the gutters that run east and west go on to meet the others.
                float before = 0f, after = 0f;
                if (oz != 0)
                {
                    int row = line - (oz > 0 ? 1 : 0);
                    bool endsLow = !layout.IsUnder(places[first] - 1, row), endsHigh = !layout.IsUnder(places[last] + 1, row);
                    (before, after) = ax > 0 ? (endsLow ? GutterDepth : 0f, endsHigh ? GutterDepth : 0f) : (endsHigh ? GutterDepth : 0f, endsLow ? GutterDepth : 0f);
                }

                float rim = foot + FasciaHeight - GutterBelowEdge;
                Vector3 corner = start - along * before + Vector3.UnitY * (rim - GutterHeight - foot);
                float gutter = length + before + after;
                faces.AddFinished(Trim, Moulding.Flat, 0u, corner + outward * GutterDepth, along, gutter, Vector3.UnitY, GutterHeight);
                faces.AddFinished(Trim, Moulding.Flat, 0u, corner, along, gutter, outward, GutterDepth);
                faces.AddFinished(Trim, Moulding.Flat, 0u, corner + outward * GutterDepth + Vector3.UnitY * GutterHeight, along, gutter, -outward, GutterDepth);
                first = last + 1;
            }
        }
    }

    /// <summary>What is seen from below: the ceiling under the roof's cells, the lining under its eaves, and the step between the two where no wall hides it.</summary>
    private void AddUnderside(FaceList faces, Layout layout, float half, Func<float, float, Vector3> at, Vector3 east, Vector3 south)
    {
        for (int b = 0; b < layout.Deep; b++)
        {
            for (int a = 0; a < layout.Wide;)
            {
                if (!layout.Under[a, b])
                {
                    a++;
                    continue;
                }

                // As far along the row as it goes on the same: ceiling of one paint, or eaves.
                int last = a;
                while (layout.IsUnder(last + 1, b) && layout.Ceiled[last + 1, b] == layout.Ceiled[a, b] && layout.Ceiling[last + 1, b] == layout.Ceiling[a, b])
                {
                    last++;
                }

                bool ceiled = layout.Ceiled[a, b];
                Vector3 corner = at(a, b) + Vector3.UnitY * (ceiled ? Base : Base - Drop);
                Vector2 pattern = new((layout.FirstI + a) * half, (layout.FirstJ + b) * half);
                faces.AddFinished(
                    ceiled ? layout.Ceiling[a, b] ?? Lining : Lining, Moulding.Lining, 0u, corner, east, (last + 1 - a) * half, south, half, pattern, openAir: !ceiled);
                a = last + 1;
            }
        }

        // Where a ceiling ends and eaves begin, the ceiling is the higher: the step, seen from under the ceiling.
        (int X, int Z)[] sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        for (int b = 0; b < layout.Deep; b++)
        {
            for (int a = 0; a < layout.Wide; a++)
            {
                if (!layout.Ceiled[a, b])
                {
                    continue;
                }

                foreach ((int ox, int oz) in sides)
                {
                    if (!layout.IsUnder(a + ox, b + oz) || layout.Ceiled[a + ox, b + oz])
                    {
                        continue;
                    }

                    // It looks back in under the ceiling: "along" is to the right for someone under it looking out.
                    Vector3 inward = east * -ox + south * -oz;
                    Vector3 along = Vector3.Cross(Vector3.UnitY, inward);
                    float p = a + (ox > 0 ? 1 : 0), q = b + (oz > 0 ? 1 : 0);
                    Vector3 one = ox != 0 ? at(p, b) : at(a, q), other = ox != 0 ? at(p, b + 1) : at(a + 1, q);
                    Vector3 start = Vector3.Dot(other - one, along) > 0f ? one : other;
                    faces.AddFinished(Lining, Moulding.Flat, 0u, start + Vector3.UnitY * (Base - Drop), along, half, Vector3.UnitY, Drop);
                }
            }
        }
    }
}
