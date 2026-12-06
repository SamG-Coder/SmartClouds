using System.Numerics;

namespace SmartTrees.Trees;

/// <summary>
/// Grows a tree: turns a <see cref="TreeSpecies"/> and a seed into a <see cref="TreeSkeleton"/>.
/// The same species and seed always give the same tree; another seed gives another individual
/// of the same kind.
/// <para>
/// A branch is grown piece by piece. At every step it turns a little towards the sky (or away
/// from it) and wanders a little, and it thins along the stretch that bears side branches. The
/// branches it bears then leave it in a spiral, each at its kind's angle, the last of them
/// growing on from its tip; twigs come last.
/// </para>
/// </summary>
internal sealed class TreeGrower
{
    private const float DegreesToRadians = MathF.PI / 180f;

    /// <summary>Angle between one side branch and the next around the parent: the golden angle, which spreads them evenly.</summary>
    private const float SpiralAngle = 137.5f * DegreesToRadians;

    /// <summary>Radius of a living twig where it leaves its branch (m).</summary>
    private const float TwigRadius = 0.0028f;

    /// <summary>Radius of a dead twig (m).</summary>
    private const float DeadTwigRadius = 0.0016f;

    /// <summary>How much easier each branch bends in the wind than the one it grows on.</summary>
    private const float FlexPerOrder = 2.2f;

    /// <summary>Share of a branch's thinning that happens evenly along it; the rest happens where its side branches leave.</summary>
    private const float EvenTaper = 0.2f;

    /// <summary>The branch that grows on from a tip leaves it at this fraction of its kind's angle.</summary>
    private const float TipAngle = 0.3f;

    /// <summary>How much of a branch's wandering carries over from one step to the next: 0 is a jitter, towards 1 a slow curve.</summary>
    private const float WanderMemory = 0.6f;

    private readonly TreeSpecies _species;
    private readonly List<NodeData> _nodes = [];
    private readonly List<SegmentData> _thick = [];
    private readonly List<SegmentData> _thin = [];
    private readonly List<TwigData> _twigs = [];
    private RandomSequence _random;

    private TreeGrower(TreeSpecies species, int seed)
    {
        _species = species;
        _random = new RandomSequence((uint)seed * 2654435761u + 12345u);
    }

    public static TreeSkeleton Grow(TreeSpecies species, int seed)
    {
        var grower = new TreeGrower(species, seed);
        return grower.Grow();
    }

    private TreeSkeleton Grow()
    {
        BranchKind trunk = _species.Trunk;

        // The trunk leans a little, in a direction of its own.
        float lean = (trunk.Angle + _random.Signed() * trunk.AngleSpread) * DegreesToRadians;
        float heading = _random.Next() * MathF.Tau;
        Vector3 direction = new(MathF.Sin(lean) * MathF.Cos(heading), MathF.Cos(lean), MathF.Sin(lean) * MathF.Sin(heading));
        float length = trunk.Length * (1f + _random.Signed() * trunk.LengthSpread);

        GrowBranch(trunk, order: 0, Vector3.Zero, direction, length, trunk.Radius, carry: 0f, phase: _random.Next());
        return Finish();
    }

    /// <summary>Grows one branch and everything that grows on it.</summary>
    /// <param name="order">0 for the trunk, 1 for what grows on it, and so on.</param>
    /// <param name="carry">How far the sway of the branches below has already carried the start of this one.</param>
    private void GrowBranch(BranchKind kind, int order, Vector3 start, Vector3 direction, float length, float baseRadius, float carry, float phase)
    {
        int segments = kind.Segments;
        float step = length / segments;
        (float bearingStart, float bearingEnd) = BearingStretch(kind);

        // The branch as a line of points, kept for placing what grows on it.
        Span<Vector3> positions = stackalloc Vector3[segments + 1];
        Span<Vector3> directions = stackalloc Vector3[segments + 1];
        Span<float> radii = stackalloc float[segments + 1];
        Span<float> carries = stackalloc float[segments + 1];

        Vector3 position = start;
        Vector3 side = AnyPerpendicular(direction);
        Vector3 drift = _random.Direction();
        int previous = -1;

        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;

            // Thins a little all the way, and mostly where side branches take their share of it.
            float borne = Math.Clamp((t - bearingStart) / MathF.Max(bearingEnd - bearingStart, 1e-3f), 0f, 1f);
            float radius = baseRadius * float.Lerp(1f, kind.Taper, EvenTaper * t + (1f - EvenTaper) * borne);
            if (order == 0)
            {
                // The trunk spreads into the ground over its first few hand-widths.
                radius *= 1f + _species.Flare * MathF.Exp(-t * length / (kind.Radius * 1.4f));
            }

            positions[i] = position;
            directions[i] = direction;
            radii[i] = radius;
            carries[i] = carry;

            int node = _nodes.Count;
            _nodes.Add(new NodeData
            {
                Position = new Vector4(position, radius),
                Axis = new Vector4(direction, t * length),
                Side = new Vector4(side, order),
                Sway = new Vector4(0f, carry, phase, 1f),
            });

            if (previous >= 0)
            {
                AddSegment(previous, node, radius);
            }

            previous = node;
            if (i == segments)
            {
                break;
            }

            // Turn towards the sky, wander, and take the next step. The wandering keeps part of
            // its direction from step to step, which makes curves and not a zigzag.
            drift = drift * WanderMemory + _random.Direction() * (1f - WanderMemory * WanderMemory);
            direction = Vector3.Normalize(
                direction
                + Vector3.UnitY * (kind.Upward / segments)
                + drift * (kind.Wander * 0.6f / MathF.Sqrt(segments)));
            side = Vector3.Normalize(side - direction * Vector3.Dot(side, direction));
            position += direction * step;

            // The trunk itself does not sway as a branch; everything above it does, the more the thinner it is.
            if (order > 0)
            {
                carry += step * MathF.Pow(FlexPerOrder, order) * 0.02f / MathF.Max(radius, 0.004f);
            }
        }

        for (int i = 0; i < kind.Bears.Length; i++)
        {
            GrowSideBranches(kind.Bears[i], order + 1, continuesTip: i == 0, positions, directions, radii, carries, length, phase);
        }

        foreach (TwigKind twigs in kind.Twigs)
        {
            GrowTwigs(twigs, order + 1, positions, directions, radii, carries, length, phase);
        }
    }

    /// <summary>The stretch of a branch, as fractions of its length, that bears side branches or twigs.</summary>
    private static (float Start, float End) BearingStretch(BranchKind kind)
    {
        float start = 1f;
        float end = 0f;
        foreach (BranchKind borne in kind.Bears)
        {
            start = MathF.Min(start, borne.Start);
            end = MathF.Max(end, borne.End);
        }

        foreach (TwigKind twig in kind.Twigs)
        {
            start = MathF.Min(start, twig.Start);
            end = MathF.Max(end, twig.End);
        }

        return start < end ? (start, end) : (0f, 1f);
    }

    /// <param name="continuesTip">True if the last of these branches grows on from the parent's tip.</param>
    private void GrowSideBranches(
        BranchKind kind, int order, bool continuesTip,
        ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> directions, ReadOnlySpan<float> radii,
        ReadOnlySpan<float> carries, float parentLength, float parentPhase)
    {
        float spiral = _random.Next() * MathF.Tau;
        int alongSide = continuesTip ? kind.Count - 1 : kind.Count;

        for (int k = 0; k < kind.Count; k++)
        {
            bool atTip = k >= alongSide;
            float t = atTip ? 1f : float.Lerp(kind.Start, kind.End, (k + _random.Next()) / alongSide);
            Along(positions, directions, radii, carries, t, out Vector3 at, out Vector3 parentDirection, out float parentRadius, out float carry);

            float angle = (kind.Angle + _random.Signed() * kind.AngleSpread) * DegreesToRadians;
            spiral += SpiralAngle + _random.Signed() * 0.35f;
            if (atTip)
            {
                angle *= TipAngle;
            }

            // Of the two sides of the parent, take the one that points less at the ground.
            Vector3 direction = Leaving(parentDirection, angle, spiral);
            Vector3 opposite = Leaving(parentDirection, angle, spiral + MathF.PI);
            if (opposite.Y > direction.Y && direction.Y < -0.25f)
            {
                direction = opposite;
            }

            float length = parentLength * kind.Length * (1f + _random.Signed() * kind.LengthSpread) * float.Lerp(1f, kind.TipScale, t);
            float phase = Wrap(parentPhase + 0.15f + 0.7f * _random.Next());

            if (atTip)
            {
                // The parent goes on as this branch: same place, same thickness.
                GrowBranch(kind, order, at, direction, length, parentRadius, carry, phase);
            }
            else
            {
                // Start just inside the parent, so that no gap shows where the two meet.
                float radius = MathF.Min(parentRadius * kind.Radius, parentRadius * 0.95f);
                GrowBranch(kind, order, at + direction * (parentRadius * 0.4f), direction, length, radius, carry, phase);
            }
        }
    }

    private void GrowTwigs(
        TwigKind kind, int order,
        ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> directions, ReadOnlySpan<float> radii,
        ReadOnlySpan<float> carries, float branchLength, float phase)
    {
        float wanted = kind.PerMetre * branchLength * (kind.End - kind.Start);
        int count = (int)wanted + (_random.Next() < wanted - MathF.Floor(wanted) ? 1 : 0);
        float spiral = _random.Next() * MathF.Tau;
        float twigRadius = kind.Dead ? DeadTwigRadius : TwigRadius;

        for (int k = 0; k < count; k++)
        {
            float t = float.Lerp(kind.Start, kind.End, (k + _random.Next()) / count);
            Along(positions, directions, radii, carries, t, out Vector3 at, out Vector3 branchDirection, out float branchRadius, out float carry);

            Vector3 direction;
            if (kind.Tufted)
            {
                // In every direction, a little more often onwards than back.
                direction = Vector3.Normalize(_random.Direction() + branchDirection * 0.35f + Vector3.UnitY * kind.Upward);
            }
            else
            {
                spiral += SpiralAngle + _random.Signed() * 0.4f;
                float angle = (kind.Angle + _random.Signed() * 20f) * DegreesToRadians;
                direction = Vector3.Normalize(Leaving(branchDirection, angle, spiral) + Vector3.UnitY * kind.Upward);
            }

            float length = kind.Length * (1f + _random.Signed() * kind.LengthSpread);
            Vector3 start = at + direction * (branchRadius * 0.5f);
            float tipCarry = carry + length * MathF.Pow(FlexPerOrder, order) * 0.02f / TwigRadius * 0.25f;

            _twigs.Add(new TwigData
            {
                Base = new Vector4(start, length),
                Direction = new Vector4(direction, kind.Dead ? 0f : 1f),
                Sway = new Vector4(0f, tipCarry, phase, 1f),
                Seed = new Vector4(_random.Next(), kind.LeafStart, 0f, 0f),
            });

            // The twig's own wood: one thin piece.
            Vector3 side = AnyPerpendicular(direction);
            int a = _nodes.Count;
            _nodes.Add(new NodeData
            {
                Position = new Vector4(start, twigRadius),
                Axis = new Vector4(direction, 0f),
                Side = new Vector4(side, order),
                Sway = new Vector4(0f, carry, phase, 1f),
            });
            _nodes.Add(new NodeData
            {
                Position = new Vector4(start + direction * length, twigRadius * 0.4f),
                Axis = new Vector4(direction, length),
                Side = new Vector4(side, order),
                Sway = new Vector4(0f, tipCarry, phase, 1f),
            });
            AddSegment(a, a + 1, twigRadius);
        }
    }

    private void AddSegment(int a, int b, float radius)
    {
        var segment = new SegmentData { NodeA = (uint)a, NodeB = (uint)b };
        (radius >= TreeSkeleton.ThickRadius ? _thick : _thin).Add(segment);
    }

    /// <summary>The point at fraction <paramref name="t"/> of a branch given as a line of points.</summary>
    private static void Along(
        ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> directions, ReadOnlySpan<float> radii, ReadOnlySpan<float> carries,
        float t, out Vector3 position, out Vector3 direction, out float radius, out float carry)
    {
        float scaled = Math.Clamp(t, 0f, 1f) * (positions.Length - 1);
        int i = Math.Min((int)scaled, positions.Length - 2);
        float f = scaled - i;

        position = Vector3.Lerp(positions[i], positions[i + 1], f);
        direction = Vector3.Normalize(Vector3.Lerp(directions[i], directions[i + 1], f));
        radius = float.Lerp(radii[i], radii[i + 1], f);
        carry = float.Lerp(carries[i], carries[i + 1], f);
    }

    /// <summary>
    /// The direction of something that leaves a branch at <paramref name="angle"/> to it, on the side
    /// given by <paramref name="around"/> (an angle about the branch).
    /// </summary>
    private static Vector3 Leaving(Vector3 parent, float angle, float around)
    {
        Vector3 side = AnyPerpendicular(parent);
        Vector3 other = Vector3.Cross(parent, side);
        Vector3 outward = side * MathF.Cos(around) + other * MathF.Sin(around);
        return Vector3.Normalize(parent * MathF.Cos(angle) + outward * MathF.Sin(angle));
    }

    private static Vector3 AnyPerpendicular(Vector3 v)
    {
        Vector3 reference = MathF.Abs(v.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        return Vector3.Normalize(Vector3.Cross(reference, v));
    }

    private static float Wrap(float value) => value - MathF.Floor(value);

    /// <summary>Works out the tree's size and what depends on it, and hands over the skeleton.</summary>
    private TreeSkeleton Finish()
    {
        float height = 0f;
        float reach = 0f;
        float maxCarry = 1e-6f;
        foreach (NodeData node in _nodes)
        {
            height = MathF.Max(height, node.Position.Y);
            reach = MathF.Max(reach, new Vector2(node.Position.X, node.Position.Z).Length());
            maxCarry = MathF.Max(maxCarry, node.Sway.Y);
        }

        foreach (TwigData twig in _twigs)
        {
            Vector3 tip = new Vector3(twig.Base.X, twig.Base.Y, twig.Base.Z)
                        + new Vector3(twig.Direction.X, twig.Direction.Y, twig.Direction.Z) * twig.Base.W;
            height = MathF.Max(height, tip.Y);
            reach = MathF.Max(reach, new Vector2(tip.X, tip.Z).Length());
            maxCarry = MathF.Max(maxCarry, twig.Sway.Y);
        }

        NodeData[] nodes = [.. _nodes];
        TwigData[] twigs = [.. _twigs];

        // The trunk's sway carries a point by its height; a branch's own sway by how slender the
        // way to it is, relative to the most slender tip on the tree.
        for (int i = 0; i < nodes.Length; i++)
        {
            nodes[i].Sway.X = MathF.Pow(Math.Clamp(nodes[i].Position.Y / height, 0f, 1f), 1.5f);
            nodes[i].Sway.Y /= maxCarry;
        }

        for (int i = 0; i < twigs.Length; i++)
        {
            twigs[i].Sway.X = MathF.Pow(Math.Clamp(twigs[i].Base.Y / height, 0f, 1f), 1.5f);
            twigs[i].Sway.Y /= maxCarry;
        }

        CrownLight.Compute(_species, nodes, twigs);

        return new TreeSkeleton
        {
            Species = _species,
            Nodes = nodes,
            ThickSegments = [.. _thick],
            ThinSegments = [.. _thin],
            Twigs = twigs,
            Height = height,
            Reach = reach,
        };
    }

    /// <summary>A small, fast source of repeatable random numbers (PCG hash).</summary>
    private struct RandomSequence(uint seed)
    {
        private uint _state = seed;

        /// <summary>Uniform in [0, 1).</summary>
        public float Next()
        {
            _state = _state * 747796405u + 2891336453u;
            uint word = ((_state >> (int)((_state >> 28) + 4)) ^ _state) * 277803737u;
            return (((word >> 22) ^ word) >> 8) * (1f / 16777216f);
        }

        /// <summary>Uniform in [-1, 1).</summary>
        public float Signed() => Next() * 2f - 1f;

        /// <summary>A unit vector in a uniformly random direction.</summary>
        public Vector3 Direction()
        {
            float y = Signed();
            float around = Next() * MathF.Tau;
            float r = MathF.Sqrt(MathF.Max(1f - y * y, 0f));
            return new Vector3(r * MathF.Cos(around), y, r * MathF.Sin(around));
        }
    }
}
