using System.Numerics;

namespace SmartEngine.Scene.Collision;

/// <summary>
/// What stands in the way of someone moving about, and what they can stand on. A body is taken
/// to be an upright cylinder: so wide, from so high to so high.
/// </summary>
public interface IObstacles
{
    /// <summary>
    /// Moves a body over the ground from one spot towards another and returns where it ends up:
    /// the spot asked for if nothing is in the way, otherwise as near as it can get, sliding
    /// along whatever it meets.
    /// </summary>
    /// <param name="radius">Half the body's width (m).</param>
    /// <param name="low">Height below which things do not stop it (m): what it steps over or onto.</param>
    /// <param name="high">Height of its top (m): what is wholly above that does not stop it either.</param>
    Vector2 Move(Vector2 from, Vector2 to, float radius, float low, float high);

    /// <summary>
    /// Height of the highest thing under a spot whose top is no higher than <paramref name="reach"/>
    /// (m): what a body there stands on, if that is higher than the ground. Negative infinity if there is none.
    /// </summary>
    float FloorAt(Vector2 spot, float reach);

    /// <summary>Height of the underside of the lowest thing over a spot that lies wholly above <paramref name="above"/> (m): positive infinity if there is none.</summary>
    float CeilingAt(Vector2 spot, float above);
}
