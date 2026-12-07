using System.Numerics;
using SmartBuildings.Structure;

namespace SmartBuildings.Finishes;

/// <summary>
/// What a floor is finished with: a layer laid on the concrete of a slab or of a stair, a square
/// at a time. Carpet, so far (<see cref="Carpet"/>); other layers - a varnish, boards, tiles -
/// are other kinds of this, each with its own look and its own thickness.
/// <para>
/// A covering is kept in a plan by its number in <see cref="All"/>: new ones go at the end.
/// </para>
/// </summary>
/// <param name="Name">What it is called on the wheel of coverings.</param>
/// <param name="Thickness">How far its top lies above what it is laid on (m).</param>
public abstract record FloorCovering(string Name, float Thickness) : BuildingMaterial
{
    /// <summary>Every covering there is to choose from, in the order the wheel shows them.</summary>
    public static IReadOnlyList<FloorCovering> All { get; } = [.. Carpet.Colours];

    /// <summary>The colour to show it by where it is only named: on the wheel, on its tool.</summary>
    public abstract Vector3 Swatch { get; }

    /// <summary>The covering with a number, or null for none (-1) or a number there is none for.</summary>
    public static FloorCovering? Numbered(int number) => number >= 0 && number < All.Count ? All[number] : null;

    /// <summary>Nothing is laid in courses in a covering; this is only what every material has to have.</summary>
    public override Coursing Coursing { get; init; } = new(1f, 1f, 0.01f, 0f, Bond.Stack);
}

/// <summary>
/// Carpet: a short cut pile, woven - every tuft a bundle of fibres standing a few millimetres
/// high and leaning the way the pile was last brushed. A carpet is a colour; the tufts, their
/// lean and the light in them are made where they lie (<c>Shaders/include/carpet.glsl</c>).
/// </summary>
/// <param name="Colour">The share of red, green and blue light its yarn sends back (linear, 0 to 1).</param>
public sealed record Carpet(string Name, Vector3 Colour) : FloorCovering(Name, Carpet.Height)
{
    /// <summary>How thick a carpet lies (m): its pile and the backing it is woven into.</summary>
    public const float Height = 0.009f;

    /// <summary>
    /// The colours carpet comes in: its own, not the paints'. The grey, the brown and the mustard are
    /// the three yarns of the carpet in the reference photographs; the others are colours carpets are
    /// commonly made in, not measured from anything.
    /// </summary>
    public static IReadOnlyList<Carpet> Colours { get; } =
    [
        new("Silver", new Vector3(0.400f, 0.405f, 0.430f)),
        new("Pewter", new Vector3(0.190f, 0.190f, 0.200f)),
        new("Charcoal", new Vector3(0.048f, 0.050f, 0.056f)),
        new("Oatmeal", new Vector3(0.500f, 0.430f, 0.320f)),
        new("Taupe", new Vector3(0.250f, 0.200f, 0.160f)),
        new("Bark", new Vector3(0.052f, 0.032f, 0.018f)),
        new("Mustard", new Vector3(0.340f, 0.205f, 0.022f)),
        new("Olive", new Vector3(0.150f, 0.170f, 0.070f)),
        new("Teal", new Vector3(0.040f, 0.160f, 0.170f)),
        new("Navy", new Vector3(0.028f, 0.046f, 0.115f)),
        new("Claret", new Vector3(0.200f, 0.028f, 0.040f)),
        new("Cream", new Vector3(0.640f, 0.600f, 0.500f)),
    ];

    public override Vector3 Swatch => Colour;
}
