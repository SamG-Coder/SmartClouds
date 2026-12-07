using System.Numerics;

namespace SmartWorld.Generation;

/// <summary>What the land is like at a spot before water has cut into it.</summary>
/// <param name="Height">How high it stands above the sea (m); below it, if less than nothing.</param>
/// <param name="Inland">How far from the shore it lies: 0 at the shore, 1 from three kilometres inland; less than nothing out at sea.</param>
/// <param name="Mountains">How much of a mountain range it is part of, 0 to 1.</param>
internal readonly record struct Lift(float Height, float Inland, float Mountains);

/// <summary>
/// The first layer of a world: where there is land and where sea, how high the land lies and
/// where its ranges of mountains run. All of it broad, because it is what the water is then
/// gathered on (<see cref="Drainage"/>): the shape that says which way is downhill.
/// <para>
/// So it is made to have no hollows. The seas are laid down first - long rounded shapes, one to a
/// cell of a grid with smaller ones about its shore, run together where they overlap - and the
/// land is as high as it is far from the nearest of them. How far a spot is from the nearest of a
/// number of shapes is a thing with no bottom to it anywhere but at the shapes themselves: from
/// every spot on land there is a way that goes down and down to the sea. Rivers reach the sea
/// because the land was made so, not because anything went looking for a way.
/// </para>
/// </summary>
internal sealed class Continents(uint seed, WorldSettings settings)
{
    /// <summary>How far inland the coastal flats go (m), and the height they come to.</summary>
    private const float FlatsWidth = 240f, FlatsHeight = 5f;

    /// <summary>How far inland the land has risen to its full height (m).</summary>
    private const float Risen = 3400f;

    /// <summary>How much of a mountain's height is the mass of its range; the rest is the crests that stand on it.</summary>
    public const float MassShare = 0.55f;

    /// <summary>Cells looked at to every side of a spot's own for the seas near it.</summary>
    private const int Round = 3;

    /// <summary>Smaller seas about each large one: its bays and sounds, and the lagoons behind its shore.</summary>
    private const int Bays = 4;

    /// <summary>Where two shores are within this of being equally near (m), the land between is rounded: no knife-edged divide, no needle of a cape.</summary>
    private const float Rounded = 520f;

    /// <summary>A cell is cut this many ways each way into pieces, each remembering which seas can be the nearest to anything in it.</summary>
    private const int Pieces = 8;

    /// <summary>A sea: everything within a distance of a line.</summary>
    private readonly record struct Sea(Vector2 From, Vector2 Along, float LengthSquared, float Radius)
    {
        public static Sea Lying(Vector2 middle, float turned, float half, float radius)
        {
            Vector2 along = 2f * half * new Vector2(MathF.Cos(turned), MathF.Sin(turned));
            return new Sea(middle - 0.5f * along, along, MathF.Max(along.LengthSquared(), 1e-6f), radius);
        }

        /// <summary>How far a spot is from its shore (m): less than nothing inside it.</summary>
        public float From_(Vector2 spot)
        {
            Vector2 from = spot - From;
            float along = Math.Clamp(Vector2.Dot(from, Along) / LengthSquared, 0f, 1f);
            return Vector2.Distance(from, Along * along) - Radius;
        }
    }

    /// <summary>
    /// What a thread last found out about the seas: those round the cell it was asked about, and of
    /// those the few that can be nearest to anything in the piece of the cell it was asked about.
    /// Asked again about the same piece, as it nearly always is, it need not look again.
    /// </summary>
    private sealed class Near
    {
        public Continents? Of;
        public int X, Z, Count;
        public bool Any;
        public int PieceX, PieceZ, CloseCount;
        public readonly Sea[] Seas = new Sea[(2 * Round + 1) * (2 * Round + 1) * (1 + Bays)];
        public readonly Sea[] Close = new Sea[(2 * Round + 1) * (2 * Round + 1) * (1 + Bays)];
        public readonly float[] Away = new float[(2 * Round + 1) * (2 * Round + 1) * (1 + Bays)];
    }

    [ThreadStatic]
    private static Near? t_near;

    /// <summary>The furthest from a shore that is told apart (m): land further than that from any sea is all one to the world.</summary>
    private float Furthest => 1.1f * settings.ContinentSize;

    private Near SeasClose(Vector2 spot)
    {
        float size = settings.ContinentSize, piece = size / Pieces;
        int pieceX = (int)MathF.Floor(spot.X / piece), pieceZ = (int)MathF.Floor(spot.Y / piece);
        Near near = t_near ??= new Near();
        bool same = ReferenceEquals(near.Of, this) && near.Any;
        if (same && near.PieceX == pieceX && near.PieceZ == pieceZ)
        {
            return near;
        }

        int cellX = pieceX >> 3, cellZ = pieceZ >> 3;   // (Pieces is 8)
        if (!same || near.X != cellX || near.Z != cellZ)
        {
            (near.Of, near.Any, near.X, near.Z, near.Count) = (this, true, cellX, cellZ, 0);
            for (int z = cellZ - Round; z <= cellZ + Round; z++)
            {
                for (int x = cellX - Round; x <= cellX + Round; x++)
                {
                    if (Noise.Chance(x, z, seed ^ 0xA7u) > settings.SeaShare)
                    {
                        continue;   // (a cell with no sea of its own: where the land is widest)
                    }

                    Vector2 middle = new Vector2(x + Noise.Chance(x, z, seed ^ 0xA8u), z + Noise.Chance(x, z, seed ^ 0xA9u)) * size;
                    float half = size * (0.08f + 0.36f * Noise.Chance(x, z, seed ^ 0xABu));
                    float radius = size * (0.10f + 0.15f * Noise.Chance(x, z, seed ^ 0xACu));
                    Sea sea = Sea.Lying(middle, MathF.Tau * Noise.Chance(x, z, seed ^ 0xAAu), half, radius);
                    near.Seas[near.Count++] = sea;
                    for (uint bay = 0; bay < Bays; bay++)
                    {
                        uint own = seed ^ (0xAD0u + bay * 0x100u);
                        float outward = MathF.Tau * Noise.Chance(x, z, own);
                        Vector2 about = sea.From + sea.Along * Noise.Chance(x, z, own + 1u)
                            + radius * (0.55f + 0.8f * Noise.Chance(x, z, own + 2u)) * new Vector2(MathF.Cos(outward), MathF.Sin(outward));
                        near.Seas[near.Count++] = Sea.Lying(about, MathF.Tau * Noise.Chance(x, z, own + 3u),
                            size * 0.22f * Noise.Chance(x, z, own + 4u), size * (0.04f + 0.11f * Noise.Chance(x, z, own + 5u)));
                    }
                }
            }
        }

        // Of those, the ones that can be either of the two nearest to any spot in this piece: a sea
        // is no nearer anywhere in the piece than at its middle less half the way across, and the two
        // nearest are no further than at the middle plus as much.
        Vector2 at = new Vector2(pieceX + 0.5f, pieceZ + 0.5f) * piece;
        float least = Furthest, next = least;
        for (int n = 0; n < near.Count; n++)
        {
            float away = near.Away[n] = near.Seas[n].From_(at);
            if (away < least)
            {
                (least, next) = (away, least);
            }
            else if (away < next)
            {
                next = away;
            }
        }

        float within = next + 2f * 0.7072f * piece;
        (near.PieceX, near.PieceZ, near.CloseCount) = (pieceX, pieceZ, 0);
        for (int n = 0; n < near.Count; n++)
        {
            if (near.Away[n] <= within)
            {
                near.Close[near.CloseCount++] = near.Seas[n];
            }
        }

        return near;
    }

    /// <summary>How far a spot is from the shore (m): on land more than nothing, in the sea less.</summary>
    private float FromShore(Vector2 spot)
    {
        Near near = SeasClose(spot);
        float least = Furthest, next = least;
        for (int n = 0; n < near.CloseCount; n++)
        {
            float away = near.Close[n].From_(spot);
            if (away < least)
            {
                (least, next) = (away, least);
            }
            else if (away < next)
            {
                next = away;
            }
        }

        // The nearest shore - a little nearer where a second is about as near, which rounds the land between two seas.
        float both = MathF.Max(Rounded - (next - least), 0f) / Rounded;
        return least - 0.25f * Rounded * both * both;
    }

    public Lift At(Vector2 spot)
    {
        // The seas' shapes are bent, broadly and then more and more finely, so that no shore runs
        // straight or round - but hardly ever folded over, which would make hollows of its own.
        float size = settings.ContinentSize;
        Vector2 bent = spot
            + 0.13f * size * new Vector2(
                Noise.Layered(spot.X, spot.Y, 0.55f * size, 2, seed ^ 0xA1u),
                Noise.Layered(spot.X + 9173f, spot.Y - 2741f, 0.55f * size, 2, seed ^ 0xA2u))
            + 0.055f * size * new Vector2(
                Noise.Layered(spot.X, spot.Y, 0.22f * size, 2, seed ^ 0xA3u),
                Noise.Layered(spot.X - 3319f, spot.Y + 7127f, 0.22f * size, 2, seed ^ 0xA4u))
            + 0.014f * size * new Vector2(
                Noise.Layered(spot.X, spot.Y, 0.07f * size, 2, seed ^ 0xAEu),
                Noise.Layered(spot.X + 5519f, spot.Y + 1877f, 0.07f * size, 2, seed ^ 0xAFu));
        float away = FromShore(bent);

        float height;
        if (away < 0f)
        {
            // The sea floor: shelving off the shore, then down to the deep.
            float shelf = Noise.Smooth(0f, -260f, away), deep = Noise.Smooth(-260f, -1500f, away);
            height = -7f * shelf - (settings.SeaDepth - 7f) * deep;
        }
        else
        {
            // Flats along the coast, then rising inland - some lands higher than others - and always
            // a little more the further in, so that even the widest land has a way down.
            float flats = FlatsHeight * Noise.Smooth(0f, FlatsWidth, away);
            float lies = 0.72f + 0.28f * Noise.At(spot.X / (1.7f * size), spot.Y / (1.7f * size), seed ^ 0xA6u);
            height = flats + (settings.UplandHeight - FlatsHeight) * lies * Noise.Smooth(0.5f * FlatsWidth, Risen, away) + 0.008f * away;
        }

        // Where a range of mountains runs the whole land is lifted, broadly: the mass of the range.
        // Its crests and crags, like the hills of the lowlands, are not here: they are raised between
        // the valleys once the water has found its way (BiomeMap).
        float range = Noise.Smooth(0.42f, 0.70f, 0.5f + 0.5f * Noise.At(spot.X / (1.9f * settings.RangeSize), spot.Y / (1.9f * settings.RangeSize), seed ^ 0xA5u));
        float mountains = Noise.Smooth(350f, 2200f, away) * range;
        height += MassShare * settings.MountainHeight * mountains;

        return new Lift(height, Math.Clamp(away / 3000f, -1f, 1f), mountains);
    }
}
