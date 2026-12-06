using SmartBuildings.Structure;

namespace SmartBuildings.Slabs;

/// <summary>
/// Concrete laid on the ground a slab at a time, with a groove tooled between one slab and the
/// next: floors, paths, drives. It is the concrete of the street's footpaths - the shaders that
/// make it are shared with them (<c>SmartEngine/Shaders/shared/concrete_surface.glsl</c>) - so a
/// path laid here matches the footpath it runs into.
/// </summary>
/// <param name="SlabLength">Length of one slab, from groove to groove (m).</param>
/// <param name="SlabWidth">Its width (m).</param>
public sealed record Concrete(float SlabLength, float SlabWidth) : BuildingMaterial
{
    /// <summary>Width of the groove between two slabs (m).</summary>
    public const float Groove = 0.008f;

    /// <summary>Slabs a pace and a half each way: what paths are usually cut into.</summary>
    public static Concrete Paving { get; } = new(1.5f, 1.5f);

    /// <summary>Concrete poured in one piece however large, with no grooves: the slab a house stands on.</summary>
    public static Concrete InOnePiece { get; } = new(1e4f, 1e4f);

    /// <summary>For concrete the "units" are its slabs.</summary>
    public override Coursing Coursing { get; init; } = new(SlabLength, SlabWidth, UnitWidth: 0.1f, Joint: Groove, Bond.Stack);
}
