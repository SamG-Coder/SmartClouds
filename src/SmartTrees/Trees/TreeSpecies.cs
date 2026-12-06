using SmartTrees.Bark;
using SmartTrees.Leaves;

namespace SmartTrees.Trees;

/// <summary>
/// A kind of branch and how it grows: a trunk, a limb, a shoot. A species is a trunk and, through
/// <see cref="Bears"/>, everything that grows on it. Lengths and radii of every kind but the trunk
/// are given relative to the branch it grows on, which keeps a tree in proportion whatever its size.
/// <para>
/// The last branch of the first kind in <see cref="Bears"/> does not leave the side of its parent:
/// it grows on from the parent's tip, so no branch ends in a bare point. A trunk whose limbs all
/// leave near its top therefore divides into them, and one whose limbs leave along it keeps a leader.
/// </para>
/// </summary>
/// <param name="Count">Branches of this kind on each branch that bears them, the one at the tip included.</param>
/// <param name="Length">Length: metres for the trunk, a multiple of the parent's length otherwise.</param>
/// <param name="LengthSpread">How much lengths vary from branch to branch, as a fraction (0.2 = 20% either way).</param>
/// <param name="TipScale">Length of the branches near the parent's tip relative to those near its base (below 1 narrows the crown towards the top).</param>
/// <param name="Radius">Radius at the base: metres for the trunk, a multiple of the parent's radius where the branch leaves it otherwise.</param>
/// <param name="Taper">Radius at the tip as a fraction of the radius at the base. A branch thins mostly along the stretch that bears side branches.</param>
/// <param name="Angle">Degrees between the branch and its parent where it leaves it (for the trunk: its lean from upright).</param>
/// <param name="AngleSpread">How much that angle varies, in degrees either way.</param>
/// <param name="Start">The branches leave the parent between this fraction of its length ...</param>
/// <param name="End">... and this one.</param>
/// <param name="Upward">How strongly the branch turns towards the sky as it grows; negative makes it droop.</param>
/// <param name="Wander">How much it changes direction along the way: 0 is straight, 1 is gnarled.</param>
/// <param name="Segments">Straight pieces the branch is made of.</param>
public sealed record BranchKind(
    int Count,
    float Length,
    float LengthSpread,
    float TipScale,
    float Radius,
    float Taper,
    float Angle,
    float AngleSpread,
    float Start,
    float End,
    float Upward,
    float Wander,
    int Segments)
{
    /// <summary>The kinds of branch that grow on this one.</summary>
    public BranchKind[] Bears { get; init; } = [];

    /// <summary>The twigs that grow on this one.</summary>
    public TwigKind[] Twigs { get; init; } = [];
}

/// <summary>
/// A kind of twig: the thin, last shoots. Living ones carry the leaves; dead ones hang on inside
/// the crown as brush.
/// </summary>
/// <param name="PerMetre">Twigs on each metre of the stretch of branch that bears them.</param>
/// <param name="Length">Metres.</param>
/// <param name="LengthSpread">Variation as a fraction.</param>
/// <param name="Start">Twigs leave the branch between this fraction of its length ...</param>
/// <param name="End">... and this one.</param>
/// <param name="Tufted">
/// False: twigs stand in a spiral along the branch, each at <paramref name="Angle"/> to it. True:
/// they burst out in every direction, which makes a ball of foliage around the stretch that bears them.
/// </param>
/// <param name="Angle">Degrees between twig and branch (ignored when tufted).</param>
/// <param name="Upward">How much twigs turn towards the sky; negative makes them hang.</param>
/// <param name="LeafStart">Leaves grow on the twig from this fraction of its length to its tip.</param>
/// <param name="Dead">A dead twig: no leaves, only bare brown side twigs.</param>
public readonly record struct TwigKind(
    float PerMetre,
    float Length,
    float LengthSpread,
    float Start,
    float End,
    bool Tufted,
    float Angle,
    float Upward,
    float LeafStart,
    bool Dead = false);

/// <summary>
/// A kind of tree: how it grows (see <see cref="TreeGrower"/>), what its bark is like and what
/// its leaves are like. The last two only name a style; the sub-modules know what the styles
/// look like.
/// </summary>
/// <param name="Name">Display name.</param>
/// <param name="Trunk">The trunk, and through it every branch and twig.</param>
/// <param name="Flare">How much the trunk widens into the ground, as a multiple of its radius (0 = none).</param>
/// <param name="Bark">The bark it wears.</param>
/// <param name="Leaf">The leaves it bears.</param>
/// <param name="LeafLength">Length of a leaf in metres.</param>
/// <param name="LeafWidth">Width of a leaf at its widest, in metres.</param>
/// <param name="LeavesPerTwig">Leaves on each living twig.</param>
/// <param name="Flexibility">How far the wind bends it: 1 is a supple young tree, 0.3 a stout old one.</param>
public sealed record TreeSpecies(
    string Name,
    BranchKind Trunk,
    float Flare,
    BarkStyle Bark,
    LeafStyle Leaf,
    float LeafLength,
    float LeafWidth,
    int LeavesPerTwig,
    float Flexibility)
{
    /// <summary>
    /// A street pear: a short straight trunk that breaks up into a dozen limbs. The limbs climb
    /// steeply, side by side like the fingers of a hand, each clothed along its whole length in
    /// short leafy spurs, so that every limb is a column of leaves. Glossy dark leaves; a supple
    /// tree that the wind throws about.
    /// </summary>
    public static readonly TreeSpecies Pear = GrowPear();

    /// <summary>
    /// A paperbark: a thick, leaning trunk that divides low into a few heavy, wandering limbs. The
    /// foliage sits at the ends of the branchlets in separate rounded clumps of fine, light green
    /// leaves that together make a dome, with brushes of dead twigs hanging underneath. A stout
    /// tree that hardly moves.
    /// </summary>
    public static readonly TreeSpecies Paperbark = GrowPaperbark();

    public static IReadOnlyList<TreeSpecies> All { get; } = [Paperbark, Pear];

    private static TreeSpecies GrowPear()
    {
        var spur = new TwigKind(
            PerMetre: 55f, Length: 0.22f, LengthSpread: 0.4f, Start: 0.04f, End: 1f,
            Tufted: false, Angle: 65f, Upward: 0.2f, LeafStart: 0.15f);

        //                       count length spread tip   radius taper  angle spread start  end    upward wander segments
        var fork = new BranchKind(2,   0.42f, 0.25f, 1f,   0.70f, 0.20f, 24f,  8f,    0.35f, 0.85f, 0.5f,  0.25f, 6)
        {
            Twigs = [spur],
        };
        var limb = new BranchKind(13,  1.12f, 0.14f, 0.8f, 0.45f, 0.42f, 48f,  12f,   0.47f, 0.98f, 0.6f,  0.20f, 10)
        {
            Bears = [fork],
            Twigs = [spur],
        };
        var trunk = new BranchKind(1,  3.2f,  0.06f, 1f,   0.155f, 0.38f, 2f,  2f,    0f,    1f,    0.2f,  0.08f, 10)
        {
            Bears = [limb],
        };

        return new TreeSpecies(
            "Pear", trunk, Flare: 0.25f, BarkStyle.Plated, LeafStyle.Broad,
            LeafLength: 0.075f, LeafWidth: 0.046f, LeavesPerTwig: 14, Flexibility: 1f);
    }

    private static TreeSpecies GrowPaperbark()
    {
        // Leafy sprigs standing out all round the end of a branchlet: together, one clump.
        var sprig = new TwigKind(
            PerMetre: 1300f, Length: 0.36f, LengthSpread: 0.15f, Start: 0.4f, End: 1f,
            Tufted: true, Angle: 90f, Upward: 0.25f, LeafStart: 0.45f);

        // What is left of the sprigs of other years.
        var brush = new TwigKind(
            PerMetre: 70f, Length: 0.45f, LengthSpread: 0.3f, Start: 0f, End: 0.75f,
            Tufted: true, Angle: 90f, Upward: -1.3f, LeafStart: 0.1f, Dead: true);

        //                            count length spread tip   radius taper  angle spread start  end    upward wander segments
        var branchlet = new BranchKind(4,   0.45f, 0.25f, 0.9f, 0.50f, 0.40f, 50f,  15f,   0.30f, 1f,    0.6f,  0.50f, 4)
        {
            Twigs = [sprig, brush],
        };
        var branch = new BranchKind(5,     0.42f, 0.20f, 0.8f, 0.55f, 0.40f, 50f,  15f,   0.35f, 1f,    0.5f,  0.60f, 7)
        {
            Bears = [branchlet],
            Twigs = [brush with { PerMetre = 35f }],
        };
        var limb = new BranchKind(4,       1.40f, 0.15f, 0.85f, 0.62f, 0.34f, 50f, 12f,   0.72f, 0.97f, 0.5f,  0.60f, 12)
        {
            Bears = [branch],
        };
        var trunk = new BranchKind(1,      2.0f,  0.08f, 1f,   0.26f, 0.62f, 8f,   4f,    0f,    1f,    0.3f,  0.25f, 10)
        {
            Bears = [limb],
        };

        return new TreeSpecies(
            "Paperbark", trunk, Flare: 0.35f, BarkStyle.Papery, LeafStyle.Narrow,
            LeafLength: 0.032f, LeafWidth: 0.0038f, LeavesPerTwig: 30, Flexibility: 0.3f);
    }
}
