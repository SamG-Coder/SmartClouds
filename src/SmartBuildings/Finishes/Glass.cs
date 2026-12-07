using System.Numerics;
using SmartBuildings.Structure;

namespace SmartBuildings.Finishes;

/// <summary>
/// Window glass. It is drawn after everything else, over what is behind it: what it mirrors -
/// more of it the flatter it is looked along - and the dust on it, and the rest seen through.
/// </summary>
/// <param name="Dust">How much of the pane the dust and film on it cover, 0 to 1: what makes a pane show even where it mirrors nothing bright.</param>
public sealed record Glass(float Dust) : BuildingMaterial
{
    /// <summary>Ordinary clear glass, not just cleaned.</summary>
    public static Glass Clear { get; } = new(0.035f);

    /// <summary>Glass is not laid in units: this is only what a material has to have.</summary>
    public override Coursing Coursing { get; init; } = new(1f, 1f, UnitWidth: 0.004f, Joint: 0f, Bond.Stack);
}
