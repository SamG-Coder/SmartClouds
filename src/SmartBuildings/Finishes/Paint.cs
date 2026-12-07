using System.Numerics;
using SmartBuildings.Structure;

namespace SmartBuildings.Finishes;

/// <summary>
/// Paint: what doors, architraves, skirtings and the linings of walls are finished in. A paint is
/// a colour and a sheen; what it is put on gives the surface its shape, and the brush or the
/// roller its marks (<c>Shaders/include/painted.glsl</c>).
/// </summary>
/// <param name="Name">What it is called on the wheel of paints.</param>
/// <param name="Colour">The share of red, green and blue light it sends back (linear, 0 to 1).</param>
/// <param name="Sheen">How glossy it dries, 0 to 1: about 0.15 for the low sheen walls are done in, 0.6 for the semi-gloss of doors and trim.</param>
public sealed record Paint(string Name, Vector3 Colour, float Sheen) : BuildingMaterial
{
    /// <summary>The white that doors, architraves and skirtings are painted, in the semi-gloss they are done in.</summary>
    public static Paint TrimWhite { get; } = new("White", new Vector3(0.83f, 0.82f, 0.79f), 0.6f);

    /// <summary>A ceiling's white: flat, with no sheen to speak of.</summary>
    public static Paint CeilingWhite { get; } = new("Ceiling white", new Vector3(0.80f, 0.80f, 0.78f), 0.05f);

    /// <summary>The dark red-brown of the fascia, the gutter and the window frames of the house in the reference photo.</summary>
    public static Paint TrimBrown { get; } = new("Brown", new Vector3(0.205f, 0.100f, 0.066f), 0.35f);

    /// <summary>
    /// The warm beige of the walls in the reference photos: measured against the white door beside
    /// it, which is taken to send back 83% of the light.
    /// </summary>
    public static Paint WallBeige { get; } = new("Beige", new Vector3(0.48f, 0.40f, 0.29f), 0.15f);

    /// <summary>
    /// The paints there are to choose from, in the order the wheel shows them. A paint is kept in
    /// a plan by its number here: new ones go at the end. The first two are from the photographs,
    /// and so is the last, the brown of a window's frame; the others are ordinary house colours,
    /// not measured from anything.
    /// </summary>
    public static IReadOnlyList<Paint> Colours { get; } =
    [
        TrimWhite,
        WallBeige,
        new("Cream", new Vector3(0.72f, 0.66f, 0.50f), 0.15f),
        new("Stone", new Vector3(0.42f, 0.40f, 0.36f), 0.15f),
        new("Sage", new Vector3(0.33f, 0.40f, 0.31f), 0.15f),
        new("Sky", new Vector3(0.36f, 0.48f, 0.58f), 0.15f),
        new("Terracotta", new Vector3(0.45f, 0.20f, 0.13f), 0.15f),
        new("Charcoal", new Vector3(0.060f, 0.065f, 0.072f), 0.3f),
        TrimBrown,
    ];

    /// <summary>The same colour in another sheen: a wall's paint on a door is glossier than on the wall.</summary>
    public Paint In(float sheen) => this with { Sheen = sheen };

    /// <summary>Nothing is laid in paint; this is only what every material has to have.</summary>
    public override Coursing Coursing { get; init; } = new(1f, 1f, 0.018f, 0f, Bond.Stack);
}

/// <summary>Bright metal: the handle of a door, its hinges.</summary>
/// <param name="Colour">The share of light it sends back, mirrored more than scattered.</param>
public sealed record Metal(Vector3 Colour) : BuildingMaterial
{
    /// <summary>Polished chrome, as door furniture is plated in.</summary>
    public static Metal Chrome { get; } = new(new Vector3(0.62f, 0.63f, 0.65f));

    /// <summary>Satin stainless steel, as hinges are made of.</summary>
    public static Metal Steel { get; } = new(new Vector3(0.46f, 0.46f, 0.45f));

    public override Coursing Coursing { get; init; } = new(1f, 1f, 0.01f, 0f, Bond.Stack);
}

/// <summary>
/// The shape a finished face has: what is worked into the flat of it. The numbers are what the
/// shaders switch on (<c>Shaders/include/painted.glsl</c>).
/// </summary>
public enum Moulding
{
    /// <summary>Flat, brushed along its height: the edge of a door, a plain board.</summary>
    Flat = 0,

    /// <summary>Flat, rolled: the lining of a wall.</summary>
    Lining = 1,

    /// <summary>The face of a two-panel door with bolection mouldings standing proud round the panels: its outside.</summary>
    DoorOutside = 2,

    /// <summary>The other face of that door: the panels sunk within stepped mouldings.</summary>
    DoorInside = 3,

    /// <summary>A strip with rounded edges that runs along its length: an architrave.</summary>
    Strip = 4,

    /// <summary>A strip rounded over along its top: a skirting.</summary>
    Skirting = 5,

    /// <summary>Metal: a flat plate with rounded corners (the plate behind a door's handle, with its keyhole).</summary>
    Plate = 6,

    /// <summary>Metal: a round bar seen from the side (a lever handle, the knuckle of a hinge).</summary>
    Bar = 7,
}

/// <summary>What else the shaders are told about a finished face that is a strip.</summary>
[Flags]
public enum StripEnds
{
    None = 0,

    /// <summary>The strip runs up the face, not along it.</summary>
    Upright = 1,

    /// <summary>Its outer edge is the far one - the right, or the top - not the near one.</summary>
    OuterFar = 2,

    /// <summary>It is mitred where it begins: it turns the corner into another strip there.</summary>
    MitredAtStart = 4,

    /// <summary>... and where it ends.</summary>
    MitredAtEnd = 8,
}
