using System.Numerics;
using SmartBuildings.Structure;

namespace SmartBuildings.Brick;

/// <summary>
/// Brickwork: clay bricks laid in mortar. What a brick wall looks like follows from these few
/// things; every brick, every joint and every mark on them is worked out from where it lies in the
/// wall (<c>Shaders/include/brickwork.glsl</c>), so nothing is stored and the same brick is
/// there whenever the camera comes back.
/// </summary>
/// <param name="Coursing">Size of the bricks and of the joints, and the bond.</param>
/// <param name="Clay">Colour of the face of an ordinary brick (linear albedo).</param>
/// <param name="Mortar">Colour of the mortar (linear albedo).</param>
/// <param name="JointDepth">How far the mortar lies behind the face of the wall along the middle of a joint (m): the joints are tooled to a hollow.</param>
/// <param name="Variety">How much one brick differs from the next in colour, 0 to 1: 0 = all alike.</param>
/// <param name="Flashed">Share of the bricks the kiln has left a different colour - pinker, greyer, darker - 0 to 1.</param>
/// <param name="Weathering">How much of its years the wall shows - cracked faces, chipped edges, stains - 0 to 1.</param>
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

    /// <summary>Red bricks in grey mortar. A variation on the same brickwork; not matched to any photo.</summary>
    public static Brickwork Red { get; } = new(
        StandardBrick, Clay: new Vector3(0.33f, 0.115f, 0.075f), Mortar: new Vector3(0.36f, 0.34f, 0.31f),
        JointDepth: 0.0016f, Variety: 0.8f, Flashed: 0.22f, Weathering: 0.5f);

    public override Coursing Coursing { get; init; } = Coursing;

    /// <summary>The same brickwork laid in another bond.</summary>
    public Brickwork In(Bond bond) => this with { Coursing = Coursing with { Bond = bond } };
}
