using System.Numerics;
using SmartBuildings.Structure;

namespace SmartBuildings.Brick;

/// <summary>
/// Brickwork: clay bricks laid in mortar. What a brick wall looks like follows from these few
/// things; every brick, every joint and every mark on them is worked out from where it lies in the
/// wall (<c>Shaders/include/brickwork.glsl</c>), so nothing is stored and the same brick is
/// there whenever the camera comes back.
/// <para>
/// What colour a brick fires to is a matter of its clay and its kiln: iron makes it red, lime
/// makes it cream or yellow, manganese brown, and a fire starved of air turns iron-rich clay
/// blue-grey. The kinds here are those; only <see cref="Buff"/> was matched to photographs.
/// </para>
/// </summary>
/// <param name="Coursing">Size of the bricks and of the joints, and the bond.</param>
/// <param name="Clay">Colour of the face of an ordinary brick (linear albedo).</param>
/// <param name="Mortar">Colour of the mortar (linear albedo).</param>
/// <param name="JointDepth">How far the mortar lies behind the face of the wall along the middle of a joint (m): the joints are tooled to a hollow.</param>
/// <param name="Variety">How much one brick differs from the next in colour, 0 to 1: 0 = all alike.</param>
/// <param name="Flashed">Share of the bricks the kiln has left a different colour, 0 to 1.</param>
/// <param name="Weathering">How much of its years the wall shows - cracked faces, chipped edges - 0 to 1.</param>
public sealed record Brickwork(
    Coursing Coursing, Vector3 Clay, Vector3 Mortar, float JointDepth, float Variety, float Flashed, float Weathering) : BuildingMaterial
{
    /// <summary>The standard brick: 230 x 110 x 76 mm, laid with 10 mm joints.</summary>
    public static Coursing StandardBrick { get; } = new(UnitLength: 0.230f, UnitHeight: 0.076f, UnitWidth: 0.110f, Joint: 0.010f);

    /// <summary>
    /// Buff clay bricks in sandy mortar, a few decades old: the brickwork of the reference photos,
    /// and what the numbers in the shaders were matched against.
    /// </summary>
    public static Brickwork Buff { get; } = new(
        StandardBrick, Clay: new Vector3(0.640f, 0.368f, 0.244f), Mortar: new Vector3(0.272f, 0.172f, 0.113f),
        JointDepth: 0.0016f, Variety: 1f, Flashed: 0.14f, Weathering: 0.75f);

    /// <summary>Red bricks in grey mortar: iron in the clay, fired with plenty of air. The fire darkens some towards purple.</summary>
    public static Brickwork Red { get; } = new(
        StandardBrick, Clay: new Vector3(0.285f, 0.118f, 0.086f), Mortar: new Vector3(0.360f, 0.340f, 0.310f),
        JointDepth: 0.0016f, Variety: 1f, Flashed: 0.25f, Weathering: 0.6f)
    {
        Flash = new Vector3(0.62f, 0.52f, 0.62f),
    };

    /// <summary>Brown bricks: manganese in the clay. Dark, even, in a mortar a little lighter than themselves.</summary>
    public static Brickwork Brown { get; } = new(
        StandardBrick, Clay: new Vector3(0.190f, 0.110f, 0.075f), Mortar: new Vector3(0.300f, 0.270f, 0.230f),
        JointDepth: 0.0018f, Variety: 0.7f, Flashed: 0.18f, Weathering: 0.45f)
    {
        Flash = new Vector3(0.70f, 0.66f, 0.66f),
    };

    /// <summary>Cream bricks: a clay rich in lime, which fires pale yellow. Some come out pinker where the fire was hotter.</summary>
    public static Brickwork Cream { get; } = new(
        StandardBrick, Clay: new Vector3(0.700f, 0.560f, 0.360f), Mortar: new Vector3(0.400f, 0.360f, 0.290f),
        JointDepth: 0.0016f, Variety: 0.8f, Flashed: 0.12f, Weathering: 0.6f)
    {
        Flash = new Vector3(1.00f, 0.86f, 0.80f),
    };

    /// <summary>
    /// "Blue" engineering bricks: iron-rich clay fired short of air. Dense and smooth, and in truth a
    /// dark slate grey with only a cast of blue, brindled with purple-brown where the fire caught them; in grey mortar.
    /// </summary>
    public static Brickwork Blue { get; } = new(
        StandardBrick, Clay: new Vector3(0.066f, 0.070f, 0.084f), Mortar: new Vector3(0.290f, 0.285f, 0.270f),
        JointDepth: 0.0012f, Variety: 0.55f, Flashed: 0.30f, Weathering: 0.15f)
    {
        Flash = new Vector3(1.45f, 1.02f, 0.92f),
    };

    /// <summary>
    /// Red bricks in Flemish bond with the end-on bricks burnt: the patterned brickwork of old houses. The ends that
    /// faced the fire came out a dull grey-brown, each more or less so - a pattern to be seen, not a chequerboard.
    /// </summary>
    public static Brickwork RedWithDarkHeaders { get; } = Red.In(Bond.Flemish) with { HeaderTint = new Vector3(0.50f, 0.74f, 0.88f) };

    /// <summary>Every kind there is a name for, for choosing among.</summary>
    public static IReadOnlyList<(string Name, Brickwork Brickwork)> Kinds { get; } =
    [
        ("Buff", Buff), ("Red", Red), ("Brown", Brown), ("Cream", Cream), ("Blue", Blue), ("Red, dark headers", RedWithDarkHeaders),
    ];

    public override Coursing Coursing { get; init; } = Coursing;

    /// <summary>What the commonest mark of the fire does to the colour of a brick, at its strongest (a multiplier). The default makes a buff brick pinker.</summary>
    public Vector3 Flash { get; init; } = new(1.00f, 0.80f, 0.78f);

    /// <summary>What colour the bricks laid end-on are, next to the others (a multiplier): 1 for no difference. Darker ones draw the bond as a pattern.</summary>
    public Vector3 HeaderTint { get; init; } = Vector3.One;

    /// <summary>The same brickwork laid in another bond.</summary>
    public Brickwork In(Bond bond) => this with { Coursing = Coursing with { Bond = bond } };
}
