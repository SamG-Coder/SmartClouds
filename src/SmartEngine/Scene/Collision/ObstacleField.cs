using System.Numerics;

namespace SmartEngine.Scene.Collision;

/// <summary>
/// A set of <see cref="Obstacle"/>s that does not change, arranged so that asking about one spot
/// looks only at what stands near it: the ground is divided into squares, and each square knows
/// which obstacles reach into it. However many obstacles there are, a body moving about costs a
/// handful of comparisons a frame.
/// </summary>
public sealed class ObstacleField : IObstacles
{
    /// <summary>A body moves no further than this share of its own radius at a time, so that it cannot pass through anything thinner than itself.</summary>
    private const float StepShare = 0.5f;

    /// <summary>Times the body is pushed clear of what it touches after each step: enough to settle into a corner.</summary>
    private const int Settlings = 4;

    private readonly Obstacle[] _obstacles;
    private readonly Dictionary<long, int[]> _squares = [];
    private readonly float _squareSize;

    /// <summary>Nothing in the way anywhere.</summary>
    public static ObstacleField Empty { get; } = new([]);

    public int Count => _obstacles.Length;

    /// <param name="squareSize">Side of the squares the ground is divided into (m): about the size of the larger obstacles.</param>
    public ObstacleField(IEnumerable<Obstacle> obstacles, float squareSize = 2f)
    {
        _obstacles = [.. obstacles];
        _squareSize = squareSize;

        var squares = new Dictionary<long, List<int>>();
        for (int i = 0; i < _obstacles.Length; i++)
        {
            (Vector2 min, Vector2 max) = _obstacles[i].Bounds();
            (int x0, int z0) = SquareOf(min);
            (int x1, int z1) = SquareOf(max);
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    long key = Key(x, z);
                    if (!squares.TryGetValue(key, out List<int>? list))
                    {
                        squares[key] = list = [];
                    }

                    list.Add(i);
                }
            }
        }

        foreach ((long key, List<int> list) in squares)
        {
            _squares[key] = [.. list];
        }
    }

    public Vector2 Move(Vector2 from, Vector2 to, float radius, float low, float high)
    {
        if (_obstacles.Length == 0)
        {
            return to;
        }

        Vector2 travel = to - from;
        int steps = Math.Max(1, (int)MathF.Ceiling(travel.Length() / (radius * StepShare)));
        Vector2 spot = from;
        for (int step = 0; step < steps; step++)
        {
            spot += travel / steps;
            for (int settling = 0; settling < Settlings; settling++)
            {
                if (!PushClear(ref spot, radius, low, high))
                {
                    break;
                }
            }
        }

        return spot;
    }

    public float FloorAt(Vector2 spot, float reach)
    {
        float floor = float.NegativeInfinity;
        if (_squares.TryGetValue(Key(SquareOf(spot)), out int[]? near))
        {
            foreach (int index in near)
            {
                ref readonly Obstacle obstacle = ref _obstacles[index];
                if (obstacle.Rise == 0f)
                {
                    if (obstacle.Top <= reach && obstacle.Top > floor && obstacle.Covers(spot))
                    {
                        floor = obstacle.Top;
                    }
                }
                else if (obstacle.Covers(spot) && obstacle.TopAt(spot) is float sloping && sloping <= reach && sloping > floor)
                {
                    floor = sloping;   // (something climbed: as high as the spot is up it)
                }
            }
        }

        return floor;
    }

    public float CeilingAt(Vector2 spot, float above)
    {
        float ceiling = float.PositiveInfinity;
        if (_squares.TryGetValue(Key(SquareOf(spot)), out int[]? near))
        {
            foreach (int index in near)
            {
                ref readonly Obstacle obstacle = ref _obstacles[index];
                if (obstacle.Bottom >= above && obstacle.Bottom < ceiling && obstacle.Covers(spot))
                {
                    ceiling = obstacle.Bottom;
                }
            }
        }

        return ceiling;
    }

    /// <summary>
    /// Pushes a body out of the thing it has gone deepest into at one spot, and returns true if
    /// there was any. (One at a time, deepest first: where two boxes stand side by side in one
    /// wall, pushing clear of the one in front leaves the body clear of the other's corner too,
    /// which would otherwise nudge it along the wall.)
    /// </summary>
    private bool PushClear(ref Vector2 spot, float radius, float low, float high)
    {
        float deepest = 0f;
        Vector2 push = Vector2.Zero;
        (int x0, int z0) = SquareOf(spot - new Vector2(radius));
        (int x1, int z1) = SquareOf(spot + new Vector2(radius));
        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (!_squares.TryGetValue(Key(x, z), out int[]? near))
                {
                    continue;
                }

                foreach (int index in near)
                {
                    ref readonly Obstacle obstacle = ref _obstacles[index];
                    if (obstacle.Top <= low || obstacle.Bottom >= high)
                    {
                        continue;   // stepped over, or wholly overhead
                    }

                    // The nearest point of the footprint to the body's middle, in the footprint's own frame.
                    Vector2 own = obstacle.ToOwn(spot);
                    Vector2 half = new(obstacle.HalfLength, obstacle.HalfWidth);
                    Vector2 away = own - Vector2.Clamp(own, -half, half);
                    float distance = away.Length();
                    if (distance >= radius)
                    {
                        continue;
                    }

                    float depth;
                    Vector2 way;
                    if (distance > 1e-5f)
                    {
                        depth = radius - distance;
                        way = away / distance * depth;
                    }
                    else if (obstacle.Bottom >= low)
                    {
                        continue;   // under something overhead (the wall over a doorway): that is a ceiling, not a wall
                    }
                    else
                    {
                        // Its middle is inside: out by the shortest way.
                        Vector2 inside = half - Vector2.Abs(own);
                        depth = MathF.Min(inside.X, inside.Y) + radius;
                        way = inside.X < inside.Y
                            ? new Vector2(own.X >= 0f ? depth : -depth, 0f)
                            : new Vector2(0f, own.Y >= 0f ? depth : -depth);
                    }

                    if (depth > deepest)
                    {
                        deepest = depth;
                        push = obstacle.FromOwn(way);
                    }
                }
            }
        }

        spot += push;
        return deepest > 0f;
    }

    private (int X, int Z) SquareOf(Vector2 spot) =>
        ((int)MathF.Floor(spot.X / _squareSize), (int)MathF.Floor(spot.Y / _squareSize));

    private static long Key((int X, int Z) square) => Key(square.X, square.Z);

    private static long Key(int x, int z) => ((long)x << 32) | (uint)z;
}
