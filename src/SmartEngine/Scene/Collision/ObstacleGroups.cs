using System.Numerics;

namespace SmartEngine.Scene.Collision;

/// <summary>
/// What is solid, as groups that come and go: each group a set of obstacles under a name of its
/// own - a building, say - that can be replaced or taken away without the others being touched.
/// A body moving about is checked against the groups near it only, so neither moving nor
/// changing a group costs more for there being many of them.
/// </summary>
public sealed class ObstacleGroups : IObstacles
{
    /// <summary>Side of the squares the groups are sorted into (m).</summary>
    private const float SquareSize = 16f;

    /// <summary>A group is looked at for a body this much further out than its obstacles reach (m): more than any body is wide.</summary>
    private const float Margin = 1.5f;

    private sealed record Group(ObstacleField Field, Vector2 Min, Vector2 Max);

    private readonly Dictionary<object, Group> _groups = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(int X, int Z), List<Group>> _squares = [];
    private readonly List<Group> _near = [];

    /// <summary>How many groups there are.</summary>
    public int Count => _groups.Count;

    /// <summary>Puts a group in, in place of the one of that name if there is one. A group of nothing is none.</summary>
    public void Set(object name, ReadOnlySpan<Obstacle> obstacles)
    {
        Remove(name);
        if (obstacles.IsEmpty)
        {
            return;
        }

        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (ref readonly Obstacle obstacle in obstacles)
        {
            Vector2 reach = new(obstacle.HalfLength + obstacle.HalfWidth + Margin);
            min = Vector2.Min(min, obstacle.Centre - reach);
            max = Vector2.Max(max, obstacle.Centre + reach);
        }

        var group = new Group(new ObstacleField(obstacles.ToArray()), min, max);
        _groups[name] = group;
        foreach ((int, int) square in SquaresOver(min, max))
        {
            if (!_squares.TryGetValue(square, out List<Group>? there))
            {
                _squares[square] = there = [];
            }

            there.Add(group);
        }
    }

    /// <summary>Takes a group away, if it is there.</summary>
    public void Remove(object name)
    {
        if (_groups.Remove(name, out Group? group))
        {
            foreach ((int, int) square in SquaresOver(group.Min, group.Max))
            {
                if (_squares.TryGetValue(square, out List<Group>? there) && there.Remove(group) && there.Count == 0)
                {
                    _squares.Remove(square);
                }
            }
        }
    }

    public Vector2 Move(Vector2 from, Vector2 to, float radius, float low, float high)
    {
        List<Group> near = Near(Vector2.Min(from, to), Vector2.Max(from, to));
        if (near.Count == 0)
        {
            return to;
        }

        // Each group in turn stops the body on its way to where the ones before let it get; then
        // each once more where it has ended up, in case a later one pushed it back into an earlier.
        Vector2 spot = to;
        foreach (Group group in near)
        {
            spot = group.Field.Move(from, spot, radius, low, high);
        }

        for (int i = 0; near.Count > 1 && i < near.Count - 1; i++)
        {
            spot = near[i].Field.Move(spot, spot, radius, low, high);
        }

        return spot;
    }

    public float FloorAt(Vector2 spot, float reach)
    {
        float floor = float.NegativeInfinity;
        foreach (Group group in Near(spot, spot))
        {
            floor = MathF.Max(floor, group.Field.FloorAt(spot, reach));
        }

        return floor;
    }

    public float CeilingAt(Vector2 spot, float above)
    {
        float ceiling = float.PositiveInfinity;
        foreach (Group group in Near(spot, spot))
        {
            ceiling = MathF.Min(ceiling, group.Field.CeilingAt(spot, above));
        }

        return ceiling;
    }

    /// <summary>The groups whose obstacles may reach into a piece of ground. (The list is this object's own, good until the next question.)</summary>
    private List<Group> Near(Vector2 min, Vector2 max)
    {
        _near.Clear();
        foreach ((int, int) square in SquaresOver(min, max))
        {
            if (_squares.TryGetValue(square, out List<Group>? there))
            {
                foreach (Group group in there)
                {
                    if (group.Min.X <= max.X && group.Max.X >= min.X && group.Min.Y <= max.Y && group.Max.Y >= min.Y && !_near.Contains(group))
                    {
                        _near.Add(group);
                    }
                }
            }
        }

        return _near;
    }

    private static SquareRange SquaresOver(Vector2 min, Vector2 max) => new(
        (int)MathF.Floor(min.X / SquareSize), (int)MathF.Floor(min.Y / SquareSize),
        (int)MathF.Floor(max.X / SquareSize), (int)MathF.Floor(max.Y / SquareSize));

    /// <summary>The squares from one to another, both included: gone through without making a list of them.</summary>
    private readonly record struct SquareRange(int FromX, int FromZ, int ToX, int ToZ)
    {
        public Enumerator GetEnumerator() => new(this);

        public struct Enumerator(SquareRange range)
        {
            private int _x = range.FromX - 1;
            private int _z = range.FromZ;

            public readonly (int, int) Current => (_x, _z);

            public bool MoveNext()
            {
                if (++_x > range.ToX)
                {
                    _x = range.FromX;
                    _z++;
                }

                return _z <= range.ToZ;
            }
        }
    }
}
