using SmartBuildings.Structure;

namespace SmartBuildings.Roofing;

/// <summary>
/// Concrete roof tiles of the rolled kind: each a broad roll and a flat pan beside it, laid in
/// courses up the slope, every course over the head of the one below, the rolls in line from
/// eaves to ridge. The hips and the ridge are capped with angular capping tiles of the same stuff.
/// </summary>
/// <param name="Cover">Width of roof one tile covers, roll and pan (m).</param>
/// <param name="Gauge">Length of a tile that shows, from its lower edge to the lower edge of the course above (m).</param>
/// <param name="Roll">How high the roll stands above the pan (m).</param>
/// <param name="Butt">Thickness of a tile's lower edge: how far one course stands above the one it lies on (m).</param>
public sealed record RoofTiles(float Cover, float Gauge, float Roll, float Butt) : BuildingMaterial
{
    /// <summary>
    /// The tiles of the house in the reference photo: 300 mm of cover, and a gauge of 325 mm -
    /// which on a roof that rises 5 in 12 is two courses to every 600 mm on plan.
    /// </summary>
    public static RoofTiles Terracotta { get; } = new(0.30f, 0.325f, 0.045f, 0.028f);

    /// <summary>For tiles the "units" are the tiles as they show: cover by gauge, as high as the roll, the butt for a joint.</summary>
    public override Coursing Coursing { get; init; } = new(Cover, Gauge, UnitWidth: Roll, Joint: Butt, Bond.Stack);
}
