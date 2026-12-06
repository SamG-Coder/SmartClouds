using System.Numerics;

namespace SmartTrees.Trees;

/// <summary>
/// Works out how much of the sky every part of a tree can see through its own crown, once, when
/// the tree is grown. A leaf on the surface of the crown sees nearly all of it; one deep inside
/// sees little, which is why the inside of a tree is dark.
/// <para>
/// The crown is treated as a fog of leaves: the space around the tree is cut into small cubes,
/// each holding the leaf area of the twigs in it, and for every twig a handful of rays are
/// followed outwards through the cubes. The more leaf area a ray passes, the less sky gets in.
/// </para>
/// </summary>
internal static class CrownLight
{
    /// <summary>Side of a cube in metres.</summary>
    private const float CellSize = 0.2f;

    /// <summary>Share of a leaf's area that blocks a ray on average, leaves pointing every which way.</summary>
    private const float LeafProjection = 0.5f;

    /// <summary>Area of a leaf as a share of its length times its width.</summary>
    private const float LeafFill = 0.7f;

    /// <summary>Directions the sky is sampled in, with the share of the sky's light each stands for (they add up to 1).</summary>
    private static readonly (Vector3 Direction, float Weight)[] SkySamples = BuildSkySamples();

    public static void Compute(TreeSpecies species, NodeData[] nodes, TwigData[] twigs)
    {
        if (twigs.Length == 0)
        {
            return;
        }

        // Bounds of the foliage.
        Vector3 min = new(float.MaxValue);
        Vector3 max = new(float.MinValue);
        foreach (TwigData twig in twigs)
        {
            Vector3 middle = Middle(twig);
            min = Vector3.Min(min, middle);
            max = Vector3.Max(max, middle);
        }

        min -= new Vector3(CellSize * 2f);
        max += new Vector3(CellSize * 2f);
        int nx = (int)MathF.Ceiling((max.X - min.X) / CellSize);
        int ny = (int)MathF.Ceiling((max.Y - min.Y) / CellSize);
        int nz = (int)MathF.Ceiling((max.Z - min.Z) / CellSize);

        // Leaf area per cube, as area per volume (1/m).
        float[] density = new float[nx * ny * nz];
        float leafArea = species.LeavesPerTwig * species.LeafLength * species.LeafWidth * LeafFill;
        float perCube = leafArea / (CellSize * CellSize * CellSize);
        foreach (TwigData twig in twigs)
        {
            if (twig.Direction.W < 0.5f)
            {
                continue; // dead twigs carry next to nothing
            }

            Vector3 cell = (Middle(twig) - min) / CellSize;
            density[Index((int)cell.X, (int)cell.Y, (int)cell.Z)] += perCube;
        }

        for (int i = 0; i < twigs.Length; i++)
        {
            twigs[i].Sway.W = SkySeenFrom(Middle(twigs[i]));
        }

        for (int i = 0; i < nodes.Length; i++)
        {
            nodes[i].Sway.W = SkySeenFrom(new Vector3(nodes[i].Position.X, nodes[i].Position.Y, nodes[i].Position.Z));
        }

        int Index(int x, int y, int z) => (z * ny + y) * nx + x;

        float SkySeenFrom(Vector3 point)
        {
            float seen = 0f;
            foreach ((Vector3 direction, float weight) in SkySamples)
            {
                // Start half a cube out, so that a twig does not hide the sky from itself.
                float passed = 0f;
                for (float distance = CellSize * 0.75f; ; distance += CellSize)
                {
                    Vector3 cell = (point + direction * distance - min) / CellSize;
                    int x = (int)MathF.Floor(cell.X), y = (int)MathF.Floor(cell.Y), z = (int)MathF.Floor(cell.Z);
                    if (x < 0 || y < 0 || z < 0 || x >= nx || y >= ny || z >= nz)
                    {
                        break;
                    }

                    passed += density[Index(x, y, z)] * CellSize;
                }

                seen += weight * MathF.Exp(-LeafProjection * passed);
            }

            return seen;
        }
    }

    private static Vector3 Middle(TwigData twig) =>
        new Vector3(twig.Base.X, twig.Base.Y, twig.Base.Z)
        + new Vector3(twig.Direction.X, twig.Direction.Y, twig.Direction.Z) * (twig.Base.W * 0.6f);

    /// <summary>Straight up, a ring of eight half-way down and a ring of eight near the horizon.</summary>
    private static (Vector3, float)[] BuildSkySamples()
    {
        var samples = new List<(Vector3, float)> { (Vector3.UnitY, 0.20f) };
        AddRing(elevationDegrees: 50f, total: 0.45f);
        AddRing(elevationDegrees: 18f, total: 0.35f);
        return [.. samples];

        void AddRing(float elevationDegrees, float total)
        {
            float elevation = elevationDegrees * MathF.PI / 180f;
            for (int i = 0; i < 8; i++)
            {
                float around = (i + 0.5f) * MathF.Tau / 8f;
                samples.Add((
                    new Vector3(MathF.Cos(elevation) * MathF.Cos(around), MathF.Sin(elevation), MathF.Cos(elevation) * MathF.Sin(around)),
                    total / 8f));
            }
        }
    }
}
