namespace SmartBuildings.Structure;

/// <summary>
/// What a part of a building is made of. The structure of a building - where its walls stand,
/// how high, with what openings, where its slabs lie - does not depend on this; how every face of
/// it looks does. Brick is the first kind (<see cref="Brick.Brickwork"/>), concrete laid in slabs
/// the second (<see cref="Slabs.Concrete"/>).
/// </summary>
public abstract record BuildingMaterial
{
    /// <summary>The size of its units and how they are laid: what the building's dimensions are set out by.</summary>
    public abstract Coursing Coursing { get; init; }
}
