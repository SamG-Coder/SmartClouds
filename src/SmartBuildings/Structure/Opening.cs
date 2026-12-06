namespace SmartBuildings.Structure;

/// <summary>A hole through a wall: a doorway, or where a window goes.</summary>
/// <param name="Start">Distance of its nearer side from the start of the wall (m), along the wall's front.</param>
/// <param name="Width">Its width (m).</param>
/// <param name="Sill">Height of its bottom above the foot of the wall (m): 0 for a doorway.</param>
/// <param name="Height">Its height, from sill to head (m).</param>
public readonly record struct Opening(float Start, float Width, float Sill, float Height)
{
    /// <summary>Distance of its further side from the start of the wall (m).</summary>
    public float End => Start + Width;

    /// <summary>Height of its head above the foot of the wall (m).</summary>
    public float Head => Sill + Height;
}
