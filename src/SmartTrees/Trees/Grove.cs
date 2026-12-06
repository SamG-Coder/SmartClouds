using System.Numerics;

namespace SmartTrees.Trees;

/// <summary>One tree standing somewhere: which kind, which individual of that kind, where and how big.</summary>
/// <param name="Position">Where the foot of the trunk is (m).</param>
/// <param name="Turn">How far the tree is turned about the vertical, in radians.</param>
/// <param name="Scale">Size relative to the species' own.</param>
/// <param name="Species">Index into <see cref="TreeSpecies.All"/>.</param>
/// <param name="Variant">Which individual of the species.</param>
internal readonly record struct PlacedTree(Vector3 Position, float Turn, float Scale, int Species, int Variant);

/// <summary>
/// Where trees stand. Like the lawn, a grove is endless and is not stored: the ground is cut into
/// plots, and whether a plot holds a tree, which and where is worked out from the plot's
/// coordinates alone. A few trees near the origin are placed by hand so that there is always
/// something worth looking at from where the camera starts.
/// </summary>
/// <param name="Name">Display name; also accepted by the <c>--trees</c> option.</param>
/// <param name="Chance">Chance that a plot holds a tree, 0 to 1.</param>
/// <param name="Kinds">The species that grow here, as indices into <see cref="TreeSpecies.All"/>.</param>
/// <param name="Featured">How many of the hand-placed trees stand.</param>
public sealed record Grove(string Name, float Chance, int[] Kinds, int Featured = 3)
{
    /// <summary>Open lawn.</summary>
    public static readonly Grove None = new("None", 0f, []);

    /// <summary>A few paperbarks.</summary>
    public static readonly Grove Paperbarks = new("Paperbarks", 0.30f, [0]);

    /// <summary>A few street pears.</summary>
    public static readonly Grove Pears = new("Pears", 0.30f, [1]);

    /// <summary>Both kinds.</summary>
    public static readonly Grove Mixed = new("Mixed", 0.30f, [0, 1]);

    /// <summary>One paperbark standing alone: for a good look at it.</summary>
    public static readonly Grove Paperbark = new("Paperbark", 0f, [0], Featured: 1);

    /// <summary>One pear standing alone.</summary>
    public static readonly Grove Pear = new("Pear", 0f, [1], Featured: 1);

    public static IReadOnlyList<Grove> All { get; } = [Mixed, Paperbarks, Pears, None, Paperbark, Pear];

    /// <summary>Individuals of each species that are grown; every placed tree is one of them, turned and scaled.</summary>
    internal const int Variants = 3;

    /// <summary>Side of a plot in metres.</summary>
    private const float PlotSize = 22f;

    /// <summary>A tree keeps at least this far from the edge of its plot (m), and so from its neighbours.</summary>
    private const float PlotMargin = 5f;

    /// <summary>Plots whose middle is within this distance of the origin (m) are left to the hand-placed trees.</summary>
    private const float ClearingRadius = 30f;

    /// <summary>Where the hand-placed trees stand, relative to the origin: ahead and to either side of a camera looking north.</summary>
    private static readonly Vector3[] FeaturedSpots = [new(-4.5f, 0f, -12f), new(9.5f, 0f, -19f), new(-16f, 0f, -26f)];

    public static Grove? Find(string name)
    {
        foreach (Grove grove in All)
        {
            if (string.Equals(grove.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return grove;
            }
        }

        return null;
    }

    /// <summary>Lists every tree whose foot is within <paramref name="radius"/> metres of a point.</summary>
    internal void Collect(Vector3 around, float radius, List<PlacedTree> into)
    {
        into.Clear();
        if (Kinds.Length == 0)
        {
            return;
        }

        for (int i = 0; i < Math.Min(Featured, FeaturedSpots.Length); i++)
        {
            Add(new PlacedTree(FeaturedSpots[i], Turn: i * 2.1f + 0.4f, Scale: 1f, Kinds[i % Kinds.Length], Variant: i % Variants));
        }

        int minX = (int)MathF.Floor((around.X - radius) / PlotSize);
        int maxX = (int)MathF.Floor((around.X + radius) / PlotSize);
        int minZ = (int)MathF.Floor((around.Z - radius) / PlotSize);
        int maxZ = (int)MathF.Floor((around.Z + radius) / PlotSize);

        for (int z = minZ; z <= maxZ; z++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                Vector2 middle = new((x + 0.5f) * PlotSize, (z + 0.5f) * PlotSize);
                if (middle.Length() < ClearingRadius)
                {
                    continue;
                }

                uint state = Hash((uint)x * 73856093u ^ (uint)z * 19349663u ^ 0x9E3779B9u);
                if (Next(ref state) >= Chance)
                {
                    continue;
                }

                float free = PlotSize - 2f * PlotMargin;
                Vector3 position = new(
                    x * PlotSize + PlotMargin + Next(ref state) * free, 0f,
                    z * PlotSize + PlotMargin + Next(ref state) * free);
                int kind = Kinds[(int)(Next(ref state) * Kinds.Length) % Kinds.Length];
                int variant = (int)(Next(ref state) * Variants) % Variants;
                Add(new PlacedTree(position, Turn: Next(ref state) * MathF.Tau, Scale: 0.85f + 0.3f * Next(ref state), kind, variant));
            }
        }

        void Add(PlacedTree tree)
        {
            if (Vector3.Distance(tree.Position, around with { Y = 0f }) <= radius)
            {
                into.Add(tree);
            }
        }
    }

    private static uint Hash(uint value)
    {
        uint state = value * 747796405u + 2891336453u;
        uint word = ((state >> (int)((state >> 28) + 4)) ^ state) * 277803737u;
        return (word >> 22) ^ word;
    }

    private static float Next(ref uint state)
    {
        state = Hash(state);
        return (state >> 8) * (1f / 16777216f);
    }
}
